using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Support;
using SportHub.API.DTOs.Support;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Creation only. Each callback invocation loads fresh authority and constructs a fresh graph.
// Final authorization is a pre-save boundary, not a lock against concurrent permission revocation.
public sealed class SupportCreationService(
    AppDbContext db,
    ISupportActorContext actors,
    ISupportAccessPolicy policy,
    ISupportResourceOwnershipReader ownership,
    ISupportWorkflowStore store,
    SupportEventWriter events,
    SupportTransaction transaction,
    TimeProvider clock,
    SupportConversationHints? hints = null) : ISupportCreationService
{
    private sealed record Authority(SupportScope Scope, SupportUserSummary Customer);
    private sealed record Created(
        Conversation Conversation,
        Message Message,
        SupportUserSummary Customer,
        SupportUserSummary? AssignedStaff);

    public Task<SupportConversationResponse> CreateCustomerAsync(
        CreateSupportConversationRequest request,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return CreateAsync(Text(request.Subject, 200), Text(request.InitialMessage, 10000), null, null, token);
    }
    public Task<SupportConversationResponse> CreateOperatorAsync(
        CreateStaffSupportConversationRequest request,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.CustomerUserId <= 0)
        {
            throw new ArgumentException("Invalid Support customer.");
        }
        return CreateAsync(
            Text(request.Subject, 200),
            Text(request.InitialMessage, 10000),
            request.CustomerUserId,
            request.VenueId,
            token);
    }
    private static string Text(string? text, int maximum)
    {
        // Pinned J2EE validates raw lengths before trim; request annotations use the same limits.
        if (string.IsNullOrWhiteSpace(text) || text.Length > maximum)
        {
            throw new ArgumentException("Invalid Support subject or initial message.");
        }
        return text.Trim();
    }
    private async Task SameActor(int expected, CancellationToken token)
    {
        if (await actors.RequireActiveActorIdAsync(token) != expected)
        {
            throw new SupportAuthenticationRequiredException();
        }
    }
    private async Task<SupportUserSummary> Summary(int id, bool customer, CancellationToken token)
    {
        var summary = await SupportReadQueries.Users(db.Users
            .AsNoTracking()
            .Where(u => u.Id == id
                && u.Status == UserStatus.Active))
            .SingleOrDefaultAsync(token);
        if (customer && (summary is null || !summary.Roles.Contains("USER", StringComparer.Ordinal)))
        {
            throw new ArgumentException("Invalid Support customer.");
        }
        return summary ?? throw new SupportAccessDeniedException();
    }
    private async Task<Authority> AuthorizeOperator(
        int actor,
        int customer,
        int? requestedVenue,
        CancellationToken token)
    {
        await SameActor(actor, token);
        await policy.RequireOperatorAsync(actor, token);
        var target = await Summary(customer, true, token);
        var employmentVenues = await policy.ReadEmploymentContactVenuesAsync(actor, customer, token);
        if (employmentVenues is not null)
        {
            if (employmentVenues.Count == 0)
            {
                throw new SupportAccessDeniedException();
            }
            if (requestedVenue is null && employmentVenues.Count > 1)
            {
                throw new ConflictException("Chọn cơ sở để tạo cuộc hội thoại.");
            }
            var venueId = requestedVenue ?? employmentVenues[0];
            if (!employmentVenues.Contains(venueId))
            {
                throw new SupportAccessDeniedException();
            }
            await SameActor(actor, token);
            return new(new SupportScope(venueId, null), target);
        }
        if (requestedVenue.HasValue)
        {
            throw new SupportAccessDeniedException();
        }
        var grants = await store.Grants
            .Where(g => g.OperatorId == actor
                && g.CustomerId == customer)
            .Take(2)
            .ToArrayAsync(token);
        if (grants.Length > 1)
        {
            throw new ConflictException("Ambiguous Support contact scope.");
        }
        var grant = grants.SingleOrDefault();
        SupportScope scope;
        try
        {
            scope = new SupportScope(grant?.VenueId, grant?.TournamentId);
        }
        catch (ArgumentException)
        {
            throw new ConflictException("Invalid Support contact scope.");
        }
        await policy.RequireContactAsync(actor, customer, token);
        var admin = await policy.IsAdminAsync(actor, token);
        if (scope.IsGeneral)
        {
            if (!admin && !await policy.CanReplyGeneralAsync(actor, token))
            {
                throw new SupportAccessDeniedException();
            }
        }
        else
        {
            // Contact bypass must never replace final SCOPED manage/ownership authorization.
            if (!admin && !await policy.HasPermissionAsync(actor, Permissions.ManageSupport, token))
            {
                throw new SupportAccessDeniedException();
            }
            var owner = await policy.HasRoleAsync(actor, "OWNER", token);
            if (scope.VenueId is int venue)
            {
                var resource = await ownership.ReadVenueAsync(venue, token);
                if (resource?.VenueId != venue || (!admin && owner && resource.OwnerUserId != actor))
                {
                    throw new SupportAccessDeniedException();
                }
            }
            if (scope.TournamentId is int tournament)
            {
                var resource = await ownership.ReadTournamentAsync(tournament, token);
                if (resource?.TournamentId != tournament || (!admin && owner && !resource.IsOwnedBy(actor)))
                {
                    throw new SupportAccessDeniedException();
                }
            }
        }
        await SameActor(actor, token);
        return new(scope, target);
    }
    private async Task<SupportConversationResponse> CreateAsync(
        string subject,
        string content,
        int? targetId,
        int? venueId,
        CancellationToken token)
    {
        // Only immutable request scalars are captured. No tracked entities or authority survive retry.
        var saved = await transaction.RunAsync(async attemptToken =>
        {
            var actor = await actors.RequireActiveActorIdAsync(attemptToken);
            var authority = targetId.HasValue ? await AuthorizeOperator(actor, targetId.Value, venueId, attemptToken) :
                new Authority(new SupportScope(null, null), await Summary(actor, false, attemptToken));
            var actorSummary = targetId.HasValue ? await Summary(actor, false, attemptToken) : authority.Customer;
            var now = clock.GetUtcNow().UtcDateTime;
            now = new DateTime(now.Ticks - now.Ticks % 10, DateTimeKind.Utc);
            var assigned = targetId.HasValue ? actor : (int?)null;
            var conversation = new Conversation
            {
                CustomerId = targetId ?? actor,
                InitiatedByUserId = actor,
                Subject = subject,
                VenueId = authority.Scope.VenueId,
                TournamentId = authority.Scope.TournamentId,
                AssignedStaffId = assigned,
                AssignedAt = assigned.HasValue ? now : null,
                Status = SupportStatusContract.ToStored(SupportStatusContract.Open, assigned),
                Version = 0,
                CreatedAt = now,
                UpdatedAt = now,
                LastMessageAt = now
            };
            var message = new Message
            {
                Conversation = conversation,
                SenderId = actor,
                Content = content,
                SentAt = now,
                IsDeleted = false
            };
            store.StageConversation(conversation);
            store.StageMessage(message);
            await events.StageCreationAsync(conversation, "CREATED", "Đã tạo cuộc hội thoại.", attemptToken);
            if (assigned.HasValue)
            {
                await events.StageCreationAsync(
                    conversation,
                    "ASSIGNED",
                    (actorSummary.FullName ?? actorSummary.Username) + " đã nhận xử lý yêu cầu của bạn.",
                    attemptToken);
            }
            // Re-resolve target, capabilities, grant-derived scope and ownership after staging.
            // A scope change rejects the whole attempt rather than changing the staged aggregate.
            SupportUserSummary customerSummary;
            if (targetId.HasValue)
            {
                var latest = await AuthorizeOperator(actor, targetId.Value, venueId, attemptToken);
                if (latest.Scope != authority.Scope)
                {
                    throw new SupportAccessDeniedException();
                }
                customerSummary = latest.Customer;
                actorSummary = await Summary(actor, false, attemptToken);
            }
            else
            {
                await SameActor(actor, attemptToken);
                customerSummary = await Summary(actor, false, attemptToken);
            }
            VerifyAggregate(
                conversation,
                message,
                actor,
                targetId ?? actor,
                authority.Scope,
                assigned.HasValue,
                content);
            return new Created(conversation, message, customerSummary, assigned.HasValue ? actorSummary : null);
        }, token);
        // RunAsync returns only after SaveChanges and confirmed commit, so generated IDs are now usable.
        var c = saved.Conversation;
        if (c.Id <= 0)
        {
            throw new SupportTransactionUnavailableException(new InvalidOperationException("Missing generated Support identity."));
        }
        if (hints is not null)
        {
            await hints.ChangedAsync(c.Id, c.Version, saved.Message.Id);
        }
        return new(c.Id, saved.Customer, saved.AssignedStaff, c.Subject, SupportStatusContract.ToApi(c.Status),
            c.VenueId, c.TournamentId, c.InitiatedByUserId, c.CreatedAt, c.UpdatedAt, c.LastMessageAt,
            c.AssignedAt, c.ResolvedAt, c.ClosedAt, c.Version);
    }
    private void VerifyAggregate(
        Conversation c,
        Message message,
        int actor,
        int customer,
        SupportScope scope,
        bool assigned,
        string content)
    {
        var staged = db.ChangeTracker.Entries<SupportConversationEvent>()
            .Where(e => e.State == EntityState.Added
                && ReferenceEquals(e.Entity.Conversation, c))
            .Select(e => e.Entity)
            .ToArray();
        var types = assigned ? new[] { "CREATED", "ASSIGNED" } : new[] { "CREATED" };
        if (db.Entry(c).State != EntityState.Added || c.Id != 0 || !db.Entry(c).Property(x => x.Id).IsTemporary ||
            c.CustomerId != customer || c.InitiatedByUserId != actor || c.Version != 0
            ||
            c.VenueId != scope.VenueId
            || c.TournamentId != scope.TournamentId
            || c.AssignedStaffId != (assigned ? actor : (int?)null)
            ||
            c.Status != SupportStatusContract.ToStored(SupportStatusContract.Open, c.AssignedStaffId)
            ||
            c.AssignedAt.HasValue != assigned
            || db.Entry(message).State != EntityState.Added
            || message.IsDeleted
            ||
            !ReferenceEquals(message.Conversation, c)
            || message.SenderId != actor
            || message.Content != content
            || c.LastMessageAt != message.SentAt
            ||
            db.ChangeTracker.Entries<Message>().Count(e => e.State == EntityState.Added
                && ReferenceEquals(e.Entity.Conversation, c)) != 1
            ||
            !staged.Select(e => e.EventType).SequenceEqual(types)
            ||
            staged.Any(e => e.ActorUserId != actor
                || e.OldStatus != null
                || e.NewStatus != SupportStatusContract.Open
                ||
                e.OldAssigneeId != null
                || e.NewAssigneeId != c.AssignedStaffId
                || e.CreatedAt.Kind != DateTimeKind.Utc
                || e.Note?.Length > 500))
        {
            throw new ConflictException("Incomplete Support creation aggregate.");
        }
    }
}
