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

// One row-locked logical operation. Only immutable request scalars cross retry attempts.
// Final reauthorization does not serialize concurrent grant/permission/ownership revocation.
public sealed class SupportReplyService(
    AppDbContext db,
    ISupportActorContext actors,
    ISupportAccessPolicy policy,
    ISupportWorkflowStore store,
    SupportEventWriter events,
    SupportTransaction transaction,
    TimeProvider clock,
    SupportConversationHints? hints = null) : ISupportReplyService
{
    private sealed record Before(
        ConversationStatus Status,
        int? Assignee,
        DateTime? AssignedAt,
        DateTime? ResolvedAt,
        DateTime? ClosedAt,
        DateTime UpdatedAt,
        DateTime? LastMessageAt,
        long Version,
        int Customer,
        int? Venue,
        int? Tournament,
        int? Initiator,
        DateTime CreatedAt,
        string? Subject);
    private sealed record Saved(Conversation Conversation, Message? Message, SupportUserSummary Actor,
        SupportUserSummary Customer, SupportUserSummary? Assignee);

    public async Task<SupportReplyResponse> ReplyAsync(
        int conversationId,
        SendSupportMessageRequest request,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var expected = Expected(request.ExpectedVersion);
        var content = request.Content;
        if (string.IsNullOrWhiteSpace(content) || content.Length > 10000)
        {
            throw new ArgumentException("Invalid Support message.");
        }
        var saved = await Execute(conversationId, expected, content.Trim(), false, token);
        var m = saved.Message!;
        if (m.Id <= 0)
        {
            throw new SupportTransactionUnavailableException(new InvalidOperationException("Missing generated Support message identity."));
        }
        if (hints is not null)
        {
            await hints.ChangedAsync(conversationId, saved.Conversation.Version, m.Id);
        }
        return new(new(m.Id, m.ConversationId, saved.Actor, m.Content, m.SentAt, m.EditedAt), Response(saved));
    }
    public async Task<SupportConversationResponse> ReopenAsync(
        int conversationId,
        ReopenSupportConversationRequest request,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var saved = await Execute(conversationId, Expected(request.ExpectedVersion), null, true, token);
        if (hints is not null)
        {
            await hints.ChangedAsync(saved.Conversation.Id, saved.Conversation.Version);
        }
        return Response(saved);
    }
    private static long Expected(long? value) =>
        value is null or < 0 ? throw new ArgumentException("Expected Support version required.") : value.Value;
    private static SupportConversationResponse Response(Saved saved)
    {
        var c = saved.Conversation;
        return new(c.Id, saved.Customer, saved.Assignee, c.Subject, SupportStatusContract.ToApi(c.Status),
            c.VenueId, c.TournamentId, c.InitiatedByUserId, c.CreatedAt, c.UpdatedAt, c.LastMessageAt,
            c.AssignedAt, c.ResolvedAt, c.ClosedAt, c.Version);
    }
    private async Task<SupportUserSummary> Summary(int id, CancellationToken token) =>
        await SupportReadQueries.Users(db.Users
            .AsNoTracking()
            .Where(u => u.Id == id)).SingleOrDefaultAsync(token)
        ?? throw new ConflictException("Support participant unavailable.");
    private async Task Authorize(int actor, Conversation c, bool reopen, CancellationToken token)
    {
        if (await actors.RequireActiveActorIdAsync(token) != actor)
        {
            throw new SupportAuthenticationRequiredException();
        }
        if (!await policy.CanViewConversationAsync(actor, c.Id, token))
        {
            throw new SupportAccessDeniedException();
        }
        if (c.Status == ConversationStatus.Closed)
        {
            throw new ConflictException("Support conversation closed.");
        }
        if (reopen)
        {
            if (c.CustomerId != actor)
            {
                throw new SupportAccessDeniedException();
            }
        }
        else if (c.CustomerId != actor)
        {
            await policy.RequireOperatorAsync(actor, token);
            if (!await policy.CanReplyConversationAsync(actor, c.Id, token))
            {
                throw new SupportAccessDeniedException();
            }
        }
    }
    private async Task<Saved> Execute(
        int id,
        long expected,
        string? content,
        bool reopen,
        CancellationToken token)
    {
        if (id <= 0)
        {
            throw new ArgumentException("Invalid Support conversation.");
        }
        return await transaction.RunAsync(async attemptToken =>
        {
            var actor = await actors.RequireActiveActorIdAsync(attemptToken);
            var c = await store.LockConversationAsync(id, attemptToken) ?? throw new KeyNotFoundException();
            await Authorize(actor, c, reopen, attemptToken);
            if (c.Version < 0 || c.Version != expected || !Enum.IsDefined(c.Status))
            {
                throw new ConflictException("Support version or state conflict.");
            }
            if (db.Entry(c).State != EntityState.Unchanged
                || db.Entry(c).Property(x => x.Version).OriginalValue != c.Version)
            {
                throw new ConflictException("Support lock must load an unchanged conversation.");
            }
            var before = new Before(
                c.Status,
                c.AssignedStaffId,
                c.AssignedAt,
                c.ResolvedAt,
                c.ClosedAt,
                c.UpdatedAt,
                c.LastMessageAt,
                c.Version,
                c.CustomerId,
                c.VenueId,
                c.TournamentId,
                c.InitiatedByUserId,
                c.CreatedAt,
                c.Subject);
            var changed = !reopen || c.Status == ConversationStatus.Resolved;
            if (changed && c.Version == long.MaxValue)
            {
                throw new ConflictException("Support version exhausted.");
            }
            var actorSummary = await Summary(actor, attemptToken);
            var now = clock.GetUtcNow().UtcDateTime;
            now = new DateTime(now.Ticks - now.Ticks % 10, DateTimeKind.Utc);
            string? eventType = null;
            if (c.CustomerId == actor && c.Status == ConversationStatus.Resolved)
            {
                c.Status = SupportStatusContract.ToStored(SupportStatusContract.Open, c.AssignedStaffId);
                c.ResolvedAt = null;
                eventType = "REOPENED";
            }
            else if (!reopen && c.CustomerId != actor && c.AssignedStaffId != actor)
            {
                c.AssignedStaffId = actor;
                c.AssignedAt = now;
                if (SupportStatusContract.ToApi(c.Status) == SupportStatusContract.Open)
                {
                    c.Status = SupportStatusContract.ToStored(SupportStatusContract.Open, actor);
                }
                eventType = before.Assignee.HasValue ? "REASSIGNED" : "ASSIGNED";
            }
            Message? message = null;
            if (!reopen)
            {
                message = new()
                {
                    Conversation = c,
                    ConversationId = c.Id,
                    SenderId = actor,
                    Content = content!,
                    SentAt = now,
                    IsDeleted = false
                };
                store.StageMessage(message);
            }
            if (eventType is not null)
            {
                var lifecycle = await events.StageAsync(
                    c,
                    eventType,
                    before.Status,
                    before.Assignee,
                    eventType == "REOPENED" ? "Khách hàng yêu cầu tiếp tục hỗ trợ." :
                        (actorSummary.FullName ?? actorSummary.Username) + " đã tiếp nhận hội thoại khi trả lời.",
                    attemptToken);
                // Explicit reopen is lifecycle activity without a message. Use its actual audit timestamp.
                if (reopen)
                {
                    now = lifecycle.CreatedAt;
                }
            }
            if (changed)
            {
                c.Version = before.Version + 1;
                c.UpdatedAt = now;
                c.LastMessageAt = now;
            }

            await Authorize(actor, c, reopen, attemptToken);
            actorSummary = await Summary(actor, attemptToken);
            // Other participants may be inactive: do not import creation's ACTIVE+USER rule.
            var customer = c.CustomerId == actor ? actorSummary : await Summary(c.CustomerId, attemptToken);
            var assignee = c.AssignedStaffId is int assigned ? (assigned == actor ? actorSummary : await Summary(assigned, attemptToken)) : null;
            Verify(c, before, message, actor, changed, eventType, content, now);
            return new Saved(c, message, actorSummary, customer, assignee);
        }, token); // Confirmed commit before any response DTO or generated message ID is returned.
    }
    private void Verify(
        Conversation c,
        Before b,
        Message? message,
        int actor,
        bool changed,
        string? eventType,
        string? content,
        DateTime now)
    {
        var customer = b.Customer == actor;
        var takeover = message is not null && !customer && b.Assignee != actor;
        var reopened = customer && b.Status == ConversationStatus.Resolved;
        var requiredEvent = reopened ? "REOPENED" : takeover ? (b.Assignee.HasValue ? "REASSIGNED" : "ASSIGNED") : null;
        var expectedAssignee = takeover ? actor : b.Assignee;
        var expectedStatus = reopened ? SupportStatusContract.ToStored(SupportStatusContract.Open, b.Assignee) :
            takeover
                && SupportStatusContract.ToApi(b.Status) == SupportStatusContract.Open ? ConversationStatus.InProgress : b.Status;
        var staged = db.ChangeTracker.Entries<SupportConversationEvent>()
            .Where(e => e.State == EntityState.Added
                && e.Entity.ConversationId == c.Id)
            .Select(e => e.Entity)
            .ToArray();
        var messages = db.ChangeTracker.Entries<Message>()
            .Where(e => e.State == EntityState.Added
                && e.Entity.ConversationId == c.Id)
            .ToArray();
        if (eventType != requiredEvent || changed != (message is not null || reopened) ||
            db.Entry(c).State != (changed ? EntityState.Modified : EntityState.Unchanged)
            ||
            c.CustomerId != b.Customer
            || c.VenueId != b.Venue
            || c.TournamentId != b.Tournament
            || c.InitiatedByUserId != b.Initiator
            ||
            c.CreatedAt != b.CreatedAt
            || c.Subject != b.Subject
            || c.ClosedAt != b.ClosedAt
            || c.Status != expectedStatus
            ||
            c.AssignedStaffId != expectedAssignee
            || c.AssignedAt != (takeover ? now : b.AssignedAt)
            || c.ResolvedAt != (reopened ? null : b.ResolvedAt)
            ||
            c.Version != b.Version + (changed ? 1 : 0)
            || db.Entry(c).Property(x => x.Version).OriginalValue != b.Version
            ||
            c.UpdatedAt != (changed ? now : b.UpdatedAt)
            || c.LastMessageAt != (changed ? now : b.LastMessageAt)
            ||
            messages.Length != (message is null ? 0 : 1)
            ||
            (message is not null
                && (!ReferenceEquals(messages.Single().Entity, message)
                || !ReferenceEquals(message.Conversation, c)
                ||
                message.Id != 0
                || !db.Entry(message).Property(m => m.Id).IsTemporary
                || message.SenderId != actor
                || message.Content != content
                ||
                message.IsDeleted
                || message.EditedAt != null
                || message.SentAt != now))
            ||
            staged.Length != (eventType is null ? 0 : 1)
            || staged.Any(e => e.EventType != eventType
                || e.ActorUserId != actor
                ||
                e.OldStatus != SupportStatusContract.ToApi(b.Status)
                || e.NewStatus != SupportStatusContract.ToApi(c.Status)
                ||
                e.OldAssigneeId != b.Assignee
                || e.NewAssigneeId != expectedAssignee
                || e.CreatedAt.Kind != DateTimeKind.Utc
                || e.Note?.Length > 500))
        {
            throw new ConflictException("Incomplete Support reply/reopen operation.");
        }
    }
}
