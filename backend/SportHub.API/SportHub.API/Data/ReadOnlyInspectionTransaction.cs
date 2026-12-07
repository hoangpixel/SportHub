using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;

namespace SportHub.API.Data;

// Server-enforced read-only snapshot. Session characteristics are restored before reuse.
public sealed class ReadOnlyInspectionTransaction : IAsyncDisposable
{
    private readonly AppDbContext context;
    private readonly MySqlTransaction transaction;
    private readonly IDbContextTransaction enlisted;
    private readonly bool closeConnection, originalReadOnly;
    private readonly string originalIsolation;
    private ReadOnlyInspectionTransaction(
        AppDbContext context,
        MySqlTransaction transaction,
        IDbContextTransaction enlisted,
        bool closeConnection,
        bool originalReadOnly,
        string originalIsolation)
    {
        this.context = context;
        this.transaction = transaction;
        this.enlisted = enlisted;
        this.closeConnection = closeConnection;
        this.originalReadOnly = originalReadOnly;
        this.originalIsolation = originalIsolation;
    }

    public static async Task<ReadOnlyInspectionTransaction> BeginAsync(
        AppDbContext context,
        CancellationToken token = default)
    {
        if (!context.Database.IsRelational()
            || context.Database.CurrentTransaction is not null
            || context.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Diagnostics require a clean, independent relational unit of work.");
        }
        var connection = context.Database.GetDbConnection() as MySqlConnection ?? throw new InvalidOperationException("MySQL diagnostics only.");
        var close = connection.State != ConnectionState.Open;
        if (close)
        {
            await context.Database.OpenConnectionAsync(token);
        }
        bool original;
        await using (var query = new MySqlCommand("SELECT @@SESSION.transaction_read_only", connection))
            original = Convert.ToInt32(await query.ExecuteScalarAsync(token)) != 0;
        string isolation;
        await using (var query = new MySqlCommand("SELECT @@SESSION.transaction_isolation", connection))
            isolation = Convert.ToString(await query.ExecuteScalarAsync(token)) ?? throw new InvalidOperationException("Unknown isolation level.");
        MySqlTransaction? transaction = null;
        try
        {
            await using (var command = new MySqlCommand("SET SESSION TRANSACTION READ ONLY", connection))
                await command.ExecuteNonQueryAsync(token);
            transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
            var enlisted = await context.Database.UseTransactionAsync(transaction, token)
                ?? throw new InvalidOperationException("Cannot enlist the read-only snapshot.");
            return new(context, transaction, enlisted, close, original, isolation);
        }
        catch
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
            await RestoreAsync(connection, original, isolation);
            if (close)
            {
                await context.Database.CloseConnectionAsync();
            }
            throw;
        }
    }
    private static async Task RestoreAsync(MySqlConnection connection, bool readOnly, string isolation)
    {
        await using var command = new MySqlCommand(readOnly ? "SET SESSION TRANSACTION READ ONLY" : "SET SESSION TRANSACTION READ WRITE", connection);
        await command.ExecuteNonQueryAsync(CancellationToken.None);
        var keyword = isolation switch
        {
            "READ-UNCOMMITTED" => "READ UNCOMMITTED",
            "READ-COMMITTED" => "READ COMMITTED",
            "REPEATABLE-READ" => "REPEATABLE READ",
            "SERIALIZABLE" => "SERIALIZABLE",
            _ => throw new InvalidOperationException("Unknown original isolation level.")
        };
        await using var reset = new MySqlCommand("SET SESSION TRANSACTION ISOLATION LEVEL " + keyword, connection);
        await reset.ExecuteNonQueryAsync(CancellationToken.None);
    }
    public async ValueTask DisposeAsync()
    {
        try
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
        finally
        {
            await enlisted.DisposeAsync();
            await transaction.DisposeAsync();
            try
            {
                await RestoreAsync(
                    (MySqlConnection)context.Database.GetDbConnection(),
                    originalReadOnly,
                    originalIsolation);
            }
            finally
            {
                if (closeConnection)
                {
                    await context.Database.CloseConnectionAsync();
                }
            }
        }
    }
}
