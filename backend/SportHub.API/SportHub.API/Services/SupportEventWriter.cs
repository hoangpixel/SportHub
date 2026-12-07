using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Support;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Stages J2EE lifecycle events only. Caller owns authorization, mutation, version and commit.
public sealed class SupportEventWriter(
    ISupportActorContext actor,
    ISupportWorkflowStore store,
    TimeProvider clock,
    AppDbContext db)
{
    public async Task<SupportConversationEvent> StageAsync(Conversation conversation, string eventType,
        ConversationStatus? oldStatus, int? oldAssigneeId, string? note, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        if (conversation.Id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(conversation));
        }
        var entry = await BuildAsync(conversation, eventType, oldStatus, oldAssigneeId, note, token);
        store.StageEvent(entry);
        return entry;
    }

    // For a new database-generated aggregate only. The caller must stage Conversation first
    // through the same scoped store; no persisted/fabricated ID or intermediate SaveChanges.
    public async Task<SupportConversationEvent> StageCreationAsync(
        Conversation conversation,
        string eventType,
        string? note,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        if (eventType is not ("CREATED" or "ASSIGNED"))
        {
            throw new ArgumentException("Unknown Support creation event.", nameof(eventType));
        }
        RequireNewAggregate(conversation);
        var entry = await BuildAsync(conversation, eventType, null, null, note, token);
        RequireNewAggregate(conversation); // Actor validation is asynchronous; validate again before staging.
        var prior = db.ChangeTracker.Entries<SupportConversationEvent>()
            .Where(e => e.State == EntityState.Added
                && ReferenceEquals(e.Entity.Conversation, conversation))
            .Select(e => e.Entity)
            .ToArray();
        if ((eventType == "CREATED" && prior.Length != 0) ||
            (eventType == "ASSIGNED" && (prior.Length != 1 || prior[0].EventType != "CREATED" ||
                prior[0].ActorUserId != entry.ActorUserId || conversation.AssignedStaffId != entry.ActorUserId)))
        {
            throw new InvalidOperationException("Support creation events require CREATED followed by optional self-ASSIGNED.");
        }
        entry.Conversation = conversation;
        store.StageEvent(entry);
        return entry;
    }

    private void RequireNewAggregate(Conversation conversation)
    {
        var tracked = db.ChangeTracker.Entries<Conversation>().SingleOrDefault(e => ReferenceEquals(e.Entity, conversation));
        if (tracked is null || tracked.State != EntityState.Added || conversation.Id != 0 ||
            !tracked.Property(c => c.Id).IsTemporary || db.Database.CurrentTransaction is null ||
            !ReferenceEquals(store.Events.Provider, db.Set<SupportConversationEvent>().AsQueryable().Provider))
        {
            throw new InvalidOperationException("Support creation requires a new temporary-key aggregate and store in the same active context.");
        }
    }

    private async Task<SupportConversationEvent> BuildAsync(Conversation conversation, string eventType,
        ConversationStatus? oldStatus, int? oldAssigneeId, string? note, CancellationToken token)
    {
        if (eventType is not ("CREATED" or "ASSIGNED" or "REASSIGNED" or "REOPENED" or "RESOLVED" or "CLOSED"))
        {
            throw new ArgumentException("Unknown Support lifecycle event.", nameof(eventType));
        }
        if (oldAssigneeId is <= 0 || conversation.AssignedStaffId is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(oldAssigneeId));
        }
        var now = clock.GetUtcNow().UtcDateTime;
        var entry = new SupportConversationEvent
        {
            ConversationId = conversation.Id,
            ActorUserId = await actor.RequireActiveActorIdAsync(token),
            EventType = eventType,
            OldStatus = oldStatus.HasValue ? SupportStatusContract.ToApi(oldStatus.Value) : null,
            NewStatus = SupportStatusContract.ToApi(conversation.Status),
            OldAssigneeId = oldAssigneeId,
            NewAssigneeId = conversation.AssignedStaffId,
            Note = note is null ? null : note[..Math.Min(500, note.Length)],
            CreatedAt = new DateTime(now.Ticks - now.Ticks % 10, DateTimeKind.Utc)
        };
        return entry;
    }
}
