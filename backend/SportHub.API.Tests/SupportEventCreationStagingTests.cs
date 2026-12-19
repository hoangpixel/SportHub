using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportEventCreationStagingTests
{
    [Theory]
    [InlineData(false)][InlineData(true)]
    public async Task TemporaryKeyAggregateStagesBeforeOneRunnerSaveAndPersistsViaOfflineBridge(bool assigned)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        using var persisted = new PersistenceContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).AddInterceptors(new SupportEventAppendOnlyInterceptor()).Options);
        var store = new SupportWorkflowStore(db); var actor = new Actor(); var clock = new Clock();
        var writer = new SupportEventWriter(actor, store, clock, db);
        Conversation? conversation = null; Message? message = null;
        var events = new List<SupportConversationEvent>();
        db.SaveImplementation = async token =>
        {
            // Recording provider has no SQL engine. At the runner's sole Save boundary,
            // transfer the navigation graph to genuine EF InMemory generated-key storage.
            // This mutates these test objects' keys; it is NOT a production persistence path
            // or evidence of MySQL generated-key propagation/rollback/command ordering.
            persisted.Add(conversation!); // Includes its fixed-up Messages navigation.
            persisted.AddRange(events);
            return await persisted.SaveChangesAsync(token);
        };
        await new SupportTransaction(db).RunAsync(async token =>
        {
            conversation = new Conversation { CustomerId = 100, InitiatedByUserId = 7, Version = 0,
                AssignedStaffId = assigned ? 7 : null, Status = assigned ? ConversationStatus.InProgress : ConversationStatus.Pending };
            Assert.Equal(0, conversation.Id);
            store.StageConversation(conversation);
            Assert.Equal(0, conversation.Id); Assert.True(db.Entry(conversation).Property(c => c.Id).IsTemporary);
            var temporaryId = db.Entry(conversation).Property(c => c.Id).CurrentValue;
            Assert.True(temporaryId < 0);
            message = new Message { Conversation = conversation, SenderId = 7, Content = "initial public text", SentAt = clock.GetUtcNow().UtcDateTime };
            store.StageMessage(message);
            events.Add(await writer.StageCreationAsync(conversation, "CREATED", new string('n', 501), token));
            if (assigned) events.Add(await writer.StageCreationAsync(conversation, "ASSIGNED", null, token));
            foreach (var e in events)
            {
                Assert.Same(conversation, e.Conversation);
                Assert.Equal(temporaryId, db.Entry(e).Property(x => x.ConversationId).CurrentValue);
                Assert.Equal(EntityState.Added, db.Entry(e).State);
                Assert.Equal(7, e.ActorUserId); Assert.Null(e.OldStatus); Assert.Null(e.OldAssigneeId);
                Assert.Equal(assigned ? 7 : (int?)null, e.NewAssigneeId); Assert.Equal("OPEN", e.NewStatus);
                Assert.Equal(DateTimeKind.Utc, e.CreatedAt.Kind); Assert.Equal(0, e.CreatedAt.Ticks % 10);
            }
            Assert.Equal(500, events[0].Note!.Length);
            Assert.Equal(temporaryId, db.Entry(message).Property(m => m.ConversationId).CurrentValue);
            Assert.Equal(assigned ? new[] { "CREATED", "ASSIGNED" } : new[] { "CREATED" }, events.Select(e => e.EventType));
            Assert.Equal(assigned ? 5 : 4, db.ChangeTracker.Entries().Count());
            var outbox = Assert.Single(db.ChangeTracker.Entries<SupportNotificationOutbox>());
            Assert.Equal(EntityState.Added, outbox.State);
            Assert.Same(conversation, outbox.Entity.Conversation); Assert.Same(message, outbox.Entity.Message);
            Assert.Equal(0, db.Saves); Assert.Equal(0, persisted.Saves);
            Assert.Empty(await persisted.Conversations.ToListAsync());
            return 1;
        });
        Assert.Equal(1, db.Saves); Assert.Equal(1, persisted.Saves);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "SAVE", "COMMIT", "DISPOSE" }, connection.Log);
        var row = Assert.Single(await persisted.Conversations.AsNoTracking().ToListAsync());
        Assert.True(row.Id > 0); Assert.Equal(conversation!.Id, row.Id); Assert.Equal(0, row.Version);
        Assert.Equal(assigned ? ConversationStatus.InProgress : ConversationStatus.Pending, row.Status);
        Assert.Equal(assigned ? 7 : (int?)null, row.AssignedStaffId);
        Assert.Equal(row.Id, Assert.Single(await persisted.Messages.AsNoTracking().ToListAsync()).ConversationId);
        var rows = await persisted.Set<SupportConversationEvent>().AsNoTracking().OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(assigned ? new[] { "CREATED", "ASSIGNED" } : new[] { "CREATED" }, rows.Select(e => e.EventType));
        Assert.All(rows, e => { Assert.True(e.Id > 0); Assert.Equal(row.Id, e.ConversationId); });
        Assert.DoesNotContain(rows, e => e.EventType == "MESSAGE_SENT");
        Assert.Empty(db.ChangeTracker.Entries()); Assert.Empty(connection.Commands);
        // Append-only still protects persisted creation events after navigation fixup.
        var historical = await persisted.Set<SupportConversationEvent>().OrderBy(e => e.Id).FirstAsync();
        historical.Note = "rewrite";
        await Assert.ThrowsAsync<InvalidOperationException>(() => persisted.SaveChangesAsync());
    }

    [Theory]
    [InlineData(0)][InlineData(-1)]
    public async Task HistoricalPathStillRejectsNonPersistedIds(int id)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var writer = new SupportEventWriter(new Actor(), new SupportWorkflowStore(db), new Clock(), db);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => writer.StageAsync(new Conversation { Id = id }, "CREATED", null, null, null));
        Assert.Empty(db.ChangeTracker.Entries()); Assert.Equal(0, db.Saves);
    }

    [Theory]
    [InlineData("DETACHED")][InlineData("PERSISTED")][InlineData("FOREIGN")][InlineData("POSITIVE")][InlineData("NEGATIVE")]
    public async Task CreationPathRejectsDetachedForeignOrFabricatedIdentity(string kind)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        using var otherConnection = new SupportRecordingConnection(); using var other = new SupportRecordingDb(otherConnection);
        using var tx = await db.Database.BeginTransactionAsync();
        var c = new Conversation();
        if (kind == "PERSISTED") { c.Id = 55; db.Attach(c); }
        else if (kind == "FOREIGN") other.Add(c);
        else if (kind is "POSITIVE" or "NEGATIVE") { c.Id = kind == "POSITIVE" ? 123 : -123; db.Add(c); }
        var writer = new SupportEventWriter(new Actor(), new SupportWorkflowStore(db), new Clock(), db);
        await Assert.ThrowsAsync<InvalidOperationException>(() => writer.StageCreationAsync(c, "CREATED", null));
        Assert.Empty(db.ChangeTracker.Entries<SupportConversationEvent>()); Assert.Empty(other.ChangeTracker.Entries<SupportConversationEvent>());
        Assert.Equal(0, db.Saves); Assert.Equal(0, other.Saves);
    }

    [Fact]
    public async Task StoreBoundToDifferentContextIsRejectedBeforeStaging()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        using var otherConnection = new SupportRecordingConnection(); using var other = new SupportRecordingDb(otherConnection);
        using var tx = await db.Database.BeginTransactionAsync(); using var otherTx = await other.Database.BeginTransactionAsync();
        var c = new Conversation(); new SupportWorkflowStore(db).StageConversation(c);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SupportEventWriter(new Actor(), new SupportWorkflowStore(other), new Clock(), db)
            .StageCreationAsync(c, "CREATED", null));
        Assert.Empty(db.ChangeTracker.Entries<SupportConversationEvent>()); Assert.Empty(other.ChangeTracker.Entries());
    }

    [Theory]
    [InlineData("MESSAGE_SENT")][InlineData("REOPENED")][InlineData("REASSIGNED")][InlineData("RESOLVED")][InlineData("CLOSED")]
    public async Task NewAggregatePathAcceptsOnlyCreationLifecycle(string type)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        using var tx = await db.Database.BeginTransactionAsync(); var store = new SupportWorkflowStore(db); var c = new Conversation(); store.StageConversation(c);
        await Assert.ThrowsAsync<ArgumentException>(() => new SupportEventWriter(new Actor(), store, new Clock(), db).StageCreationAsync(c, type, null));
        Assert.Empty(db.ChangeTracker.Entries<SupportConversationEvent>()); Assert.Equal(0, db.Saves);
    }

    [Theory]
    [InlineData("ASSIGNED_FIRST")][InlineData("DOUBLE_CREATED")][InlineData("DOUBLE_ASSIGNED")][InlineData("OTHER_ASSIGNEE")]
    public async Task CreationOrderDuplicatesAndSelfAssignmentAreChecked(string kind)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        using var tx = await db.Database.BeginTransactionAsync(); var store = new SupportWorkflowStore(db);
        var c = new Conversation { AssignedStaffId = kind == "OTHER_ASSIGNEE" ? 8 : 7 }; store.StageConversation(c);
        var writer = new SupportEventWriter(new Actor(), store, new Clock(), db);
        if (kind != "ASSIGNED_FIRST") await writer.StageCreationAsync(c, "CREATED", null);
        if (kind == "DOUBLE_ASSIGNED") await writer.StageCreationAsync(c, "ASSIGNED", null);
        var before = db.ChangeTracker.Entries<SupportConversationEvent>().Count();
        await Assert.ThrowsAsync<InvalidOperationException>(() => writer.StageCreationAsync(c, kind == "DOUBLE_CREATED" ? "CREATED" : "ASSIGNED", null));
        Assert.Equal(before, db.ChangeTracker.Entries<SupportConversationEvent>().Count()); Assert.Equal(0, db.Saves);
    }

    [Theory]
    [InlineData(false)][InlineData(true)]
    public async Task DeniedOrCancelledActorDoesNotStageCreationEvent(bool cancelled)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        using var tx = await db.Database.BeginTransactionAsync(); var store = new SupportWorkflowStore(db); var c = new Conversation(); store.StageConversation(c);
        var writer = new SupportEventWriter(new Actor { Denied = !cancelled }, store, new Clock(), db);
        if (cancelled) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => writer.StageCreationAsync(c, "CREATED", null, new CancellationToken(true)));
        else await Assert.ThrowsAsync<SupportAccessDeniedException>(() => writer.StageCreationAsync(c, "CREATED", null));
        Assert.Empty(db.ChangeTracker.Entries<SupportConversationEvent>()); Assert.Equal(0, db.Saves);
    }

    [Fact]
    public async Task ActiveTransactionIsRequiredAndAbortedCallbackDoesNotReachSave()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var c = new Conversation(); db.Add(c); var store = new SupportWorkflowStore(db); var writer = new SupportEventWriter(new Actor(), store, new Clock(), db);
        await Assert.ThrowsAsync<InvalidOperationException>(() => writer.StageCreationAsync(c, "CREATED", null));
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => new SupportTransaction(db).RunAsync<int>(async token =>
        {
            c = new Conversation(); store.StageConversation(c);
            await writer.StageCreationAsync(c, "CREATED", null, token);
            throw new SupportAccessDeniedException();
        }));
        Assert.Equal(0, db.Saves); Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "ROLLBACK", "DISPOSE" }, connection.Log);
    }

    [Fact]
    public void MySqlRelationalModelHasOneExistingFkAndNoPhysicalSchemaDelta()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=metadata_only;User ID=unused;Pooling=false").Options;
        using var db = new AppDbContext(options); using var old = new BeforeNavigationContext(options);
        var currentModel = db.GetService<IDesignTimeModel>().Model;
        var oldModel = old.GetService<IDesignTimeModel>().Model;
        var eventType = currentModel.FindEntityType(typeof(SupportConversationEvent))!;
        var fk = Assert.Single(eventType.GetForeignKeys(), k => k.PrincipalEntityType.ClrType == typeof(Conversation));
        Assert.Equal(nameof(SupportConversationEvent.Conversation), fk.DependentToPrincipal!.Name);
        Assert.Equal(nameof(SupportConversationEvent.ConversationId), Assert.Single(fk.Properties).Name);
        Assert.False(fk.Properties[0].IsShadowProperty()); Assert.True(fk.IsRequired); Assert.Equal(DeleteBehavior.Restrict, fk.DeleteBehavior);
        Assert.Equal(2, eventType.GetForeignKeys().Count()); Assert.Null(fk.PrincipalToDependent);
        Assert.Equal("SupportConversationEvents", eventType.GetTableName());
        Assert.Equal("ConversationId", fk.Properties[0].GetColumnName(StoreObjectIdentifier.Table("SupportConversationEvents", null)));
        Assert.DoesNotContain(eventType.GetProperties(), p => p.IsShadowProperty());
        foreach (var type in new[] { typeof(Conversation), typeof(Message), typeof(SupportConversationEvent) })
            Assert.Equal(ValueGenerated.OnAdd, Assert.Single(currentModel.FindEntityType(type)!.FindPrimaryKey()!.Properties).ValueGenerated);
        // Counterfactual model recreates the exact prior navigationless relationship. Diff only
        // in memory: no migration files, SQL generation/execution or connection opening.
        Assert.Empty(db.GetService<IMigrationsModelDiffer>().GetDifferences(oldModel.GetRelationalModel(), currentModel.GetRelationalModel()));
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
        Assert.Equal(System.Data.ConnectionState.Closed, old.Database.GetDbConnection().State);
    }

    private sealed class BeforeNavigationContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder model)
        {
            base.OnModelCreating(model);
            var entity = model.Entity<SupportConversationEvent>();
            var fk = entity.Metadata.GetForeignKeys().Single(k => k.PrincipalEntityType.ClrType == typeof(Conversation));
            entity.Metadata.RemoveForeignKey(fk); entity.Ignore(e => e.Conversation);
            entity.HasOne<Conversation>().WithMany().HasForeignKey(e => e.ConversationId).OnDelete(DeleteBehavior.Restrict);
        }
    }
    private sealed class PersistenceContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        public int Saves;
        public override Task<int> SaveChangesAsync(CancellationToken token = default)
        { Saves++; return base.SaveChangesAsync(token); }
    }
    private sealed class Clock : TimeProvider
    { public override DateTimeOffset GetUtcNow() => new(new DateTime(2026, 11, 24, 0, 0, 0, DateTimeKind.Utc).AddTicks(123)); }
    private sealed class Actor : ISupportActorContext
    {
        public bool Denied;
        public int RequireActorId() => 7;
        public Task<int> RequireActiveActorIdAsync(CancellationToken token = default)
        { token.ThrowIfCancellationRequested(); if (Denied) throw new SupportAccessDeniedException(); return Task.FromResult(7); }
    }
}
