using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Support;
using SportHub.API.DTOs.Support;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Assignment/status only. Immutable request scalars survive retries; authority and tracked
// rows do not. Final rechecks narrow races but cannot make permission revocation linearizable.
public sealed class SupportConversationAdminService(AppDbContext db, ISupportActorContext actors,
    ISupportAccessPolicy policy, ISupportWorkflowStore store, SupportEventWriter events,
    SupportTransaction transaction, SupportConversationHints? hints = null) : ISupportConversationAdminService
{
    private sealed record Before(ConversationStatus Status, int? Assignee, DateTime? AssignedAt,
        DateTime? ResolvedAt, DateTime? ClosedAt, DateTime UpdatedAt, DateTime? LastMessageAt, long Version,
        int Customer, int? Venue, int? Tournament, int? Initiator, DateTime CreatedAt, string? Subject);
    private sealed record Saved(
        Conversation Conversation,
        SupportUserSummary Customer,
        SupportUserSummary? Assignee,
        bool Changed,
        int? PreviousAssigneeId);

    public Task<SupportConversationResponse> AssignAsync(
        int conversationId,
        AssignSupportConversationRequest request,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.StaffId <= 0)
        {
            throw new ArgumentException("Invalid Support target.");
        }
        return Execute(
            conversationId,
            Expected(request.ExpectedVersion),
            request.StaffId,
            null,
            Reason(request.Reason),
            token);
    }
    public Task<SupportConversationResponse> ClaimAsync(
        int conversationId,
        ClaimSupportConversationRequest request,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        // Null target means the actor resolved INSIDE each transaction attempt, never a request ID.
        return Execute(conversationId, Expected(request.ExpectedVersion), null, null, Reason(request.Reason), token);
    }
    public Task<SupportConversationResponse> ChangeStatusAsync(
        int conversationId,
        UpdateSupportConversationStatusRequest request,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Status is not (SupportStatusContract.Open or SupportStatusContract.Resolved or SupportStatusContract.Closed))
        {
            throw new ArgumentException("Invalid Support status.");
        }
        return Execute(
            conversationId,
            Expected(request.ExpectedVersion),
            null,
            request.Status,
            Reason(request.Reason),
            token);
    }
    private static long Expected(long? value) => value is null or < 0
        ? throw new ArgumentException("Expected Support version required.") : value.Value;
    private static string? Reason(string? value) => value?.Length > 500
        ? throw new ArgumentException("Invalid Support reason.") : value?.Trim();

    private async Task ActorAccess(int actor, Conversation c, CancellationToken token)
    {
        if (await actors.RequireActiveActorIdAsync(token) != actor)
        {
            throw new SupportAuthenticationRequiredException();
        }
        await policy.RequireOperatorAsync(actor, token);
        if (!await policy.CanViewConversationAsync(actor, c.Id, token))
        {
            throw new SupportAccessDeniedException();
        }
    }
    private async Task AssignmentAccess(int actor, Conversation c, int target, int? previousAssignee,
        string? reason, bool checkTransition, CancellationToken token)
    {
        await ActorAccess(actor, c, token);
        if (c.Status == ConversationStatus.Closed)
        {
            throw new ConflictException("Support conversation closed.");
        }
        if (!await policy.CanReplyConversationAsync(actor, c.Id, token))
        {
            throw new SupportAccessDeniedException();
        }
        if (!await db.Users.AsNoTracking().AnyAsync(u => u.Id == target, token))
        {
            throw new KeyNotFoundException();
        }
        await policy.RequireOperatorAsync(target, token);
        if (!await policy.CanViewConversationAsync(
            target,
            c.Id,
            token)
            || !await policy.CanReplyConversationAsync(
            target,
            c.Id,
            token))
        {
            throw new SupportAccessDeniedException();
        }
        if (!checkTransition || previousAssignee == target)
        {
            return;
        }        // Use the pre-mutation assignee on the final recheck. A staged assignment is not authority.
        if (previousAssignee.HasValue)
        {
            if (!await policy.CanManageConversationAsync(actor, c.Id, token) || string.IsNullOrWhiteSpace(reason))
            {
                throw new ConflictException("Support reassignment requires management and reason.");
            }
        }
        else if (actor != target && !await policy.CanManageConversationAsync(actor, c.Id, token))
        {
            throw new SupportAccessDeniedException();
        }
    }
    private async Task StatusAccess(int actor, Conversation c, int? previousAssignee, string oldStatus,
        string next, string? reason, CancellationToken token)
    {
        await ActorAccess(actor, c, token);
        var manage = await policy.CanManageConversationAsync(actor, c.Id, token);
        if (!manage && (!await policy.CanReplyConversationAsync(actor, c.Id, token) ||
            (!await policy.IsAdminAsync(actor, token) && previousAssignee != actor)))
        {
            throw new SupportAccessDeniedException();
        }        // Authorization precedes no-op. Administrative CLOSED -> OPEN differs from customer reopen.
        if (oldStatus == next)
        {
            return;
        }
        if (next == SupportStatusContract.Open)
        {
            if (!manage || string.IsNullOrWhiteSpace(reason))
            {
                throw new SupportAccessDeniedException();
            }
        }
        else if (oldStatus == SupportStatusContract.Closed)
        {
            throw new ConflictException("Support conversation closed.");
        }
    }
    private async Task<SupportUserSummary> Summary(int id, CancellationToken token) =>
        await SupportReadQueries.Users(db.Users
            .AsNoTracking()
            .Where(u => u.Id == id)).SingleOrDefaultAsync(token)
        ?? throw new ConflictException("Support participant unavailable.");

    private async Task<SupportConversationResponse> Execute(int id, long expected, int? requestedTarget,
        string? next, string? reason, CancellationToken token)
    {
        if (id <= 0)
        {
            throw new ArgumentException("Invalid Support conversation.");
        }
        var saved = await transaction.RunAsync(async attemptToken =>
        {
            var actor = await actors.RequireActiveActorIdAsync(attemptToken);
            await policy.RequireOperatorAsync(actor, attemptToken);
            var c = await store.LockConversationAsync(id, attemptToken) ?? throw new KeyNotFoundException();
            await ActorAccess(actor, c, attemptToken);
            if (c.Id != id || c.Version < 0 || !Enum.IsDefined(c.Status))
            {
                throw new ConflictException("Invalid Support persisted state.");
            }
            var before = new Before(c.Status, c.AssignedStaffId, c.AssignedAt, c.ResolvedAt, c.ClosedAt,
                c.UpdatedAt, c.LastMessageAt, c.Version, c.CustomerId, c.VenueId, c.TournamentId,
                c.InitiatedByUserId, c.CreatedAt, c.Subject);
            var oldStatus = SupportStatusContract.ToApi(before.Status);
            var target = requestedTarget ?? actor;
            if (next is null)
            {
                await AssignmentAccess(actor, c, target, before.Assignee, reason, false, attemptToken);
            }
            else
            {
                await StatusAccess(actor, c, before.Assignee, oldStatus, next, reason, attemptToken);
            }
            if (c.Version != expected)
            {
                throw new ConflictException("Support version conflict.");
            }
            if (db.Entry(c).State != EntityState.Unchanged
                || db.Entry(c).Property(x => x.Version).OriginalValue != before.Version)
            {
                throw new ConflictException("Support lock must load an unchanged conversation.");
            }
            if (next is null)
            {
                await AssignmentAccess(actor, c, target, before.Assignee, reason, true, attemptToken);
            }
            var changed = next is null ? before.Assignee != target : oldStatus != next;
            if (changed && before.Version == long.MaxValue)
            {
                throw new ConflictException("Support version exhausted.");
            }
            string? eventType = null;
            string? note = null;
            if (changed)
            {
                if (next is null)
                {
                    var targetSummary = await Summary(target, attemptToken);
                    c.AssignedStaffId = target;
                    if (oldStatus == SupportStatusContract.Open)
                    {
                        c.Status = ConversationStatus.InProgress;
                    }
                    eventType = before.Assignee.HasValue ? "REASSIGNED" : "ASSIGNED";
                    note = (targetSummary.FullName ?? targetSummary.Username) + " đã nhận xử lý yêu cầu của bạn." +
                        (reason is null ? "" : " " + reason);
                }
                else
                {
                    c.Status = SupportStatusContract.ToStored(next, before.Assignee);
                    eventType = next == SupportStatusContract.Open ? "REOPENED" : next;
                    note = next == SupportStatusContract.Resolved ? "Yêu cầu của bạn đã được xử lý." :
                        next == SupportStatusContract.Closed ? "Cuộc hội thoại đã đóng." : reason;
                    if (next == SupportStatusContract.Open)
                    {
                        c.ResolvedAt = null;
                        c.ClosedAt = null;
                    }
                }
                var lifecycle = await events.StageAsync(
                    c,
                    eventType,
                    before.Status,
                    before.Assignee,
                    note,
                    attemptToken);
                var now = lifecycle.CreatedAt;
                if (next is null)
                {
                    c.AssignedAt = now;
                }
                else if (next == SupportStatusContract.Resolved)
                {
                    c.ResolvedAt = now;
                }
                else if (next == SupportStatusContract.Closed)
                {
                    c.ClosedAt = now;
                }
                c.UpdatedAt = now;
                c.LastMessageAt = now;
                c.Version = before.Version + 1;
            }
            // Summaries contain no email/phone/credentials. No ACTIVE+USER restriction on existing customers.
            var customer = await Summary(c.CustomerId, attemptToken);
            var assignee = c.AssignedStaffId is int assigned ? await Summary(assigned, attemptToken) : null;
            if (next is null)
            {
                await AssignmentAccess(actor, c, target, before.Assignee, reason, true, attemptToken);
            }
            else
            {
                await StatusAccess(actor, c, before.Assignee, oldStatus, next, reason, attemptToken);
            }
            Verify(c, before, actor, target, next, changed, eventType, note);
            return new Saved(c, customer, assignee, changed, next is null ? before.Assignee : null);
        }, token);
        // Only confirmed commit crosses this boundary. Never automatically replay an ambiguous outcome.
        var row = saved.Conversation;
        if (saved.Changed && hints is not null)
        {
            await hints.ChangedAsync(row.Id, row.Version, previousAssigneeId: saved.PreviousAssigneeId);
        }
        return new(row.Id, saved.Customer, saved.Assignee, row.Subject, SupportStatusContract.ToApi(row.Status),
            row.VenueId, row.TournamentId, row.InitiatedByUserId, row.CreatedAt, row.UpdatedAt, row.LastMessageAt,
            row.AssignedAt, row.ResolvedAt, row.ClosedAt, row.Version);
    }

    private void Verify(
        Conversation c,
        Before b,
        int actor,
        int target,
        string? next,
        bool changed,
        string? eventType,
        string? note)
    {
        var staged = db.ChangeTracker.Entries<SupportConversationEvent>()
            .Where(e => e.State == EntityState.Added
                && e.Entity.ConversationId == c.Id)
            .Select(e => e.Entity)
            .ToArray();
        var e = staged.Length == 1 ? staged[0] : null;
        var now = changed ? e?.CreatedAt : null;
        var expectedStatus = !changed ? b.Status : next is not null ? SupportStatusContract.ToStored(next, b.Assignee) :
            SupportStatusContract.ToApi(b.Status) == SupportStatusContract.Open ? ConversationStatus.InProgress : b.Status;
        if (db.Entry(c).State != (changed ? EntityState.Modified : EntityState.Unchanged) ||
            c.CustomerId != b.Customer || c.VenueId != b.Venue || c.TournamentId != b.Tournament ||
            c.InitiatedByUserId != b.Initiator || c.CreatedAt != b.CreatedAt || c.Subject != b.Subject ||
            c.Status != expectedStatus || c.AssignedStaffId != (changed && next is null ? target : b.Assignee) ||
            c.AssignedAt != (changed && next is null ? now : b.AssignedAt)
            ||
            c.ResolvedAt != (changed
                && next == SupportStatusContract.Open ? null : changed
                && next == SupportStatusContract.Resolved ? now : b.ResolvedAt)
            ||
            c.ClosedAt != (changed
                && next == SupportStatusContract.Open ? null : changed
                && next == SupportStatusContract.Closed ? now : b.ClosedAt)
            ||
            c.Version != b.Version + (changed ? 1 : 0)
            || db.Entry(c).Property(x => x.Version).OriginalValue != b.Version
            ||
            c.UpdatedAt != (changed ? now : b.UpdatedAt)
            || c.LastMessageAt != (changed ? now : b.LastMessageAt)
            ||
            db.ChangeTracker.Entries<Message>().Any(x => x.State != EntityState.Unchanged)
            ||
            staged.Length != (changed ? 1 : 0)
            ||
            (changed
                && (e is null || e.EventType != eventType || e.ActorUserId != actor
                ||
                e.OldStatus != SupportStatusContract.ToApi(b.Status)
                || e.NewStatus != SupportStatusContract.ToApi(c.Status)
                ||
                e.OldAssigneeId != b.Assignee
                || e.NewAssigneeId != c.AssignedStaffId
                || e.CreatedAt.Kind != DateTimeKind.Utc
                ||
                e.Note != (note is null ? null : note[..Math.Min(500, note.Length)]))))
        {
            throw new ConflictException("Incomplete Support administration operation.");
        }
    }
}
