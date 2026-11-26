using Microsoft.EntityFrameworkCore;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportOwnershipReaderAdapterTests
{
    [Fact]
    public async Task AdapterResolvedBeforeTransactionUsesCurrentTransactionAtEveryInvocation()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var adapter = new SupportOwnershipReaderAdapter(db);
        Assert.Equal(9, (await adapter.ReadVenueAsync(7))!.OwnerUserId);
        Assert.Null(connection.Commands[^1].Transaction);
        using (var first = await db.Database.BeginTransactionAsync())
        {
            Assert.Equal(9, (await adapter.ReadTournamentAsync(11))!.CreatedByUserId);
            Assert.Same(connection.Transactions[0], connection.Commands[^1].Transaction);
            await first.RollbackAsync();
        }
        using (var second = await db.Database.BeginTransactionAsync())
        {
            await adapter.ReadVenueAsync(7);
            Assert.Same(connection.Transactions[1], connection.Commands[^1].Transaction);
            await second.RollbackAsync();
        }
        await adapter.ReadVenueAsync(7); Assert.Null(connection.Commands[^1].Transaction);
        Assert.DoesNotContain("CLOSE", connection.Log);
        Assert.Equal(0, db.Saves);
        Assert.All(connection.Commands, c => Assert.Same(connection, c.Connection));
    }
    [Fact]
    public async Task InvalidIdOrCancellationDoesNotCreateCommands()
    {
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var adapter = new SupportOwnershipReaderAdapter(db);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => adapter.ReadVenueAsync(0));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => adapter.ReadTournamentAsync(11, new CancellationToken(true)));
        Assert.Empty(connection.Commands);
    }
}
