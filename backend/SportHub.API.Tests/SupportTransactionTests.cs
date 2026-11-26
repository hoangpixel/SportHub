using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Xunit;
using Xunit.Abstractions;

namespace SportHub.API.Tests;

public sealed class SupportTransactionTests(ITestOutputHelper output)
{
    [Fact]
    public async Task SuccessSavesThenCommitsReadCommittedAndClearsTracking()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var result = await new SupportTransaction(db).RunAsync(_ =>
        { db.Conversations.Add(new Conversation()); connection.Log.Add("WORK"); return Task.FromResult(42); });
        Assert.Equal(42, result); Assert.Equal(new[] { "BEGIN:ReadCommitted", "WORK", "SAVE", "COMMIT", "DISPOSE" }, connection.Log);
        Assert.Empty(db.ChangeTracker.Entries()); Assert.Empty(connection.Commands);
    }
    [Theory]
    [InlineData(1213, false)][InlineData(1205, false)][InlineData(1213, true)][InlineData(1205, true)]
    public async Task RetriesOnlyAfterFullRollbackAndDisposalWithFreshTracking(int number, bool wrapped)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var calls = 0;
        await new SupportTransaction(db).RunAsync(_ =>
        {
            Assert.Empty(db.ChangeTracker.Entries()); calls++;
            db.Conversations.Add(new Conversation());
            if (calls < 3) throw wrapped ? new DbUpdateException("fixture", SupportRecordingDb.Mysql(number)) : SupportRecordingDb.Mysql(number);
            return Task.FromResult(1);
        });
        Assert.Equal(3, calls); Assert.Equal(3, connection.Transactions.Count);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "ROLLBACK", "DISPOSE", "BEGIN:ReadCommitted", "ROLLBACK", "DISPOSE", "BEGIN:ReadCommitted", "SAVE", "COMMIT", "DISPOSE" }, connection.Log);
    }
    [Fact]
    public async Task ThirdRetryableFailureStopsAtThreeAttempts()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => new SupportTransaction(db)
            .RunAsync<int>(_ => throw SupportRecordingDb.Mysql(1213)));
        Assert.Equal(3, connection.Transactions.Count); Assert.Equal(3, connection.Log.Count(x => x == "ROLLBACK"));
        Assert.Empty(db.ChangeTracker.Entries()); Assert.DoesNotContain("COMMIT", connection.Log);
    }
    [Theory]
    [InlineData(1062)][InlineData(1045)]
    public async Task OtherMySqlErrorsNeverRetry(int code)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var failure = SupportRecordingDb.Mysql(code);
        var actual = await Assert.ThrowsAsync<MySql.Data.MySqlClient.MySqlException>(() => new SupportTransaction(db).RunAsync<int>(_ => throw failure));
        Assert.Same(failure, actual); Assert.Single(connection.Transactions);
    }
    [Fact]
    public async Task SaveFailureRollsBackAndDoesNotCommit()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        db.SaveFailure = () => new DbUpdateConcurrencyException("fixture");
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => new SupportTransaction(db).RunAsync(_ => Task.FromResult(1)));
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "SAVE", "ROLLBACK", "DISPOSE" }, connection.Log);
    }
    [Fact]
    public async Task RetryableSaveFailureRepeatsWholeWork()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        db.SaveFailure = () => db.Saves < 2 ? SupportRecordingDb.Mysql(1205) : null;
        var work = 0; await new SupportTransaction(db).RunAsync(_ => Task.FromResult(++work));
        Assert.Equal(2, work); Assert.Equal(2, db.Saves); Assert.Equal(2, connection.Transactions.Count);
    }
    [Theory]
    [InlineData(1213)][InlineData(1205)]
    public async Task CommitFailureIsUncertainAndNeverReplayed(int code)
    {
        using var connection = new SupportRecordingConnection { CommitFailure = SupportRecordingDb.Mysql(code) };
        using var db = new SupportRecordingDb(connection); var work = 0; var runner = new SupportTransaction(db);
        await Assert.ThrowsAsync<SupportCommitOutcomeUnknownException>(() => runner.RunAsync(_ => Task.FromResult(++work)));
        Assert.Equal(1, work); Assert.Single(connection.Transactions); Assert.Equal(1, db.Saves);
        connection.CommitFailure = null;
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => runner.RunAsync(_ => Task.FromResult(++work)));
        Assert.Equal(1, work); Assert.Single(connection.Transactions);
    }
    [Theory]
    [InlineData(true)][InlineData(false)]
    public async Task RollbackOrDisposalFailurePreventsRetry(bool rollback)
    {
        using var connection = new SupportRecordingConnection();
        if (rollback) connection.RollbackFailure = new InvalidOperationException("fixture");
        else connection.DisposeFailure = new InvalidOperationException("fixture");
        using var db = new SupportRecordingDb(connection); var runner = new SupportTransaction(db);
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => runner.RunAsync<int>(_ => throw SupportRecordingDb.Mysql(1213)));
        Assert.Single(connection.Transactions);
        connection.DisposeFailure = null; connection.RollbackFailure = null;
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => runner.RunAsync(_ => Task.FromResult(1)));
        Assert.Single(connection.Transactions);
    }
    [Fact]
    public async Task CancellationStillRollsBackWithUncancelledToken()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection); using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SupportTransaction(db).RunAsync<int>(_ =>
        { cts.Cancel(); throw new OperationCanceledException(cts.Token); }, cts.Token));
        Assert.Contains("ROLLBACK", connection.Log); Assert.False(connection.Transactions[0].RollbackTokenCancelled);
    }
    [Fact]
    public async Task DirtyOrNestedUnitOfWorkIsRejectedWithoutDiscardingCallerChanges()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var pending = new Conversation(); db.Add(pending);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SupportTransaction(db).RunAsync(_ => Task.FromResult(1)));
        Assert.Equal(EntityState.Added, db.Entry(pending).State); Assert.Empty(connection.Transactions);
        db.ChangeTracker.Clear();
        using var outer = await db.Database.BeginTransactionAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SupportTransaction(db).RunAsync(_ => Task.FromResult(1)));
        Assert.Same(outer, db.Database.CurrentTransaction); Assert.Single(connection.Transactions);
    }
    [Fact]
    public async Task NonRelationalProviderIsNotPretendedToBeAtomic()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await Assert.ThrowsAsync<NotSupportedException>(() => new SupportTransaction(db).RunAsync(_ => Task.FromResult(1)));
    }
    [Theory]
    [InlineData("generic")][InlineData("concurrency")][InlineData("denied")]
    public async Task NonRetryableWorkFailuresKeepOriginalTypeAndNeverReplay(string kind)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        Exception failure = kind switch
        {
            "generic" => new DbUpdateException("fixture"),
            "concurrency" => new DbUpdateConcurrencyException("fixture", SupportRecordingDb.Mysql(1213)),
            _ => new SupportAccessDeniedException()
        };
        var actual = await Assert.ThrowsAnyAsync<Exception>(() => new SupportTransaction(db).RunAsync<int>(_ => throw failure));
        Assert.Same(failure, actual); Assert.Single(connection.Transactions);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "ROLLBACK", "DISPOSE" }, connection.Log);
    }
    [Fact]
    public async Task CleanupFailureAfterCommitNeverReplaysWork()
    {
        using var connection = new SupportRecordingConnection { DisposeFailure = new InvalidOperationException("fixture") };
        using var db = new SupportRecordingDb(connection); var calls = 0;
        await Assert.ThrowsAsync<SupportCommitOutcomeUnknownException>(() => new SupportTransaction(db).RunAsync(_ => Task.FromResult(++calls)));
        Assert.Equal(1, calls); Assert.Single(connection.Transactions); Assert.Equal(1, db.Saves);
        connection.DisposeFailure = null;
    }
    [Fact]
    public async Task PreCancellationAndReentrantUseDoNotStartExtraTransactions()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var runner = new SupportTransaction(db);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => runner.RunAsync(_ => Task.FromResult(1), new CancellationToken(true)));
        Assert.Empty(connection.Transactions);
        await runner.RunAsync(async _ =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunAsync(__ => Task.FromResult(2)));
            return 1;
        });
        Assert.Single(connection.Transactions);
    }
    [Fact]
    public async Task CallbackCannotCauseSaveOutsideTheOwnedTransaction()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        await Assert.ThrowsAnyAsync<Exception>(() => new SupportTransaction(db).RunAsync(async token =>
        {
            await db.Database.CurrentTransaction!.RollbackAsync(token);
            return 1;
        }));
        Assert.Equal(0, db.Saves); Assert.Single(connection.Transactions); Assert.DoesNotContain("COMMIT", connection.Log);
    }
    [Fact]
    public async Task CleanContextRejectsUndetectedDirtyScalarsWithoutDiscardingCallerState()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var c = new Conversation { Id = 7, Version = 4 }; db.Attach(c);
        db.ChangeTracker.AutoDetectChangesEnabled = false;
        c.Version = 5; c.Status = ConversationStatus.InProgress; c.AssignedStaffId = 9;
        Assert.False(db.ChangeTracker.HasChanges()); // Reproduces why the original entry guard misses edits.
        var failure = await Record.ExceptionAsync(() => new SupportTransaction(db).RunAsync(_ => Task.FromResult(1)));
        Assert.IsAssignableFrom<InvalidOperationException>(failure);
        Assert.Single(db.ChangeTracker.Entries()); Assert.Equal(EntityState.Modified, db.Entry(c).State);
        Assert.Equal(5, c.Version); Assert.Equal(4L, db.Entry(c).Property(x => x.Version).OriginalValue);
        Assert.False(db.ChangeTracker.AutoDetectChangesEnabled); // No silent repair.
        Assert.Empty(connection.Transactions); Assert.Equal(0, db.Saves);
    }
    [Theory]
    [InlineData("auto")][InlineData("tracking")]
    public async Task CleanContextUnsafeRetryableFailureRollsBackButNeverRetries(string setting)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var runner = new SupportTransaction(db); var calls = 0;
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => runner.RunAsync<int>(_ =>
        {
            calls++; ChangeSetting(db, setting); throw SupportRecordingDb.Mysql(1213);
        }));
        Assert.Equal(1, calls); Assert.Single(connection.Transactions);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "ROLLBACK", "DISPOSE" }, connection.Log);
        Assert.Null(db.Database.CurrentTransaction); Assert.Equal(0, db.Saves);
        // Explicitly restoring the setting must not silently rehabilitate this runner's failed scope.
        db.ChangeTracker.AutoDetectChangesEnabled = true; db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.TrackAll;
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => runner.RunAsync(_ => Task.FromResult(1)));
        Assert.Single(connection.Transactions);
    }
    [Theory]
    [InlineData("auto")][InlineData("tracking")][InlineData("cascade")][InlineData("orphans")]
    [InlineData("lazy")][InlineData("transactions")][InlineData("savepoints")][InlineData("timeout")]
    public async Task CleanContextUnexpectedEntryConfigurationIsRejectedWithoutClearing(string setting)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var c = new Conversation { Id = 7 }; db.Attach(c); ChangeSetting(db, setting);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SupportTransaction(db).RunAsync(_ => Task.FromResult(1)));
        Assert.Single(db.ChangeTracker.Entries()); Assert.Same(c, db.ChangeTracker.Entries<Conversation>().Single().Entity);
        Assert.Empty(connection.Transactions); Assert.Equal(0, db.Saves);
    }
    [Theory]
    [InlineData("auto")][InlineData("tracking")][InlineData("cascade")][InlineData("orphans")]
    [InlineData("lazy")][InlineData("transactions")][InlineData("savepoints")][InlineData("timeout")]
    public async Task CleanContextUnsafeConfigurationBeforeSaveFailsClosed(string setting)
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => new SupportTransaction(db).RunAsync(_ =>
        { ChangeSetting(db, setting); return Task.FromResult(1); }));
        Assert.Equal(0, db.Saves); Assert.Null(db.Database.CurrentTransaction);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "ROLLBACK", "DISPOSE" }, connection.Log);
    }
    [Fact]
    public async Task CleanContextSafeRetryRetainsTrackingConfiguration()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection); var calls = 0;
        await new SupportTransaction(db).RunAsync(_ =>
        {
            Assert.True(db.ChangeTracker.AutoDetectChangesEnabled); Assert.Equal(QueryTrackingBehavior.TrackAll, db.ChangeTracker.QueryTrackingBehavior);
            Assert.Empty(db.ChangeTracker.Entries());
            if (++calls == 1) throw SupportRecordingDb.Mysql(1205);
            return Task.FromResult(1);
        });
        Assert.Equal(2, calls); Assert.Null(db.Database.CurrentTransaction); Assert.Equal(1, db.Saves);
    }
    [Fact]
    public async Task CleanContextSettingsChangedBySaveAreRolledBackBeforeCommit()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        db.SaveImplementation = _ => { db.ChangeTracker.AutoDetectChangesEnabled = false; return Task.FromResult(0); };
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => new SupportTransaction(db).RunAsync(_ => Task.FromResult(1)));
        Assert.Equal(1, db.Saves); Assert.Single(connection.Transactions); Assert.Null(db.Database.CurrentTransaction);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "SAVE", "ROLLBACK", "DISPOSE" }, connection.Log);
    }
    [Fact]
    public async Task CleanContextSettingsChangedDuringDisposalCannotAuthorizeRetry()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        connection.Disposing = () => db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking;
        var calls = 0;
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => new SupportTransaction(db).RunAsync<int>(_ =>
        { calls++; throw SupportRecordingDb.Mysql(1205); }));
        Assert.Equal(1, calls); Assert.Single(connection.Transactions); Assert.Null(db.Database.CurrentTransaction);
    }
    [Fact]
    public async Task CleanContextRejectsAmbientTransactionBeforeBeginningLocalWork()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        using var ambient = new System.Transactions.TransactionScope(System.Transactions.TransactionScopeAsyncFlowOption.Enabled);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SupportTransaction(db).RunAsync(_ => Task.FromResult(1)));
        Assert.Empty(connection.Transactions); Assert.Equal(0, db.Saves);
    }
    [Theory]
    [InlineData(false)][InlineData(true)]
    public async Task CleanContextTrackingAndPersistenceKeepAggregateAndChildrenTogether(bool unsafeSettings)
    {
        // The runner uses a recording relational transaction. Observed EF entity states then
        // drive an actual EF InMemory SaveChanges (automatic detection disabled there), so
        // this is evidence of tracking/persistence, NOT MySQL execution or atomic rollback.
        using var persisted = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        persisted.Conversations.Add(new Conversation { Id = 7, CustomerId = 8, Version = 4 }); await persisted.SaveChangesAsync();
        persisted.ChangeTracker.Clear(); persisted.ChangeTracker.AutoDetectChangesEnabled = false;
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        db.SaveImplementation = token => PersistObservedTracking(db, persisted, token);
        var failure = await Record.ExceptionAsync(() => new SupportTransaction(db).RunAsync(_ =>
        {
            var c = new Conversation { Id = 7, CustomerId = 8, Version = 4 }; db.Attach(c);
            c.Version++; c.Status = ConversationStatus.InProgress; c.AssignedStaffId = 9;
            db.Entry(new Message { Id = 11, ConversationId = 7, SenderId = 9, Content = "offline fixture" }).State = EntityState.Added;
            db.Entry(new SupportConversationEvent { Id = 12, ConversationId = 7, ActorUserId = 9, EventType = "ASSIGNED", NewStatus = "OPEN" }).State = EntityState.Added;
            if (unsafeSettings) db.ChangeTracker.AutoDetectChangesEnabled = false;
            return Task.FromResult(1);
        }));
        persisted.ChangeTracker.Clear();
        var row = await persisted.Conversations.AsNoTracking().SingleAsync();
        var messages = await persisted.Messages.CountAsync(); var events = await persisted.Set<SupportConversationEvent>().CountAsync();
        output.WriteLine("unsafe={0}; failure={1}; version={2}; status={3}; assignee={4}; messages={5}; events={6}",
            unsafeSettings, failure?.GetType().Name ?? "none", row.Version, row.Status, row.AssignedStaffId, messages, events);
        if (unsafeSettings)
        {
            Assert.IsType<SupportTransactionUnavailableException>(failure);
            Assert.Equal(0, db.Saves); Assert.Equal(4, row.Version); Assert.Equal(ConversationStatus.Pending, row.Status);
            Assert.Null(row.AssignedStaffId); Assert.Equal(0, messages); Assert.Equal(0, events);
        }
        else
        {
            Assert.Null(failure); Assert.Equal(5, row.Version); Assert.Equal(ConversationStatus.InProgress, row.Status);
            Assert.Equal(9, row.AssignedStaffId); Assert.Equal(1, messages); Assert.Equal(1, events);
        }
        Assert.Null(db.Database.CurrentTransaction);
    }
    private static Task<int> PersistObservedTracking(AppDbContext observed, AppDbContext persisted, CancellationToken token)
    {
        var auto = observed.ChangeTracker.AutoDetectChangesEnabled;
        observed.ChangeTracker.AutoDetectChangesEnabled = false; // Observe; do not repair/detect inside the fixture.
        try
        {
            foreach (var source in observed.ChangeTracker.Entries().ToList())
            {
                var target = persisted.Entry(source.Entity); target.State = source.State;
                // Provider model metadata objects differ; transfer original values by name.
                if (source.State == EntityState.Modified)
                    foreach (var property in source.Properties)
                        target.Property(property.Metadata.Name).OriginalValue = property.OriginalValue;
            }
        }
        finally { observed.ChangeTracker.AutoDetectChangesEnabled = auto; }
        return persisted.SaveChangesAsync(token);
    }
    private static void ChangeSetting(AppDbContext db, string setting)
    {
        switch (setting)
        {
            case "auto": db.ChangeTracker.AutoDetectChangesEnabled = false; break;
            case "tracking": db.ChangeTracker.QueryTrackingBehavior = QueryTrackingBehavior.NoTracking; break;
            case "cascade": db.ChangeTracker.CascadeDeleteTiming = CascadeTiming.Never; break;
            case "orphans": db.ChangeTracker.DeleteOrphansTiming = CascadeTiming.Never; break;
            case "lazy": db.ChangeTracker.LazyLoadingEnabled = false; break;
            case "transactions": db.Database.AutoTransactionBehavior = AutoTransactionBehavior.Never; break;
            case "savepoints": db.Database.AutoSavepointsEnabled = false; break;
            case "timeout": db.Database.SetCommandTimeout(1); break;
            default: throw new ArgumentException("Unknown fixture setting.");
        }
    }
}
