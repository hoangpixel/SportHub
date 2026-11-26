using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportEventWriterTests
{
    [Theory]
    [InlineData("CREATED")][InlineData("ASSIGNED")][InlineData("REASSIGNED")]
    [InlineData("REOPENED")][InlineData("RESOLVED")][InlineData("CLOSED")]
    public async Task StagesOnlyApprovedLifecycleEventWithServerActorAndUtcClock(string type)
    {
        using var db = Context();
        var actor = new Actor(); var store = new EventStore(); var clock = new Clock();
        var conversation = new Conversation { Id = 5, Status = ConversationStatus.Resolved, AssignedStaffId = 9, Version = 4 };
        var entry = await new SupportEventWriter(actor, store, clock, db).StageAsync(conversation, type,
            ConversationStatus.InProgress, 8, new string('x', 501));
        Assert.Same(entry, Assert.Single(store.Added)); Assert.Equal(7, entry.ActorUserId);
        Assert.Equal("OPEN", entry.OldStatus); Assert.Equal("RESOLVED", entry.NewStatus);
        Assert.Equal(8, entry.OldAssigneeId); Assert.Equal(9, entry.NewAssigneeId); Assert.Equal(500, entry.Note!.Length);
        Assert.Equal(DateTimeKind.Utc, entry.CreatedAt.Kind); Assert.Equal(0, entry.CreatedAt.Ticks % 10);
        Assert.Equal(clock.GetUtcNow().UtcDateTime.Ticks / 10, entry.CreatedAt.Ticks / 10);
        Assert.Equal(4, conversation.Version); Assert.Equal(ConversationStatus.Resolved, conversation.Status);
        Assert.Equal(1, actor.Loads);
    }
    [Fact]
    public async Task NoMessageSentEventAndNoClientActorOrStatusMutation()
    {
        using var db = Context();
        var store = new EventStore(); var writer = new SupportEventWriter(new Actor(), store, new Clock(), db);
        await Assert.ThrowsAsync<ArgumentException>(() => writer.StageAsync(new Conversation { Id = 1 }, "MESSAGE_SENT", null, null, null));
        Assert.Empty(store.Added);
        var entry = await writer.StageAsync(new Conversation { Id = 1 }, "CREATED", null, null, null);
        Assert.Null(entry.OldStatus); Assert.Null(entry.OldAssigneeId); Assert.Null(entry.NewAssigneeId); Assert.Null(entry.Note);
    }
    [Fact]
    public async Task DeniedOrCancelledActorDoesNotStageEvent()
    {
        using var db = Context();
        var store = new EventStore(); var actor = new Actor { Denied = true }; var writer = new SupportEventWriter(actor, store, new Clock(), db);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => writer.StageAsync(new Conversation { Id = 1 }, "CREATED", null, null, null));
        actor.Denied = false;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => writer.StageAsync(new Conversation { Id = 1 }, "CREATED", null, null, null, new CancellationToken(true)));
        Assert.Empty(store.Added);
    }
    private static AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private sealed class Clock : TimeProvider
    { public override DateTimeOffset GetUtcNow() => new(new DateTime(2026, 11, 24, 1, 2, 3, DateTimeKind.Utc).AddTicks(123)); }
    private sealed class Actor : ISupportActorContext
    {
        public int Loads; public bool Denied;
        public int RequireActorId() => 7;
        public Task<int> RequireActiveActorIdAsync(CancellationToken token = default)
        { token.ThrowIfCancellationRequested(); Loads++; if (Denied) throw new SupportAccessDeniedException(); return Task.FromResult(7); }
    }
    private sealed class EventStore : ISupportWorkflowStore
    {
        public List<SupportConversationEvent> Added = [];
        public void StageEvent(SupportConversationEvent entry) => Added.Add(entry);
        public IQueryable<Conversation> Conversations => throw new NotSupportedException();
        public IQueryable<Message> PublicMessages => throw new NotSupportedException();
        public IQueryable<SupportConversationEvent> Events => throw new NotSupportedException();
        public IQueryable<SupportContactGrant> Grants => throw new NotSupportedException();
        public Task<Conversation?> LockConversationAsync(int id, CancellationToken token = default) => throw new NotSupportedException();
        public void StageConversation(Conversation c) => throw new NotSupportedException();
        public void StageMessage(Message m) => throw new NotSupportedException();
        public void StageGrant(SupportContactGrant g) => throw new NotSupportedException();
        public void StageGrantRemoval(SupportContactGrant g) => throw new NotSupportedException();
    }
}

public sealed class SupportEventAppendOnlyTests
{
    [Theory]
    [InlineData(false, false)][InlineData(false, true)][InlineData(true, false)][InlineData(true, true)]
    public async Task ChangedOrDeletedHistoricalEventsAreRejectedForSyncAndAsyncSave(bool asyncSave, bool delete)
    {
        using var db = Context(); var entry = new SupportConversationEvent { Id = 1, EventType = "CREATED", NewStatus = "OPEN" };
        db.Add(entry); await db.SaveChangesAsync(); db.ChangeTracker.AutoDetectChangesEnabled = false;
        if (delete) db.Remove(entry); else entry.Note = "attempted rewrite";
        if (asyncSave) await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
        else Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }
    [Fact]
    public async Task NewEventsAndUnrelatedMessageChangesRemainAllowed()
    {
        using var db = Context(); var m = new Message { Content = "before" }; db.Add(m); await db.SaveChangesAsync();
        m.Content = "after"; db.Add(new SupportConversationEvent { EventType = "ASSIGNED", NewStatus = "OPEN" });
        await db.SaveChangesAsync(); Assert.Equal("after", (await db.Messages.SingleAsync()).Content);
        Assert.Single(await db.Set<SupportConversationEvent>().ToListAsync());
    }
    [Fact]
    public async Task DisabledChangeDetectionForOtherEntitiesIsNotOverridden()
    {
        using var db = Context(); var m = new Message { Content = "before" }; db.Add(m); await db.SaveChangesAsync();
        db.ChangeTracker.AutoDetectChangesEnabled = false; m.Content = "after";
        Assert.Equal(0, await db.SaveChangesAsync()); // Support guard must not change other modules' detection contract.
        db.ChangeTracker.Clear(); Assert.Equal("before", (await db.Messages.SingleAsync()).Content);
    }
    private static AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).AddInterceptors(new SupportEventAppendOnlyInterceptor()).Options);
}
