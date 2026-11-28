using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

// Real provider SQL translation, suppressed ADO execution. This is not a MySQL locking test.
public sealed class SupportNotificationLeaseTests
{
    private static AppDbContext Context(Capture capture, SupportRecordingConnection connection)
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=recording_only;User ID=unused;Pooling=false")
            .ReplaceService<IRelationalConnection, SupportOfflineConnection>()
            .ReplaceService<IRelationalDatabaseCreator, SupportOfflineCreator>()
            .AddInterceptors(capture).Options);
        db.Database.SetDbConnection(connection); return db;
    }
    [Theory]
    [InlineData(0)] [InlineData(1)]
    public async Task LeaseAcquisitionIsConditionalAndPropagatesAtomicAffectedRowCount(int affected)
    {
        var capture = new Capture(affected); using var connection = new SupportRecordingConnection(); using var db = Context(capture, connection);
        Assert.Equal(affected, await SupportNotificationDispatcher.AcquireLeaseAsync(db, 42, "fixture-owner", DateTime.UtcNow, default));
        var sql = Assert.Single(capture.Sql);
        Assert.Contains("'PENDING'", sql); Assert.Contains("LEASED", capture.Values[0]); Assert.Contains("`NextAttemptAt`", sql);
        Assert.Contains("`LeaseOwner`", sql); Assert.Contains("`LeaseExpiresAt`", sql); Assert.Contains("`Attempts`", sql);
        Assert.Contains("WHERE", sql); Assert.DoesNotContain("'AMBIGUOUS'", sql); Assert.Empty(connection.Log);
    }
    [Theory]
    [InlineData(0, false)] [InlineData(1, true)]
    public async Task ExternalInvocationGateRequiresOwnedUnexpiredLeaseAndOneAffectedRow(int affected, bool permitted)
    {
        var capture = new Capture(affected); using var connection = new SupportRecordingConnection(); using var db = Context(capture, connection);
        Assert.Equal(permitted, await SupportNotificationDispatcher.MarkSendingAsync(db, 42, "fixture-owner", default));
        var sql = Assert.Single(capture.Sql); Assert.Contains("'LEASED'", sql); Assert.Contains("SENDING", capture.Values[0]);
        Assert.Contains("`LeaseOwner`", sql); Assert.Contains("`LeaseExpiresAt`", sql); Assert.Contains(">", sql); Assert.Empty(connection.Log);
    }
    [Fact]
    public async Task CrashRecoverySeparatesKnownUnsentLeaseFromUncertainSmtpAndRetryableRealtime()
    {
        var capture = new Capture(1); using var connection = new SupportRecordingConnection(); using var db = Context(capture, connection);
        await SupportNotificationDispatcher.RecoverExpiredAsync(db, DateTime.UtcNow, default);
        Assert.Equal(3, capture.Sql.Count);
        Assert.Contains("'LEASED'", capture.Sql[0]); Assert.Contains("PENDING", capture.Values[0]);
        Assert.Contains("'EMAIL'", capture.Sql[1]); Assert.Contains("'SENDING'", capture.Sql[1]); Assert.Contains("AMBIGUOUS", capture.Values[1]);
        Assert.DoesNotContain("PENDING", capture.Values[1]);
        Assert.Contains("'REALTIME'", capture.Sql[2]); Assert.Contains("'AWAITING_ACK'", capture.Sql[2]);
        Assert.Contains("PENDING", capture.Values[2]); Assert.DoesNotContain("AMBIGUOUS", capture.Values[2]);
        Assert.All(capture.Sql, sql => Assert.Contains("`LeaseExpiresAt`", sql)); Assert.Empty(connection.Log);
    }
    private sealed class Capture(int affected) : DbCommandInterceptor
    {
        public readonly List<string> Sql = [];
        public readonly List<object?[]> Values = [];
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Sql.Add(command.CommandText); Values.Add(command.Parameters.Cast<DbParameter>().Select(p => p.Value).ToArray());
            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(affected));
        }
    }
}
