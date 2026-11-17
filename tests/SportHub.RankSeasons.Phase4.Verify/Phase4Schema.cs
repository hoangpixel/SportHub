using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;

namespace SportHub.RankSeasons.Phase4.Verify;

internal static class Phase4Schema
{
    public static async Task ApplyOrVerifyAsync(string connectionString, DatabaseInspection before, bool initialize, string folder)
    {
        await SupplementalSchema.ApplyOrVerifyAsync(connectionString,before,false,folder);
        await using var connection=new MySqlConnection(connectionString); await connection.OpenAsync();
        async Task<int> Count(string query) { await using var c=new MySqlCommand(query,connection); return Convert.ToInt32(await c.ExecuteScalarAsync()); }
        var columns=await Count("SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND ((TABLE_NAME='tournament_teams' AND COLUMN_NAME IN ('nominated_by','reviewed_by','reviewed_at','roster_frozen_at','roster_hash','roster_count')) OR (TABLE_NAME='tournament_team_members' AND COLUMN_NAME='tournament_id') OR (TABLE_NAME='matches' AND COLUMN_NAME IN ('result_kind','rating_outcome','result_audited_at','forfeiting_team_id','result_reason','tiebreak_type','tiebreak_winner_id','tiebreak_recorded_by','tiebreak_recorded_at')))");
        var table=await Count("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='tournament_roster_nominations'");
        var triggers=await Count("SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME IN ('TR_frozen_registration_immutable','TR_frozen_roster_no_update','TR_frozen_roster_insert','TR_nomination_insert','TR_nomination_no_update','TR_match_v4_result_immutable') AND ACTION_TIMING='BEFORE' AND ACTION_STATEMENT LIKE '%SIGNAL%45000%'");
        if(columns==0 && table==0 && triggers==0 && initialize)
        {
            if(await Count("SELECT COUNT(*) FROM (SELECT tt.tournament_id,r.user_id FROM tournament_team_members r JOIN tournament_teams tt ON tt.id=r.tournament_team_id GROUP BY tt.tournament_id,r.user_id HAVING COUNT(*)>1) duplicates")!=0 ||
                await Count("SELECT COUNT(*) FROM tournament_team_members r LEFT JOIN tournament_teams tt ON tt.id=r.tournament_team_id WHERE tt.id IS NULL")!=0)
                throw new InvalidOperationException("V004 legacy roster collision/orphan. Resolve through reviewed business migration; no automatic repair.");
            if(before.RowCounts.Any(p=>p.Key!="__efmigrationshistory" && p.Value>0)) await SupplementalSchema.Backup(connectionString,folder);
            var sql=await File.ReadAllTextAsync("docs/database/versions/V004__team_elo_registration.sql");
            await File.WriteAllTextAsync(Path.Combine(folder,"schema-reviewed.sql"),sql);
            Console.WriteLine("Applying V004 SHA256="+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql))));
            foreach(var statement in SupplementalSchema.Statements(sql)) { await using var c=new MySqlCommand(statement,connection); await c.ExecuteNonQueryAsync(); }
            await ApplyOrVerifyAsync(connectionString,await DatabaseInspection.ReadAsync(connectionString),false,folder);
            return;
        }
        if(columns!=16 || table!=1 || triggers!=6) throw new InvalidOperationException("V004 absent/partial/incompatible. Initialize only an untouched V003 baseline; never replay partial DDL.");
        if(await Count("SELECT COUNT(*) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='tournament_team_members' AND INDEX_NAME='uq_tournament_user' AND NON_UNIQUE=0")!=2 ||
            await Count("SELECT COUNT(*) FROM information_schema.KEY_COLUMN_USAGE WHERE CONSTRAINT_SCHEMA=DATABASE() AND CONSTRAINT_NAME='fk_frozen_roster_tournament_team' AND ((COLUMN_NAME='tournament_team_id' AND REFERENCED_COLUMN_NAME='id') OR (COLUMN_NAME='tournament_id' AND REFERENCED_COLUMN_NAME='tournament_id'))")!=2 ||
            await Count("SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME='tournament_roster_nominations'")!=3)
            throw new InvalidOperationException("V004 roster unique/composite FK/nomination constraints mismatch.");
        var phase5=before.RowCounts.ContainsKey("userseasonenrollments");
        var phase7=before.Migrations.Count is 15 or 16 or 17 && before.RowCounts.ContainsKey("rankseasonvoidaudits");
        var phase8=before.Migrations.Count is 16 or 17 && before.RowCounts.ContainsKey("rankseasonlifecycleaudits");
        var phase11=before.Migrations.Count==17 && before.Migrations[^1]=="20261117102249_AddRankSeasonFinalizationAudit" && before.RowCounts.ContainsKey("rankseasonfinalizationaudits");
        if(!(phase5?before.Migrations.Count is 13 or 14 or 15 or 16 or 17:before.Migrations.Count==12) || before.RowCounts.Count!=(phase11?34:phase8?33:phase7?32:phase5?31:30)) throw new InvalidOperationException("Unexpected EF/supplemental table inventory.");
        if(await Count("SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND ((TABLE_NAME='tournament_team_members' AND COLUMN_NAME='tournament_id' AND DATA_TYPE='int' AND IS_NULLABLE='NO') OR (TABLE_NAME='matches' AND COLUMN_NAME IN ('result_audited_at','tiebreak_recorded_at') AND DATA_TYPE='datetime' AND DATETIME_PRECISION=6) OR (TABLE_NAME='tournament_teams' AND COLUMN_NAME IN ('reviewed_at','roster_frozen_at') AND DATA_TYPE='datetime' AND DATETIME_PRECISION=6))")!=5)
            throw new InvalidOperationException("V004 required types/nullability/time precision differ.");
        foreach(var version in new[]{"V003__ranked_match_provenance.sql","V004__team_elo_registration.sql"})
        foreach(var statement in SupplementalSchema.Statements(await File.ReadAllTextAsync(Path.Combine("docs/database/versions",version))))
        {
            var trigger=Regex.Match(statement,@"^CREATE TRIGGER (\w+) BEFORE (UPDATE|INSERT) ON (\w+) FOR EACH ROW\s+(BEGIN[\s\S]+END)$");
            if(!trigger.Success) continue;
            await using var q=new MySqlCommand("SELECT ACTION_STATEMENT FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME=@name AND EVENT_OBJECT_TABLE=@table AND ACTION_TIMING='BEFORE' AND EVENT_MANIPULATION=@event",connection);
            q.Parameters.AddWithValue("@name",trigger.Groups[1].Value);q.Parameters.AddWithValue("@table",trigger.Groups[3].Value);q.Parameters.AddWithValue("@event",trigger.Groups[2].Value);
            var actual=Convert.ToString(await q.ExecuteScalarAsync());
            string Normalize(string value)=>Regex.Replace(value,@"\s+"," ").Trim();
            if(actual is null || Normalize(actual)!=Normalize(trigger.Groups[4].Value))throw new InvalidOperationException("Immutable trigger body mismatch: "+trigger.Groups[1].Value);
        }
        var definitions=new StringBuilder();
        foreach(var name in SupplementalSchema.Tables.Append("tournament_roster_nominations"))
        {
            await using var q=new MySqlCommand("SHOW CREATE TABLE "+name,connection);await using var r=await q.ExecuteReaderAsync();
            await r.ReadAsync();definitions.AppendLine(r.GetString(1)+";");
        }
        await File.WriteAllTextAsync(Path.Combine(folder,"verified-supplemental-schema.sql"),definitions.ToString());
        Console.WriteLine($"PASS V004: {before.RowCounts.Count-1} business tables, {before.Migrations.Count} EF migrations, frozen roster unique/composite FK, six companion triggers; V003 retained.");
    }
}
