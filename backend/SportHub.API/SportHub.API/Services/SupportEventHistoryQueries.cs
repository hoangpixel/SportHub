using Microsoft.EntityFrameworkCore;
using SportHub.API.DTOs.Support;
using SportHub.API.Entities;

namespace SportHub.API.Services;

// Pure SQL expression composition. Service passes fresh Policy B-authorized parents for
// BOTH count and page. No enumeration, tracking, actor-per-event lookup or note post-redaction.
public static class SupportEventHistoryQueries
{
    public static IQueryable<SupportConversationEvent> Authorized(IQueryable<SupportConversationEvent> source,
        IQueryable<Conversation> visibleParents, int conversationId) => source
            .AsNoTracking()
            .Where(e => e.ConversationId == conversationId && visibleParents.Any(c => c.Id == e.ConversationId));

    // One aggregate row, or no row for empty history (SingleOrDefaultAsync returns zero).
    // Exposed as an IQueryable so tests translate the actual production COUNT expression.
    public static IQueryable<long> Count(IQueryable<SupportConversationEvent> source) =>
        source.GroupBy(_ => 1).Select(group => group.LongCount());

    public static IQueryable<SupportHistoryEventResponse> Page(IQueryable<SupportConversationEvent> source,
        IQueryable<User> users, int actorId, bool customer, int offset, int size)
    {
        var rows = (from entry in source
                    join user in users.AsNoTracking() on entry.ActorUserId equals user.Id into actors
                    from user in actors.DefaultIfEmpty()
                    select new
                    {
                        Entry = entry,
                        Actor = user
                    })
                   .OrderByDescending(r => r.Entry.Id).Skip(offset).Take(size);
        // Separate expression branches: the customer's expression never references Entry.Note.
        // Operator projection also guards against becoming the customer in this SQL read view.
        var projected = customer
            ? rows.Select(r => new SupportHistoryEventResponse(r.Entry.Id, r.Entry.ConversationId, r.Entry.ActorUserId,
                r.Actor == null || r.Actor.Profile == null ? null : r.Actor.Profile.FullName,
                r.Entry.EventType, r.Entry.OldStatus, r.Entry.NewStatus, r.Entry.OldAssigneeId,
                r.Entry.NewAssigneeId, null, r.Entry.CreatedAt))
            : rows.Select(r => new SupportHistoryEventResponse(
                r.Entry.Id,
                r.Entry.ConversationId,
                r.Entry.ActorUserId,
                r.Actor == null || r.Actor.Profile == null ? null : r.Actor.Profile.FullName,
                r.Entry.EventType,
                r.Entry.OldStatus,
                r.Entry.NewStatus,
                r.Entry.OldAssigneeId,
                r.Entry.NewAssigneeId,
                r.Entry.Conversation!.CustomerId != actorId ? r.Entry.Note : null,
                r.Entry.CreatedAt));
        return projected;
    }
}
