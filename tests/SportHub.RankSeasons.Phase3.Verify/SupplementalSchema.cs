using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.RankSeasons.Phase2.Verify;

namespace SportHub.RankSeasons.Phase3.Verify;

internal static class SupplementalSchema
{
    public static readonly string[] Tables=["tournaments","tournament_rounds","tournament_teams","tournament_team_members","matches","match_participants"];

    public static async Task ApplyOrVerifyAsync(string connectionString,DatabaseInspection before,bool initialize,string artifacts)
    {
        await using var connection=new MySqlConnection(connectionString);
        await connection.OpenAsync();
        async Task<int> Count(string query)
        {
            await using var cmd=new MySqlCommand(query,connection);
            return Convert.ToInt32(await cmd.ExecuteScalarAsync());
        }
        var present=Tables.Count(t=>before.RowCounts.ContainsKey(t));
        if(present==0 && initialize)
        {
            if(await Count("SELECT @@lower_case_table_names")!=1) throw new InvalidOperationException("Review canonical casing before applying this Windows supplemental script on another server.");
            if(before.RowCounts.Any(p=>!p.Key.Equals("__efmigrationshistory",StringComparison.OrdinalIgnoreCase) && p.Value>0))
                await Backup(connectionString,artifacts);
            var sql=await File.ReadAllTextAsync("docs/database/versions/V003__ranked_match_provenance.sql");
            await File.WriteAllTextAsync(Path.Combine(artifacts,"schema-reviewed.sql"),sql);
            Console.WriteLine("Applying reviewed V003 SQL SHA256="+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql))));
            foreach(var statement in Statements(sql))
            {
                await using var command=new MySqlCommand(statement,connection);
                await command.ExecuteNonQueryAsync();
            }
            Console.WriteLine("Created six supplemental Match/Tournament tables and two protective triggers; EF history untouched.");
        }
        else if(present!=6) throw new InvalidOperationException("Supplemental schema missing/partial. Use InitializeSchema only when all six tables are absent; never replay after partial DDL.");
        if(await Count("SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='matches' AND COLUMN_NAME IN ('rank_season_id','rank_season_version','start_roster_count','started_by','rating_policy')")!=5 ||
            await Count("SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME IN ('TR_matches_provenance_immutable','TR_match_participants_immutable') AND ACTION_TIMING='BEFORE' AND EVENT_MANIPULATION='UPDATE'")!=2)
            throw new InvalidOperationException("Existing supplemental schema is incompatible; no automatic ALTER/backfill is allowed.");
        var v4=await Count("SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='matches' AND COLUMN_NAME='result_kind'")==1;
        if(await Count("SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME IN ('tournaments','tournament_rounds','tournament_teams','tournament_team_members','matches','match_participants')")!=(v4?27:21))
            throw new InvalidOperationException("Supplemental foreign keys do not match V003.");
        if(await Count("SELECT COUNT(*) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='match_participants' AND INDEX_NAME='uq_match_participants_1' AND NON_UNIQUE=0")!=2)
            throw new InvalidOperationException("Participant unique match/user receipt is missing.");
        Console.WriteLine($"PASS V003 provenance columns, {(v4?27:21)} foreign keys (V004 aware), participant unique index and two triggers");
    }

    internal static IEnumerable<string> Statements(string sql)
    {
        var delimiter=";";
        var buffer=new StringBuilder();
        foreach(var line in sql.Split('\n'))
        {
            var trimmed=line.Trim();
            if(trimmed.StartsWith("--") || trimmed.Length==0) continue;
            if(trimmed.StartsWith("DELIMITER ")) { delimiter=trimmed[10..].Trim(); continue; }
            buffer.AppendLine(line);
            if(trimmed.EndsWith(delimiter,StringComparison.Ordinal))
            {
                var statement=buffer.ToString().Trim();
                yield return statement[..^delimiter.Length];
                buffer.Clear();
            }
        }
        if(buffer.ToString().Trim().Length!=0) throw new InvalidOperationException("Incomplete versioned SQL statement.");
    }

    internal static async Task Backup(string connectionString,string artifacts)
    {
        var target=new MySqlConnectionStringBuilder(connectionString);
        var start=new ProcessStartInfo("mysqldump"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
        foreach(var arg in new[]{"--protocol=TCP","--host="+target.Server,"--port="+target.Port,"--user="+target.UserID,
            "--single-transaction","--routines","--triggers","--events","--no-tablespaces","--set-gtid-purged=OFF",
            "--result-file="+Path.Combine(artifacts,"sporthub-before.sql"),"sporthub"}) start.ArgumentList.Add(arg);
        start.Environment["MYSQL_PWD"]=target.Password;
        using var process=Process.Start(start)!;
        var error=process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync(); await error;
        if(process.ExitCode!=0) throw new InvalidOperationException("Backup failed; no DDL will be requested.");
    }
}
