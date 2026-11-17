using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase4.Verify;

namespace SportHub.RankSeasons.Phase5.Verify;

internal static class Phase5Schema
{
    public const string Migration="20261116040322_AddSeasonEnrollmentActivationProof";
    public static async Task ApplyOrVerifyAsync(string cs,DatabaseInspection before,bool migrate,string folder,bool allowPendingLifecycleAudit=false)
    {
        await Phase4Schema.ApplyOrVerifyAsync(cs,before,false,folder);
        await using var context=FixtureRegistry.Context(cs);
        await context.Database.OpenConnectionAsync();var c=(MySqlConnection)context.Database.GetDbConnection();
        async Task<int> Count(string sql){await using var cmd=new MySqlCommand(sql,c);return Convert.ToInt32(await cmd.ExecuteScalarAsync());}
        var backedUp=false;
        async Task BackupOnce()
        {
            if(!backedUp && before.RowCounts.Any(p=>p.Key!="__efmigrationshistory" && p.Value>0))
            {await SupplementalSchema.Backup(cs,folder);backedUp=true;}
        }
        var present=await Count("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='userseasonenrollments'");
        var sequence=await Count("SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='matches' AND COLUMN_NAME='result_sequence'");
        if(before.Migrations.Count<14 && migrate)
        {
            if(before.Migrations.Count==12 && (present!=0 || sequence!=0 || await Count("SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='rankseasons' AND COLUMN_NAME='ResultSequence'")!=0 ||
                await Count("SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND CONSTRAINT_NAME IN ('AK_UserSportRanks_Id_UserId_SportId','AK_RankSeasons_Id_SportId')")!=0))
                throw new InvalidOperationException("Partial Phase 5 migration; inspect and forward repair, never replay DDL.");
            if(await Count("SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='rankseasons' AND COLUMN_NAME='EnrollmentActivatedAt'")!=0 ||
                await Count("SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME IN ('TR_RankSeasons_EnrollmentActivation','TR_UserSeasonEnrollments_ActivationProof')")!=0)
                throw new InvalidOperationException("Partial activation proof migration; no replay.");
            var sql=context.GetService<IMigrator>().GenerateScript(before.Migrations[^1],Migration);
            if(sql.Contains("DROP TABLE",StringComparison.OrdinalIgnoreCase) || sql.Contains("DELETE FROM",StringComparison.OrdinalIgnoreCase) || sql.Contains("UPDATE `UserSportRanks`",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Unexpected data/destructive operation in enrollment migration.");
            await File.WriteAllTextAsync(Path.Combine(folder,"reviewed-ef-migration.sql"),sql);
            await BackupOnce();
            Console.WriteLine("Applying reviewed EF enrollment migration SHA256="+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql))));
            await context.GetService<IMigrator>().MigrateAsync(Migration);
            present=1;
        }
        if(present!=1)throw new InvalidOperationException("Enrollment schema missing; use Migrate with preflight.");
        var triggers=await Count("SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME IN ('TR_UserSeasonEnrollments_Immutable','TR_UserSeasonEnrollments_Insert') AND ACTION_STATEMENT LIKE '%SIGNAL%45000%'");
        if(triggers!=2 || await Count("SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME='userseasonenrollments' AND DELETE_RULE='RESTRICT'")!=3 ||
            await Count("SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME='userseasonenrollments' AND CONSTRAINT_TYPE='CHECK'")!=5)
            throw new InvalidOperationException("Enrollment constraints/triggers incompatible.");
        var seqTrigger=await Count("SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME='TR_match_result_sequence_immutable'");
        if(sequence==0 && seqTrigger==0 && migrate)
        {
            await BackupOnce();
            var sql=await File.ReadAllTextAsync("docs/database/versions/V005__season_receipt_sequence.sql");
            await File.WriteAllTextAsync(Path.Combine(folder,"reviewed-v005.sql"),sql);
            foreach(var statement in SupplementalSchema.Statements(sql)){await using var cmd=new MySqlCommand(statement,c);await cmd.ExecuteNonQueryAsync();}
        }
        else if(sequence!=1 || seqTrigger!=1)throw new InvalidOperationException("V005 missing/partial; only untouched V004 may initialize receipt sequencing.");
        if(await Count("SELECT COUNT(*) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='matches' AND INDEX_NAME='uq_season_result_sequence' AND NON_UNIQUE=0")!=2 ||
            await Count("SELECT COUNT(*) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='userseasonenrollments' AND INDEX_NAME='IX_UserSeasonEnrollments_SeasonId_UserId' AND NON_UNIQUE=0")!=2 ||
            await Count("SELECT COUNT(*) FROM information_schema.KEY_COLUMN_USAGE WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME='userseasonenrollments' AND REFERENCED_TABLE_NAME IS NOT NULL")!=6)
            throw new InvalidOperationException("Enrollment unique/composite FK or result sequence key missing.");
        var after=await DatabaseInspection.ReadAsync(cs,allowPendingLifecycleAudit && before.Migrations.Count==15);
        var phase7=after.Migrations.Count is 15 or 16 or 17 && after.RowCounts.ContainsKey("rankseasonvoidaudits");
        var phase8=after.Migrations.Count is 16 or 17 && after.RowCounts.ContainsKey("rankseasonlifecycleaudits");
        var phase11=after.Migrations.Count==17 && after.Migrations[^1]=="20261117102249_AddRankSeasonFinalizationAudit" && after.RowCounts.ContainsKey("rankseasonfinalizationaudits");
        if((!phase7 && after.Migrations.Count!=14) || after.RowCounts.Count!=(phase11?34:phase8?33:phase7?32:31) || await Count("SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME IN ('TR_RankSeasons_EnrollmentActivation','TR_UserSeasonEnrollments_ActivationProof') AND ACTION_STATEMENT LIKE '%SIGNAL%45000%'")!=2)
            throw new InvalidOperationException("Phase 5 inventory differs from 14 EF migrations/30 business tables or activation proof triggers missing.");
        if(await Count("""
            SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND (
             (TABLE_NAME='userseasonenrollments' AND IS_NULLABLE='NO' AND (
              (DATA_TYPE='int' AND COLUMN_NAME IN ('Id','SeasonId','SportId','UserId','UserSportRankId','ActivationVersion','InitialRating','BaselineRankedMatches','BaselineWins','BaselineLosses','BaselineDraws')) OR
              (DATA_TYPE='varchar' AND CHARACTER_MAXIMUM_LENGTH=30 AND COLUMN_NAME IN ('InitialRankTier','EnrollmentSource')) OR
              (DATA_TYPE='datetime' AND DATETIME_PRECISION=6 AND COLUMN_NAME IN ('EnrolledAt','CreatedAt')))) OR
             (TABLE_NAME='rankseasons' AND COLUMN_NAME='ResultSequence' AND DATA_TYPE='bigint' AND IS_NULLABLE='NO') OR
             (TABLE_NAME='rankseasons' AND COLUMN_NAME='EnrollmentActivatedAt' AND DATA_TYPE='datetime' AND DATETIME_PRECISION=6 AND IS_NULLABLE='YES') OR
             (TABLE_NAME='matches' AND COLUMN_NAME='result_sequence' AND DATA_TYPE='bigint' AND IS_NULLABLE='YES'))
            """)!=18)throw new InvalidOperationException("Enrollment/activation/sequence types, nullability or precision differ.");
        if(await Count("""
            SELECT COUNT(*) FROM information_schema.KEY_COLUMN_USAGE WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME='userseasonenrollments' AND (
             (LOWER(REFERENCED_TABLE_NAME)='rankseasons' AND ((COLUMN_NAME='SeasonId' AND REFERENCED_COLUMN_NAME='Id') OR (COLUMN_NAME='SportId' AND REFERENCED_COLUMN_NAME='SportId'))) OR
             (LOWER(REFERENCED_TABLE_NAME)='usersportranks' AND ((COLUMN_NAME='UserSportRankId' AND REFERENCED_COLUMN_NAME='Id') OR (COLUMN_NAME='UserId' AND REFERENCED_COLUMN_NAME='UserId') OR (COLUMN_NAME='SportId' AND REFERENCED_COLUMN_NAME='SportId'))) OR
             (LOWER(REFERENCED_TABLE_NAME)='users' AND COLUMN_NAME='UserId' AND REFERENCED_COLUMN_NAME='Id'))
            """)!=6)throw new InvalidOperationException("Enrollment FK column mappings differ.");
        foreach(var (table,index,columns) in new[]{("matches","uq_season_result_sequence","rank_season_id,result_sequence"),("userseasonenrollments","IX_UserSeasonEnrollments_SeasonId_UserId","SeasonId,UserId")})
        {
            await using var cmd=new MySqlCommand("SELECT GROUP_CONCAT(COLUMN_NAME ORDER BY SEQ_IN_INDEX) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME=@table AND INDEX_NAME=@index AND NON_UNIQUE=0",c);
            cmd.Parameters.AddWithValue("@table",table);cmd.Parameters.AddWithValue("@index",index);
            if(Convert.ToString(await cmd.ExecuteScalarAsync())!=columns)throw new InvalidOperationException("Phase 5 unique index columns differ: "+index);
        }
        var assembly=context.GetService<IMigrationsAssembly>();
        var triggerSql=assembly.Migrations.Where(m=>m.Key.EndsWith("AddSeasonEnrollmentsAndResultSequence") || m.Key.EndsWith("AddSeasonEnrollmentActivationProof"))
            .SelectMany(m=>assembly.CreateMigration(m.Value,context.Database.ProviderName!).UpOperations.OfType<SqlOperation>().Select(s=>s.Sql))
            .Concat(SupplementalSchema.Statements(await File.ReadAllTextAsync("docs/database/versions/V005__season_receipt_sequence.sql")));
        foreach(var sql in triggerSql)
        {
            var match=Regex.Match(sql.Trim(),@"^CREATE TRIGGER (\w+) BEFORE (UPDATE|INSERT) ON (\w+) FOR EACH ROW\s+(BEGIN[\s\S]+END)$");
            if(!match.Success)continue;
            await using var cmd=new MySqlCommand("SELECT ACTION_STATEMENT FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME=@name AND EVENT_OBJECT_TABLE=@table AND EVENT_MANIPULATION=@event AND ACTION_TIMING='BEFORE'",c);
            cmd.Parameters.AddWithValue("@name",match.Groups[1].Value);cmd.Parameters.AddWithValue("@table",match.Groups[3].Value);cmd.Parameters.AddWithValue("@event",match.Groups[2].Value);
            var actual=Convert.ToString(await cmd.ExecuteScalarAsync());
            if(actual is null || Regex.Replace(actual,@"\s+"," ").Trim()!=Regex.Replace(match.Groups[4].Value,@"\s+"," ").Trim())throw new InvalidOperationException("Phase 5 trigger body mismatch: "+match.Groups[1].Value);
        }
        var definitions=new StringBuilder();
        foreach(var table in new[]{"RankSeasons","UserSportRanks","UserSeasonEnrollments","matches"})
        {await using var cmd=new MySqlCommand("SHOW CREATE TABLE "+table,c);await using var r=await cmd.ExecuteReaderAsync();await r.ReadAsync();definitions.AppendLine(r.GetString(1)+";");}
        await File.WriteAllTextAsync(Path.Combine(folder,"verified-phase5-schema.sql"),definitions.ToString());
        Console.WriteLine($"PASS Phase 5: {after.Migrations.Count} EF migrations, {after.RowCounts.Count-1} business tables, immutable activation/enrollment/composite FKs, V005 ordered receipts; no legacy backfill.");
    }
}
