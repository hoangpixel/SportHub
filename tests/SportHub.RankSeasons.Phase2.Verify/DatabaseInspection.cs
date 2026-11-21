using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;

namespace SportHub.RankSeasons.Phase2.Verify;

internal sealed record DatabaseInspection(string Host, uint Port, string Database, string Version,
    Dictionary<string, long> RowCounts, List<string> Migrations)
{
    public static async Task<DatabaseInspection> ReadAsync(string connectionString, bool allowPendingEnrollment = false)
    {
        var target = new MySqlConnectionStringBuilder(connectionString);
        if (target.Database != "sporthub" || target.Port != 3306 ||
            !new[] { "localhost", "127.0.0.1", "::1" }.Contains(target.Server, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only local sporthub on port 3306 is authorized.");
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync();
        async Task<object?> Scalar(string sql)
        {
            await using var command = new MySqlCommand(sql, connection);
            return await command.ExecuteScalarAsync();
        }
        if (Convert.ToString(await Scalar("SELECT DATABASE()")) != "sporthub") throw new InvalidOperationException("Wrong database.");
        var version = Convert.ToString(await Scalar("SELECT VERSION()"))!;
        var tables = new List<string>();
        await using (var command = new MySqlCommand("SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_TYPE='BASE TABLE' ORDER BY TABLE_NAME", connection))
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) tables.Add(reader.GetString(0));
        var counts = new Dictionary<string, long>();
        foreach (var table in tables) counts.Add(table, Convert.ToInt64(await Scalar($"SELECT COUNT(*) FROM `{table.Replace("`", "``")}`")));
        if (!tables.Contains("RankSeasons", StringComparer.OrdinalIgnoreCase) || !tables.Contains("UserSeasonRankResults", StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Phase 1 tables are missing.");
        var migrations = new List<string>();
        await using (var command = new MySqlCommand("SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId", connection))
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) migrations.Add(reader.GetString(0));
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connectionString).Options);
        var expected=context.Database.GetMigrations().ToArray();
        if (!(expected.Length==16 && expected[^1]=="20261116074446_AddRankSeasonLifecycleAudits" || expected.Length==17 && expected[^1]=="20261117102249_AddRankSeasonFinalizationAudit" && expected[^2]=="20261116074446_AddRankSeasonLifecycleAudits") ||
            !(migrations.Count==expected.Length || expected.Length==17 && migrations.Count==16 || allowPendingEnrollment && migrations.Count>=12 && migrations.Count<expected.Length) ||
            !migrations.SequenceEqual(expected.Take(migrations.Count)) || context.Database.HasPendingModelChanges())
            throw new InvalidOperationException("Phase 1 migration history/model does not match the required baseline.");
        if (Convert.ToInt32(await Scalar("SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME='TR_UserSeasonRankResults_Immutable' AND EVENT_MANIPULATION='UPDATE' AND ACTION_TIMING='BEFORE' AND LOWER(EVENT_OBJECT_TABLE)='userseasonrankresults' AND ACTION_STATEMENT LIKE '%SIGNAL%45000%'")) != 1)
            throw new InvalidOperationException("Snapshot immutable trigger is missing or incompatible.");
        Console.WriteLine($"Target: {target.Server}:{target.Port}/{target.Database}; MySQL={version}; migrations={migrations.Count}; immutable trigger present");
        foreach (var (table, count) in counts) Console.WriteLine($"Inventory {table}: {count}");
        return new(target.Server, target.Port, target.Database, version, counts, migrations);
    }
}
