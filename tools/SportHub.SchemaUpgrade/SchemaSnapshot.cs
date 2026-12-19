using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MySql.Data.MySqlClient;

namespace SportHub.SchemaUpgrade;

internal sealed record SchemaPart(string Query, List<Dictionary<string, string?>> Rows);
internal sealed record SchemaSnapshot(List<SchemaPart> Parts)
{
    internal static readonly string[] Tables = ["tournaments", "tournament_teams", "tournament_rounds", "tournament_team_members", "tournament_roster_nominations", "matches", "match_participants"];
    public string Fingerprint => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(Parts))));
    internal static async Task<SchemaSnapshot> ReadAsync(MySqlConnection connection)
    {
        var names = string.Join(',', Tables.Select(t => "'" + t + "'"));
        string[] queries = [
            $"SELECT TABLE_NAME,ENGINE,TABLE_COLLATION FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME IN ({names}) ORDER BY TABLE_NAME",
            $"SELECT TABLE_NAME,COLUMN_NAME,ORDINAL_POSITION,COLUMN_TYPE,IS_NULLABLE,COLUMN_DEFAULT,EXTRA,COLLATION_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME IN ({names}) ORDER BY TABLE_NAME,ORDINAL_POSITION",
            $"SELECT TABLE_NAME,INDEX_NAME,NON_UNIQUE,SEQ_IN_INDEX,COLUMN_NAME,SUB_PART,INDEX_TYPE,IS_VISIBLE FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME IN ({names}) ORDER BY TABLE_NAME,INDEX_NAME,SEQ_IN_INDEX",
            $"SELECT k.TABLE_NAME,k.CONSTRAINT_NAME,k.COLUMN_NAME,k.REFERENCED_TABLE_NAME,k.REFERENCED_COLUMN_NAME,r.UPDATE_RULE,r.DELETE_RULE FROM information_schema.KEY_COLUMN_USAGE k JOIN information_schema.REFERENTIAL_CONSTRAINTS r ON r.CONSTRAINT_SCHEMA=k.CONSTRAINT_SCHEMA AND r.TABLE_NAME=k.TABLE_NAME AND r.CONSTRAINT_NAME=k.CONSTRAINT_NAME WHERE k.CONSTRAINT_SCHEMA=DATABASE() AND k.TABLE_NAME IN ({names}) ORDER BY k.TABLE_NAME,k.CONSTRAINT_NAME,k.ORDINAL_POSITION",
            $"SELECT TRIGGER_NAME,EVENT_OBJECT_TABLE,EVENT_MANIPULATION,ACTION_TIMING,ACTION_STATEMENT,SQL_MODE,CHARACTER_SET_CLIENT,COLLATION_CONNECTION,DATABASE_COLLATION FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND EVENT_OBJECT_TABLE IN ({names}) ORDER BY TRIGGER_NAME",
            $"SELECT t.TABLE_NAME,c.CONSTRAINT_NAME,c.CHECK_CLAUSE FROM information_schema.CHECK_CONSTRAINTS c JOIN information_schema.TABLE_CONSTRAINTS t ON t.CONSTRAINT_SCHEMA=c.CONSTRAINT_SCHEMA AND t.CONSTRAINT_NAME=c.CONSTRAINT_NAME WHERE t.CONSTRAINT_SCHEMA=DATABASE() AND t.TABLE_NAME IN ({names}) ORDER BY t.TABLE_NAME,c.CONSTRAINT_NAME"
        ];
        var parts = new List<SchemaPart>();
        foreach (var query in queries) parts.Add(new(query, await ReadRows(connection, query)));
        return new(parts);
    }
    internal static async Task<List<Dictionary<string, string?>>> ReadRows(MySqlConnection c, string query)
    {
        using var cmd = new MySqlCommand(query, c); using var r = await cmd.ExecuteReaderAsync();
        var rows = new List<Dictionary<string, string?>>();
        while (await r.ReadAsync())
        {
            var row = new Dictionary<string, string?>();
            for (int i = 0; i < r.FieldCount; i++) row[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i) switch {
                DateTime d => d.ToString("O"), byte[] b => Convert.ToBase64String(b), var v => Convert.ToString(v, CultureInfo.InvariantCulture) };
            rows.Add(row);
        }
        return rows;
    }
    internal IReadOnlyList<string> Guards()
    {
        var sql = new List<string> { "CREATE TEMPORARY TABLE __SportHubVerifiedAdoption (Id int NOT NULL PRIMARY KEY)", "INSERT INTO __SportHubVerifiedAdoption VALUES(1)" };
        foreach (var part in Parts)
        {
            var query = part.Query[..part.Query.LastIndexOf(" ORDER BY", StringComparison.Ordinal)];
            sql.Add($"INSERT INTO __SportHubVerifiedAdoption SELECT 1 WHERE (SELECT COUNT(*) FROM ({query}) v)<>{part.Rows.Count}");
            foreach (var row in part.Rows)
            {
                var predicate = string.Join(" AND ", row.Select(pair => $"BINARY v.`{pair.Key}` <=> " + (pair.Value == null ? "NULL" : "BINARY CONVERT(X'" + Convert.ToHexString(Encoding.UTF8.GetBytes(pair.Value)) + "' USING utf8mb4)")));
                sql.Add($"INSERT INTO __SportHubVerifiedAdoption SELECT 1 WHERE (SELECT COUNT(*) FROM ({query}) v WHERE {predicate})<>1");
            }
        }
        sql.Add("DROP TEMPORARY TABLE __SportHubVerifiedAdoption"); return sql;
    }
}
