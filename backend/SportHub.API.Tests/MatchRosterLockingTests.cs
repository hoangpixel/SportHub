using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Repositories;
using Xunit;

namespace SportHub.API.Tests;

public sealed class MatchRosterLockingTests
{
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 3)]
    public async Task UnstartedRosterReadOmitsLocksWhileStartRetainsBothEligibilityLocks(bool locking, int queries)
    {
        await using var connection = new CaptureConnection(readOnly: !locking);
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=offline;User=unused")
            .ReplaceService<IRelationalConnection, OfflineRelationalConnection>()
            .ReplaceService<IRelationalDatabaseCreator, OfflineDatabaseCreator>().Options);
        context.Database.SetDbConnection(connection);
        using var transaction = connection.BeginTransaction();
        await using var enlisted = await context.Database.UseTransactionAsync(transaction);
        var match = new MatchRecord(4, 3, 1, true, "ONGOING", 11, 12, "SCHEDULED", null, null, null,
            null, null, null, null, null, null, null, null, null, null, null, null);
        var roster = await new MatchIntegrationRepository(context).RosterAsync(match, CancellationToken.None, locking);
        Assert.Empty(roster); // Empty fake result does not bypass eligibility SQL.
        Assert.Equal(queries, connection.Commands.Count);
        if (locking)
        {
            Assert.Contains("ORDER BY team.Id FOR UPDATE", connection.Commands[0]);
            Assert.Contains("ORDER BY u.Id FOR SHARE", connection.Commands[1]);
        }
        Assert.Contains("tt.registration_status='APPROVED'", connection.Commands[^1]);
        Assert.Contains("tt.roster_hash", connection.Commands[^1]);
        Assert.DoesNotContain("FOR UPDATE", connection.Commands[^1]);
        Assert.DoesNotContain("FOR SHARE", connection.Commands[^1]);
        Assert.All(connection.Transactions, tx => Assert.Same(transaction, tx));
    }

    [Fact]
    public void ServiceExplicitlySelectsReadOnlyModeForGetAndLockingModeForStart()
    {
        // The MySQL-specific read-only transaction cannot be emulated by InMemory.
        // Guard wiring as well as executing both repository SQL branches above.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SportHub.sln"))) directory = directory.Parent;
        Assert.NotNull(directory);
        var source = File.ReadAllText(Path.Combine(directory!.FullName,
            "backend/SportHub.API/SportHub.API/Services/RankedMatchService.cs"));
        var get = source[source.IndexOf("ReadStartRosterAsync", StringComparison.Ordinal)..source.IndexOf("public Task<MatchIntegrationResult> StartAsync", StringComparison.Ordinal)];
        var start = source[source.IndexOf("public Task<MatchIntegrationResult> StartAsync", StringComparison.Ordinal)..source.IndexOf("public Task<MatchIntegrationResult> RecordResultAsync", StringComparison.Ordinal)];
        Assert.Contains("ReadOnlyInspectionTransaction.BeginAsync", get);
        Assert.Matches(@"RosterAsync\(match,\s*token,\s*lockEligibility:\s*false\)", get);
        Assert.Matches(@"RosterAsync\(m,\s*token,\s*lockEligibility:\s*true\)", start);
    }

    private sealed class CaptureConnection(bool readOnly) : DbConnection
    {
        public List<string> Commands { get; } = [];
        public List<DbTransaction?> Transactions { get; } = [];
        [AllowNull] public override string ConnectionString { get; set; } = "Server=offline.invalid;Database=offline";
        public override string Database => "offline";
        public override string DataSource => "offline.invalid";
        public override string ServerVersion => "8.0.46";
        public override ConnectionState State => ConnectionState.Open;
        public override void Open() => throw new InvalidOperationException("Network access forbidden in test.");
        public override void Close() { }
        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
        protected override DbTransaction BeginDbTransaction(IsolationLevel isolationLevel) => new CaptureTransaction(this, isolationLevel);
        protected override DbCommand CreateDbCommand() => new CaptureCommand(this, readOnly);
    }

    private sealed class OfflineRelationalConnection : RelationalConnection
    {
        public OfflineRelationalConnection(RelationalConnectionDependencies dependencies) : base(dependencies) { }
        protected override DbConnection CreateDbConnection() => throw new InvalidOperationException("Explicit fake connection required.");
    }

    private sealed class OfflineDatabaseCreator(RelationalDatabaseCreatorDependencies dependencies) : RelationalDatabaseCreator(dependencies)
    {
        public override bool Exists() => throw new InvalidOperationException("Database access forbidden.");
        public override bool HasTables() => throw new InvalidOperationException("Database access forbidden.");
        public override void Create() => throw new InvalidOperationException("DDL forbidden.");
        public override void Delete() => throw new InvalidOperationException("DDL forbidden.");
    }

    private sealed class CaptureTransaction(DbConnection connection, IsolationLevel isolation) : DbTransaction
    {
        public override IsolationLevel IsolationLevel => isolation;
        protected override DbConnection DbConnection => connection;
        public override void Commit() { }
        public override void Rollback() { }
    }

    private sealed class CaptureCommand(CaptureConnection connection, bool readOnly) : DbCommand
    {
        private readonly MySqlCommand parameters = new(); // Parameter objects only; never executed.
        [AllowNull] public override string CommandText { get; set; } = "";
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; } = connection;
        protected override DbTransaction? DbTransaction { get; set; }
        protected override DbParameterCollection DbParameterCollection => parameters.Parameters;
        protected override DbParameter CreateDbParameter() => new MySqlParameter();
        public override void Cancel() { }
        public override void Prepare() { }
        public override int ExecuteNonQuery() => throw new InvalidOperationException("Writes forbidden in test.");
        public override object ExecuteScalar() => throw new NotSupportedException();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
        {
            if (readOnly && (CommandText.Contains("FOR UPDATE") || CommandText.Contains("FOR SHARE")))
                throw new InvalidOperationException("Locking read attempted in read-only roster.");
            connection.Commands.Add(CommandText); connection.Transactions.Add(DbTransaction);
            return new DataTable().CreateDataReader();
        }
    }
}
