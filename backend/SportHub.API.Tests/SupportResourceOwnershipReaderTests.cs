using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using SportHub.API.Repositories;
using Xunit;

namespace SportHub.API.Tests;

// ADO.NET recording doubles only. No provider connection, socket, SQL execution or configuration.
public sealed class SupportResourceOwnershipReaderTests
{
    [Fact]
    public async Task VenueReadIsParameterizedAndReleasesOnlyItsOwnConnection()
    {
        using var db = new RecordingConnection([2, 9]);
        var result = await new SupportResourceOwnershipReader(db).ReadVenueAsync(2);
        Assert.Equal(2, result!.VenueId); Assert.Equal(9, result.OwnerUserId);
        Assert.Equal(ConnectionState.Closed, db.State); Assert.Equal(1, db.Opens); Assert.Equal(1, db.Closes);
        Assert.StartsWith("SELECT ", db.LastCommand!.CommandText);
        Assert.Contains("FROM `venues` WHERE `id` = @resourceId", db.LastCommand.CommandText);
        var parameter = Assert.Single(db.LastCommand.Parameters.Cast<DbParameter>());
        Assert.Equal("@resourceId", parameter.ParameterName); Assert.Equal(2, parameter.Value); Assert.Equal(DbType.Int32, parameter.DbType);
    }
    [Fact]
    public async Task TournamentReadUsesCreatorAndNullableAssociatedVenueOwnership()
    {
        using var db = new RecordingConnection([5, 10, 7, 11]);
        var result = await new SupportResourceOwnershipReader(db).ReadTournamentAsync(5);
        Assert.Equal(10, result!.CreatedByUserId); Assert.Equal(7, result.VenueId); Assert.Equal(11, result.VenueOwnerUserId);
        Assert.Contains("LEFT JOIN `venues`", db.LastCommand!.CommandText);
        Assert.Contains("t.`created_by`", db.LastCommand.CommandText);
        using var noVenue = new RecordingConnection([6, 10, DBNull.Value, DBNull.Value]);
        result = await new SupportResourceOwnershipReader(noVenue).ReadTournamentAsync(6);
        Assert.Null(result!.VenueId); Assert.Null(result.VenueOwnerUserId); Assert.True(result.IsOwnedBy(10));
    }
    [Fact]
    public async Task MissingResourcesReturnNullAndDoNotInventOwnership()
    {
        using var db = new RecordingConnection(null);
        Assert.Null(await new SupportResourceOwnershipReader(db).ReadVenueAsync(9));
        Assert.Null(await new SupportResourceOwnershipReader(db).ReadTournamentAsync(9));
    }
    [Fact]
    public async Task BorrowedOpenConnectionAndTransactionRemainWithCaller()
    {
        using var db = new RecordingConnection([2, 9]); db.Open();
        using var transaction = db.BeginTransaction();
        await new SupportResourceOwnershipReader(db, transaction).ReadVenueAsync(2);
        Assert.Same(transaction, db.LastCommand!.Transaction);
        Assert.Equal(ConnectionState.Open, db.State); Assert.Equal(0, db.Closes);
        Assert.False(((RecordingTransaction)transaction).Committed);
    }
    [Fact]
    public async Task FailureClosesOwnedConnectionButDoesNotCloseBorrowedOne()
    {
        using var db = new RecordingConnection(null) { Fail = true };
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SupportResourceOwnershipReader(db).ReadVenueAsync(1));
        Assert.Equal(ConnectionState.Closed, db.State);
        db.Open();
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SupportResourceOwnershipReader(db).ReadVenueAsync(1));
        Assert.Equal(ConnectionState.Open, db.State);
    }
    [Fact]
    public async Task FailedOpenReleasesConnectionIfProviderAlreadyChangedItsState()
    {
        using var db = new RecordingConnection(null) { FailAfterOpen = true };
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SupportResourceOwnershipReader(db).ReadVenueAsync(1));
        Assert.Equal(ConnectionState.Closed, db.State);
        Assert.Equal(1, db.Closes);
        Assert.Null(db.LastCommand);
    }
    [Fact]
    public async Task InvalidIdAndCancellationFailBeforeOpeningOrCreatingCommand()
    {
        using var db = new RecordingConnection(null);
        var reader = new SupportResourceOwnershipReader(db);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reader.ReadVenueAsync(0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => reader.ReadTournamentAsync(-1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reader.ReadVenueAsync(1, new CancellationToken(true)));
        Assert.Equal(0, db.Opens); Assert.Null(db.LastCommand);
    }
    [Fact]
    public void TransactionFromDifferentConnectionIsRejected()
    {
        using var a = new RecordingConnection(null); using var b = new RecordingConnection(null);
        b.Open(); using var tx = b.BeginTransaction();
        Assert.Throws<ArgumentException>(() => new SupportResourceOwnershipReader(a, tx));
    }

    private sealed class RecordingConnection(object[]? row) : DbConnection
    {
        private ConnectionState state;
        public int Opens, Closes; public bool Fail, FailAfterOpen; public RecordingCommand? LastCommand;
        [AllowNull] public override string ConnectionString { get; set; } = "";
        public override string Database => "offline-recording";
        public override string DataSource => "no-network";
        public override string ServerVersion => "recording-only";
        public override ConnectionState State => state;
        public override void ChangeDatabase(string databaseName) => throw new NotSupportedException();
        public override void Open()
        {
            Opens++; state = ConnectionState.Open;
            if (FailAfterOpen) throw new InvalidOperationException("offline partial-open failure");
        }
        public override void Close() { Closes++; state = ConnectionState.Closed; }
        protected override DbTransaction BeginDbTransaction(IsolationLevel level) => new RecordingTransaction(this, level);
        protected override DbCommand CreateDbCommand() => LastCommand = new RecordingCommand(this, row);
    }
    private sealed class RecordingTransaction(DbConnection connection, IsolationLevel level) : DbTransaction
    {
        public bool Committed;
        public override IsolationLevel IsolationLevel => level;
        protected override DbConnection DbConnection => connection;
        public override void Commit() => Committed = true;
        public override void Rollback() => throw new NotSupportedException();
    }
    private sealed class RecordingCommand(RecordingConnection connection, object[]? row) : DbCommand
    {
        private readonly Parameters parameters = new();
        [AllowNull] public override string CommandText { get; set; } = "";
        public override int CommandTimeout { get; set; }
        public override CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override UpdateRowSource UpdatedRowSource { get; set; }
        protected override DbConnection? DbConnection { get; set; } = connection;
        protected override DbTransaction? DbTransaction { get; set; }
        protected override DbParameterCollection DbParameterCollection => parameters;
        public override void Cancel() { }
        public override int ExecuteNonQuery() => throw new NotSupportedException("No writes supported");
        public override object ExecuteScalar() => throw new NotSupportedException();
        public override void Prepare() => throw new NotSupportedException();
        protected override DbParameter CreateDbParameter() => new Parameter();
        protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
        {
            if (connection.Fail) throw new InvalidOperationException("offline failure");
            var table = new DataTable();
            for (var i = 0; i < (row?.Length ?? 4); i++) table.Columns.Add("c" + i, typeof(int));
            if (row is not null) table.Rows.Add(row);
            return table.CreateDataReader();
        }
    }
    private sealed class Parameter : DbParameter
    {
        public override DbType DbType { get; set; }
        public override ParameterDirection Direction { get; set; } = ParameterDirection.Input;
        public override bool IsNullable { get; set; }
        [AllowNull] public override string ParameterName { get; set; } = "";
        [AllowNull] public override string SourceColumn { get; set; } = "";
        public override object? Value { get; set; }
        public override bool SourceColumnNullMapping { get; set; }
        public override int Size { get; set; }
        public override void ResetDbType() { }
    }
    private sealed class Parameters : DbParameterCollection
    {
        private readonly List<DbParameter> values = [];
        public override int Count => values.Count;
        public override object SyncRoot => this;
        public override int Add(object value) { values.Add((DbParameter)value); return values.Count - 1; }
        public override void AddRange(Array items) { foreach (var item in items) Add(item); }
        public override void Clear() => values.Clear();
        public override bool Contains(object value) => values.Contains((DbParameter)value);
        public override bool Contains(string value) => IndexOf(value) >= 0;
        public override void CopyTo(Array array, int index) => ((ICollection)values).CopyTo(array, index);
        public override IEnumerator GetEnumerator() => values.GetEnumerator();
        public override int IndexOf(object value) => values.IndexOf((DbParameter)value);
        public override int IndexOf(string name) => values.FindIndex(p => p.ParameterName == name);
        public override void Insert(int index, object value) => values.Insert(index, (DbParameter)value);
        public override void Remove(object value) => values.Remove((DbParameter)value);
        public override void RemoveAt(int index) => values.RemoveAt(index);
        public override void RemoveAt(string name) => RemoveAt(IndexOf(name));
        protected override DbParameter GetParameter(int index) => values[index];
        protected override DbParameter GetParameter(string name) => values[IndexOf(name)];
        protected override void SetParameter(int index, DbParameter value) => values[index] = value;
        protected override void SetParameter(string name, DbParameter value) => values[IndexOf(name)] = value;
    }
}
