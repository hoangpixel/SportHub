using System.Data;
using System.Data.Common;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Repositories;

// Caller supplies the scoped EF connection/current transaction in N3.3; no new configuration,
// database context, ownership cache or independent transaction. Not registered at startup in N3.1.
public sealed class SupportResourceOwnershipReader : ISupportResourceOwnershipReader
{
    private readonly DbConnection connection;
    private readonly DbTransaction? transaction;
    public SupportResourceOwnershipReader(DbConnection connection, DbTransaction? transaction = null)
    {
        this.connection = connection ?? throw new ArgumentNullException(nameof(connection));
        if (transaction is not null && transaction.Connection != connection)
        {
            throw new ArgumentException("Transaction must belong to the supplied connection.", nameof(transaction));
        }
        this.transaction = transaction;
    }
    public Task<SupportVenueOwnership?> ReadVenueAsync(
        int venueId,
        CancellationToken token = default) => ReadAsync(
        venueId, "SELECT `id`, `owner_id` FROM `venues` WHERE `id` = @resourceId",
        r => new SupportVenueOwnership(r.GetInt32(0), r.GetInt32(1)), token);
    public Task<SupportTournamentOwnership?> ReadTournamentAsync(
        int tournamentId,
        CancellationToken token = default) =>
        ReadAsync(
        tournamentId,
        """
        SELECT t.`id`, t.`created_by`, t.`venue_id`, v.`owner_id`
        FROM `tournaments` t LEFT JOIN `venues` v ON v.`id` = t.`venue_id`
        WHERE t.`id` = @resourceId
        """,
        r => new SupportTournamentOwnership(r.GetInt32(0), r.GetInt32(1),
            r.IsDBNull(2) ? null : r.GetInt32(2), r.IsDBNull(3) ? null : r.GetInt32(3)),
        token);
    private async Task<T?> ReadAsync<T>(
        int id,
        string sql,
        Func<DbDataReader, T> map,
        CancellationToken token) where T : class
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id));
        }
        token.ThrowIfCancellationRequested();
        var openedHere = connection.State == ConnectionState.Closed;
        try
        {
            // Include opening in cleanup: providers can change state before reporting failure.
            if (openedHere)
            {
                await connection.OpenAsync(token);
            }
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Transaction = transaction;
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@resourceId";
            parameter.DbType = DbType.Int32;
            parameter.Value = id;
            command.Parameters.Add(parameter);
            await using var reader = await command.ExecuteReaderAsync(token);
            return await reader.ReadAsync(token) ? map(reader) : null;
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }
    }
}
