using System.Collections;
using System.Data;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;
using SportHub.API.Data;

namespace SportHub.API.Tests;

// ADO.NET recording doubles only: no socket, database, DDL or SQL execution engine.
internal sealed class SupportRecordingDb : AppDbContext
{
    public readonly SupportRecordingConnection Recording;
    public int Saves;
    public Func<Exception?>? SaveFailure;
    // Optional tracking-state bridge to genuine EF InMemory persistence, not a SQL engine.
    // Default tests still record orchestration only; persistence tests install this explicitly.
    public Func<CancellationToken, Task<int>>? SaveImplementation;
    public SupportRecordingDb(SupportRecordingConnection connection) : base(new DbContextOptionsBuilder<AppDbContext>()
        .UseMySQL("Server=offline.invalid;Database=recording_only;User ID=unused;Pooling=false")
        .ReplaceService<IRelationalConnection, SupportOfflineConnection>()
        .ReplaceService<IRelationalDatabaseCreator, SupportOfflineCreator>().Options)
    { Recording = connection; Database.SetDbConnection(connection); }
    public override Task<int> SaveChangesAsync(CancellationToken token = default)
    {
        Saves++; Recording.Log.Add("SAVE"); token.ThrowIfCancellationRequested();
        if (SaveFailure?.Invoke() is Exception ex) throw ex;
        if (SaveImplementation is not null) return SaveImplementation(token);
        return Task.FromResult(0); // Transaction orchestration only, never execute DML.
    }
    public static MySqlException Mysql(int number)
    {
        var ctor = typeof(MySqlException).GetConstructor(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance,
            null, [typeof(string), typeof(int)], null)
            ?? throw new InvalidOperationException(string.Join("; ", typeof(MySqlException)
                .GetConstructors(BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance).Select(c => c.ToString())));
        return (MySqlException)ctor.Invoke(["synthetic provider failure", number]);
    }
}
internal sealed class SupportOfflineConnection(RelationalConnectionDependencies dependencies) : RelationalConnection(dependencies)
{
    protected override DbConnection CreateDbConnection() => throw new InvalidOperationException("Explicit recording connection required.");
}
internal sealed class SupportOfflineCreator(RelationalDatabaseCreatorDependencies dependencies) : RelationalDatabaseCreator(dependencies)
{
    public override bool Exists() => throw new InvalidOperationException("Database access forbidden.");
    public override bool HasTables() => throw new InvalidOperationException("Database access forbidden.");
    public override void Create() => throw new InvalidOperationException("DDL forbidden.");
    public override void Delete() => throw new InvalidOperationException("DDL forbidden.");
}
internal sealed class SupportRecordingConnection : DbConnection
{
    public readonly List<string> Log = [];
    public readonly List<SupportRecordingTransaction> Transactions = [];
    public readonly List<SupportRecordingCommand> Commands = [];
    public Exception? CommitFailure, RollbackFailure, DisposeFailure;
    public Action? Disposing;
    public override ConnectionState State => ConnectionState.Open;
    [AllowNull] public override string ConnectionString { get; set; } = "Server=offline.invalid;Database=recording_only";
    public override string Database => "recording_only";
    public override string DataSource => "offline.invalid";
    public override string ServerVersion => "8.0.46";
    public override void Open() => throw new InvalidOperationException("Network access forbidden.");
    public override void Close() => Log.Add("CLOSE");
    public override void ChangeDatabase(string name) => throw new NotSupportedException();
    protected override DbTransaction BeginDbTransaction(IsolationLevel isolation)
    {
        Log.Add("BEGIN:" + isolation);
        var tx = new SupportRecordingTransaction(this, isolation); Transactions.Add(tx); return tx;
    }
    protected override DbCommand CreateDbCommand()
    { var command = new SupportRecordingCommand(this); Commands.Add(command); return command; }
}
internal sealed class SupportRecordingTransaction(SupportRecordingConnection db, IsolationLevel isolation) : DbTransaction
{
    public bool RollbackTokenCancelled;
    public override IsolationLevel IsolationLevel => isolation;
    protected override DbConnection DbConnection => db;
    public override void Commit() { db.Log.Add("COMMIT"); if (db.CommitFailure is Exception ex) throw ex; }
    public override void Rollback() { db.Log.Add("ROLLBACK"); if (db.RollbackFailure is Exception ex) throw ex; }
    public override Task RollbackAsync(CancellationToken token = default)
    { RollbackTokenCancelled = token.IsCancellationRequested; Rollback(); return Task.CompletedTask; }
    protected override void Dispose(bool disposing)
    { db.Log.Add("DISPOSE"); db.Disposing?.Invoke(); if (db.DisposeFailure is Exception ex) throw ex; base.Dispose(disposing); }
}
internal sealed class SupportRecordingCommand(SupportRecordingConnection db) : DbCommand
{
    public (string Name, object? Value)[] ExecutedParameters = [];
    public DbTransaction? ExecutedTransaction;
    [AllowNull] public override string CommandText { get; set; } = "";
    public override int CommandTimeout { get; set; }
    public override CommandType CommandType { get; set; }
    public override bool DesignTimeVisible { get; set; }
    public override UpdateRowSource UpdatedRowSource { get; set; }
    protected override DbConnection? DbConnection { get; set; } = db;
    protected override DbTransaction? DbTransaction { get; set; }
    protected override DbParameterCollection DbParameterCollection { get; } = new RecordingParameters();
    public override void Cancel() { }
    public override void Prepare() => throw new NotSupportedException();
    public override int ExecuteNonQuery() => throw new InvalidOperationException("DML forbidden.");
    public override object ExecuteScalar() => throw new NotSupportedException();
    protected override DbParameter CreateDbParameter() => new MySqlParameter();
    protected override DbDataReader ExecuteDbDataReader(CommandBehavior behavior)
    {
        // EF clears/reuses command parameters after enumeration; capture at invocation.
        ExecutedParameters = Parameters.Cast<DbParameter>().Select(p => (p.ParameterName, p.Value)).ToArray();
        ExecutedTransaction = Transaction;
        db.Log.Add("READ");
        var table = new DataTable();
        if (CommandText.Contains("FROM `Conversations`", StringComparison.Ordinal))
        {
            foreach (var name in new[] { "Id", "CustomerId", "AssignedStaffId", "VenueId", "TournamentId", "InitiatedByUserId", "Status" }) table.Columns.Add(name, typeof(int));
            table.Columns.Add("Subject", typeof(string)); table.Columns.Add("Version", typeof(long));
            foreach (var name in new[] { "CreatedAt", "UpdatedAt", "LastMessageAt", "AssignedAt", "ResolvedAt", "ClosedAt" }) table.Columns.Add(name, typeof(DateTime));
        }
        else if (CommandText.Contains("FROM `venues`", StringComparison.Ordinal))
        { table.Columns.Add("id", typeof(int)); table.Columns.Add("owner_id", typeof(int)); table.Rows.Add(7, 9); }
        else if (CommandText.Contains("FROM `tournaments`", StringComparison.Ordinal))
        { foreach (var n in new[] { "id", "created_by", "venue_id", "owner_id" }) table.Columns.Add(n, typeof(int)); table.Rows.Add(11, 9, 7, 9); }
        else throw new InvalidOperationException("Unexpected recording command.");
        return table.CreateDataReader();
    }
    private sealed class RecordingParameters : DbParameterCollection
    {
        private readonly List<DbParameter> values = [];
        public override int Count => values.Count;
        public override object SyncRoot => this;
        public override int Add(object value) { values.Add((DbParameter)value); return values.Count - 1; }
        public override void AddRange(Array entries) { foreach (var x in entries) Add(x); }
        public override void Clear() => values.Clear();
        public override bool Contains(object value) => values.Contains((DbParameter)value);
        public override bool Contains(string name) => IndexOf(name) >= 0;
        public override void CopyTo(Array a, int i) => ((ICollection)values).CopyTo(a, i);
        public override IEnumerator GetEnumerator() => values.GetEnumerator();
        public override int IndexOf(object value) => values.IndexOf((DbParameter)value);
        public override int IndexOf(string name) => values.FindIndex(x => x.ParameterName == name);
        public override void Insert(int index, object value) => values.Insert(index, (DbParameter)value);
        public override void Remove(object value) => values.Remove((DbParameter)value);
        public override void RemoveAt(int i) => values.RemoveAt(i);
        public override void RemoveAt(string name) => RemoveAt(IndexOf(name));
        protected override DbParameter GetParameter(int i) => values[i];
        protected override DbParameter GetParameter(string name) => values[IndexOf(name)];
        protected override void SetParameter(int i, DbParameter value) => values[i] = value;
        protected override void SetParameter(string name, DbParameter value) => values[IndexOf(name)] = value;
    }
}
