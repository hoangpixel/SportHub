using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Support;
using SportHub.API.DTOs.Support;
using SportHub.API.Exceptions;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Pure reads: no writer runner/locks/SaveChanges. Precheck, count, page and response check
// can observe different committed states; neither snapshots nor linearizable revocation.
public sealed class SupportEventHistoryService(AppDbContext db, ISupportActorContext actors,
    ISupportAccessPolicy policy) : ISupportEventHistoryService
{
    private async Task SameActor(int actor, CancellationToken token)
    {
        if (await actors.RequireActiveActorIdAsync(token) != actor)
        {
            throw new SupportAuthenticationRequiredException();
        }
    }
    private async Task<IQueryable<Entities.Conversation>> Visible(int actor, CancellationToken token)
    {
        await SameActor(actor, token);
        var source = db.Conversations.AsNoTracking();
        var operators = await policy.ApplyVisibleToAsync(source, actor, token);
        return source.Where(c => c.CustomerId == actor || operators.Any(v => v.Id == c.Id));
    }
    private async Task<int> Parent(int actor, int id, int? expectedCustomer, CancellationToken token)
    {
        await SameActor(actor, token);
        if (expectedCustomer.HasValue)
        {
            // One final SQL read observes visibility AND the relationship used for privacy mode.
            // Changes after this statement remain possible; this is not linearizable revocation.
            var current = await (await FinalParentSource(actor, id, token)).SingleOrDefaultAsync(token)
                ?? throw new SupportAccessDeniedException();
            if (current != expectedCustomer.Value)
            {
                throw new ConflictException("Support history relationship changed.");
            }
            return current;
        }
        var customer = await db.Conversations
            .AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => (int?)c.CustomerId)
            .SingleOrDefaultAsync(token)
            ?? throw new KeyNotFoundException();
        if (!await (await Visible(actor, token)).AnyAsync(c => c.Id == id, token))
        {
            throw new SupportAccessDeniedException();
        }
        return customer;
    }
    // This exact bounded authorized expression is also inspected by provider-translation tests.
    private async Task<IQueryable<int?>> FinalParentSource(int actor, int id, CancellationToken token) =>
        (await Visible(actor, token)).Where(c => c.Id == id).Select(c => (int?)c.CustomerId);
    // Keep this actual count/page source inspectable by provider-translation tests.
    private async Task<IQueryable<Entities.SupportConversationEvent>> Source(
        int actor,
        int id,
        CancellationToken token) =>
        SupportEventHistoryQueries.Authorized(
            db.Set<Entities.SupportConversationEvent>(),
            await Visible(actor, token),
            id);

    public async Task<SupportReadPage<SupportHistoryEventResponse>> ReadAsync(
        int conversationId,
        int page = 0,
        int size = 30,
        CancellationToken token = default)
    {
        if (conversationId <= 0)
        {
            throw new ArgumentException("Invalid Support conversation.");
        }
        var offset = SupportReadQueries.Offset(page, size);
        var actor = await actors.RequireActiveActorIdAsync(token);
        var customer = await Parent(actor, conversationId, null, token);
        var count = await SupportEventHistoryQueries
            .Count(await Source(
            actor,
            conversationId,
            token))
            .SingleOrDefaultAsync(token);
        if (count > int.MaxValue)
        {
            throw new ConflictException("Support history count unavailable.");
        }
        var items = await SupportEventHistoryQueries.Page(await Source(actor, conversationId, token),
            db.Users, actor, customer == actor, offset, size).ToListAsync(token);
        await Parent(actor, conversationId, customer, token);
        if (items.Count > size || items.Select(e => e.Id).Distinct().Count() != items.Count)
        {
            throw new ConflictException("Invalid Support history page.");
        }
        var validated = items.Select(e => Validate(e, conversationId)).ToArray();
        return new(validated, page, size, (int)count);
    }
    private static SupportHistoryEventResponse Validate(SupportHistoryEventResponse e, int conversationId)
    {
        const string open = SupportStatusContract.Open, resolved = SupportStatusContract.Resolved, closed = SupportStatusContract.Closed;
        var sameAssignee = e.OldAssigneeId == e.NewAssigneeId;
        var transition = e.EventType switch
        {
            "CREATED" => e.OldStatus is null && e.NewStatus == open && e.OldAssigneeId is null &&
                (!e.NewAssigneeId.HasValue || e.NewAssigneeId == e.ActorUserId),
            "ASSIGNED" => e.OldAssigneeId is null && e.NewAssigneeId.HasValue
                &&
                (e.OldStatus is null ? e.NewStatus == open
                    && e.NewAssigneeId == e.ActorUserId : e.OldStatus is open or resolved
                    && e.NewStatus == e.OldStatus),
            "REASSIGNED" => e.OldAssigneeId.HasValue && e.NewAssigneeId.HasValue && !sameAssignee &&
                e.OldStatus is open or resolved && e.NewStatus == e.OldStatus,
            "REOPENED" => e.OldStatus is resolved or closed && e.NewStatus == open && sameAssignee,
            "RESOLVED" => e.OldStatus == open && e.NewStatus == resolved && sameAssignee,
            "CLOSED" => e.OldStatus is open or resolved && e.NewStatus == closed && sameAssignee,
            _ => false
        };
        if (e.Id <= 0 || e.ConversationId != conversationId || e.ActorUserId <= 0 ||
            e.OldAssigneeId is <= 0 || e.NewAssigneeId is <= 0 || !transition || e.Note?.Length > 500 ||
            e.CreatedAt == default || e.CreatedAt.Kind == DateTimeKind.Local)
        {
            throw new ConflictException("Invalid Support history page.");
        }        // datetime(6) stores the UTC wall-clock value. Unspecified is tagged, never shifted
        // through the machine timezone. No persisted field is changed.
        return e with { CreatedAt = DateTime.SpecifyKind(e.CreatedAt, DateTimeKind.Utc) };
    }
}
