using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;
using SportHub.API.Data;

namespace SportHub.RankSeasons.Phase7.Verify;

internal static class Phase7Schema
{
    public const string Migration="20261116060712_AddRankSeasonVoidLifecycle";
    public static AppDbContext Context(string cs)=>new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs).Options);
    public static async Task Upgrade(string cs,bool clone,string folder,string? rehearsalScript=null)
    {
        var before=await TargetEvidence.Read(cs,clone);
        if(before.Migrations.Length!=14 || before.Migrations[^1]!="20261116040322_AddSeasonEnrollmentActivationProof" || before.Rows.Count!=31)
            throw new InvalidOperationException("Only the verified intact Phase 6 baseline may upgrade; no DDL replay.");
        await using var c=Context(cs);await c.Database.OpenConnectionAsync();
        await using(var q=new MySqlCommand("SELECT COUNT(*) FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND ((TABLE_NAME='rankseasons' AND COLUMN_NAME='VoidedAt') OR TABLE_NAME='rankseasonvoidaudits')",(MySqlConnection)c.Database.GetDbConnection()))
            if(Convert.ToInt32(await q.ExecuteScalarAsync())!=0)throw new InvalidOperationException("Partial Phase 7 schema; reviewed forward recovery required.");
        var sql=c.GetService<IMigrator>().GenerateScript(before.Migrations[^1],Migration);
        if(rehearsalScript is not null && sql!=await File.ReadAllTextAsync(rehearsalScript))throw new InvalidOperationException("Migration differs from the rehearsed SQL; source DDL refused.");
        if(sql.Contains("DROP TABLE",StringComparison.OrdinalIgnoreCase) || sql.Contains("DELETE FROM",StringComparison.OrdinalIgnoreCase) ||
            sql.Contains("UPDATE `UserSportRanks`",StringComparison.OrdinalIgnoreCase) || sql.Contains("ALTER TABLE `matches`",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Unexpected migration scope.");
        await File.WriteAllTextAsync(Path.Combine(folder,clone?"clone-upgrade-reviewed.sql":"source-upgrade-reviewed.sql"),sql);
        await c.GetService<IMigrator>().MigrateAsync(Migration);
        await Verify(cs,clone);
        var after=await TargetEvidence.Read(cs,clone);
        if(before.Rows.Where(p=>p.Key!="__efmigrationshistory").Any(p=>!after.Rows.TryGetValue(p.Key,out var count) || count!=p.Value || before.ContentHashes[p.Key]!=after.ContentHashes[p.Key]) ||
            after.Rows["rankseasonvoidaudits"]!=0)throw new InvalidOperationException("Migration changed pre-existing business content.");
    }
    public static async Task Verify(string cs,bool clone)
    {
        var state=await TargetEvidence.Read(cs,clone);
        await using var c=Context(cs);
        var phase11=!clone && state.Migrations.Length==17 && state.Migrations[^1]=="20261117102249_AddRankSeasonFinalizationAudit" && state.Rows.ContainsKey("rankseasonfinalizationaudits");
        var phase8=!clone && (state.Migrations.Length==16 && state.Migrations[^1]=="20261116074446_AddRankSeasonLifecycleAudits" || phase11) && state.Rows.ContainsKey("rankseasonlifecycleaudits");
        if((!phase8 && (state.Migrations.Length!=15 || state.Migrations[^1]!=Migration)) || state.Rows.Count!=(phase11?34:phase8?33:32) || c.Database.HasPendingModelChanges())throw new InvalidOperationException("Phase 7 migration/model inventory mismatch.");
        await c.Database.OpenConnectionAsync();var conn=(MySqlConnection)c.Database.GetDbConnection();
        foreach(var name in new[]{"TR_VoidAudit_Immutable","TR_VoidAudit_Insert","TR_RankSeasons_VoidDecision","TR_RankSeasons_NoInitialVoid","TR_Snapshots_NoVoid","TR_UserSeasonRankResults_Immutable","TR_UserSeasonEnrollments_Immutable","TR_match_result_sequence_immutable"})
        {await using var q=new MySqlCommand("SELECT COUNT(*) FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME=@name AND ACTION_STATEMENT LIKE '%SIGNAL%45000%'",conn);q.Parameters.AddWithValue("@name",name);if(Convert.ToInt32(await q.ExecuteScalarAsync())!=1)throw new InvalidOperationException("Required protective trigger missing: "+name);}
        await using(var q=new MySqlCommand("SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME='rankseasonvoidaudits' AND DELETE_RULE='RESTRICT'",conn))
            if(Convert.ToInt32(await q.ExecuteScalarAsync())!=2)throw new InvalidOperationException("Audit RESTRICT FKs missing.");
        await using(var q=new MySqlCommand("SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME='rankseasonvoidaudits' AND CONSTRAINT_TYPE='CHECK'",conn))
            if(Convert.ToInt32(await q.ExecuteScalarAsync())!=4)throw new InvalidOperationException("Audit CHECKs missing.");
        var assembly=c.GetService<IMigrationsAssembly>();var migration=assembly.CreateMigration(assembly.Migrations[Migration],c.Database.ProviderName!);
        foreach(var sql in migration.UpOperations.OfType<SqlOperation>())
        {
            var match=Regex.Match(sql.Sql.Trim(),@"^CREATE TRIGGER (\w+) BEFORE (UPDATE|INSERT) ON (\w+) FOR EACH ROW\s+(BEGIN[\s\S]+END)$");
            if(!match.Success)throw new InvalidOperationException("Unexpected Phase 7 SQL operation.");
            await using var q=new MySqlCommand("SELECT ACTION_STATEMENT FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME=@name AND EVENT_OBJECT_TABLE=@table AND EVENT_MANIPULATION=@event AND ACTION_TIMING='BEFORE'",conn);
            q.Parameters.AddWithValue("@name",match.Groups[1].Value);q.Parameters.AddWithValue("@table",match.Groups[3].Value);q.Parameters.AddWithValue("@event",match.Groups[2].Value);
            var body=Convert.ToString(await q.ExecuteScalarAsync());
            if(body is null || Regex.Replace(body,@"\s+"," ").Trim()!=Regex.Replace(match.Groups[4].Value,@"\s+"," ").Trim())throw new InvalidOperationException("Phase 7 protective trigger differs: "+match.Groups[1].Value);
        }
    }
}
