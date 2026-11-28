using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Repositories;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportWorkflowStoreTests
{
    [Fact]
    public async Task StagingRequiresTransactionAndNeverFlushesOrAttachesAccountGraph()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var store = new SupportWorkflowStore(db);
        Assert.Throws<InvalidOperationException>(() => store.StageConversation(new()));
        using var tx = await db.Database.BeginTransactionAsync();
        var c = new Conversation { CustomerId = 7, Customer = new User { Id = 7 } };
        store.StageConversation(c); store.StageMessage(new Message { Conversation = c }); store.StageGrant(new()); store.StageEvent(new());
        store.StageGrantRemoval(new SupportContactGrant { Id = 55 });
        Assert.Equal(5, db.ChangeTracker.Entries().Count(e => e.State == EntityState.Added));
        Assert.Single(db.ChangeTracker.Entries<SupportNotificationOutbox>());
        Assert.Single(db.ChangeTracker.Entries(), e => e.State == EntityState.Deleted);
        Assert.DoesNotContain(db.ChangeTracker.Entries(), e => e.Entity is User);
        Assert.Throws<InvalidOperationException>(() => store.StageConversation(c));
        Assert.Equal(0, db.Saves); Assert.Empty(connection.Commands);
        await tx.RollbackAsync();
    }
    [Fact]
    public async Task LockIsParameterizedUsesCurrentTransactionAndDoesNotSave()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var store = new SupportWorkflowStore(db);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.LockConversationAsync(7));
        using var tx = await db.Database.BeginTransactionAsync();
        Assert.Null(await store.LockConversationAsync(7));
        var command = Assert.Single(connection.Commands);
        Assert.Contains("FOR UPDATE", command.CommandText); Assert.Contains("WHERE `Id`=@", command.CommandText);
        Assert.Equal(7, Assert.Single(command.ExecutedParameters).Value);
        Assert.Same(connection.Transactions[0], command.ExecutedTransaction); Assert.Equal(0, db.Saves);
        db.Attach(new Conversation { Id = 7 });
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.LockConversationAsync(7));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.LockConversationAsync(0));
    }
    [Fact]
    public async Task ReadSourcesAreDeferredUntrackedAndExcludeDeletedMessages()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Messages.AddRange(new Message { Id = 1 }, new Message { Id = 2, IsDeleted = true }); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var store = new SupportWorkflowStore(db); var query = store.PublicMessages;
        Assert.Equal(new[] { 1 }, await query.Select(m => m.Id).ToArrayAsync());
        Assert.Empty(db.ChangeTracker.Entries());
        Assert.NotNull(store.Conversations); Assert.NotNull(store.Events); Assert.NotNull(store.Grants);
    }
}
