using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SportHub.API.Data;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase6.Verify;
using SportHub.RankSeasons.Phase7.Verify;
using SportHub.RankSeasons.Phase8.Verify;

namespace SportHub.RankSeasons.Phase11.Verify;

internal static class Phase11Schema
{
    public const string Migration="20261117102249_AddRankSeasonFinalizationAudit";
    public static async Task Preflight(string cs,string folder)
    {
        TargetEvidence.Guard(cs,false);await Phase8Schema.Verify(cs,folder);
        var state=await TargetEvidence.Read(cs,false);
        if(state.Migrations.Length is not (16 or 17))throw new InvalidOperationException("Only reviewed Phase 8/11 source is supported.");
        if(state.Migrations.Length==17)await Verify(cs,folder);
    }
    public static async Task Prepare(string cs,string folder)
    {
        await Preflight(cs,folder);var before=await TargetEvidence.Read(cs,false);
        if(before.Migrations.Length!=16)throw new InvalidOperationException("Audit schema already present; migration replay is not permitted.");
        await using var c=Phase7Schema.Context(cs);await c.Database.OpenConnectionAsync();var store=new SportHub.API.Repositories.MatchIntegrationRepository(c);
        await using(var q=store.Command("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND LOWER(TABLE_NAME)='rankseasonfinalizationaudits'"))
            if(Convert.ToInt32(await q.ExecuteScalarAsync())!=0)throw new InvalidOperationException("Partial audit DDL exists; reviewed forward recovery required.");
        await using(var q=store.Command("SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE DB='sporthub' AND ID<>CONNECTION_ID() AND COMMAND<>'Sleep'"))
            if(Convert.ToInt32(await q.ExecuteScalarAsync())!=0)throw new InvalidOperationException("Coordinate source writers before additive DDL.");
        var assembly=c.GetService<IMigrationsAssembly>();var migration=assembly.CreateMigration(assembly.Migrations[Migration],c.Database.ProviderName!);
        if(migration.UpOperations.Any(o=>o switch {CreateTableOperation t=>t.Name!="RankSeasonFinalizationAudits",CreateIndexOperation i=>i.Table!="RankSeasonFinalizationAudits",SqlOperation s=>!s.Sql.TrimStart().StartsWith("CREATE TRIGGER TR_FinalizeAudit_",StringComparison.Ordinal),_=>true}))
            throw new InvalidOperationException("Migration escaped owned additive audit scope.");
        var sql=c.GetService<IMigrator>().GenerateScript(before.Migrations[^1],Migration);await File.WriteAllTextAsync(Path.Combine(folder,"reviewed-phase11-migration.sql"),sql);
        // Backup verifies checksum/DDL structure and unchanged source; it never restores anywhere.
        await SourceBackup.CaptureAsync(cs,await DatabaseInspection.ReadAsync(cs),folder);
        var cutoff=await TargetEvidence.Read(cs,false);
        if(!TargetEvidence.SameContent(before,cutoff)||before.SchemaHash!=cutoff.SchemaHash)throw new InvalidOperationException("Source changed during backup/review.");
        await c.GetService<IMigrator>().MigrateAsync(Migration);await Verify(cs,folder);var after=await TargetEvidence.Read(cs,false);
        if(before.ContentHashes.Where(p=>p.Key!="__efmigrationshistory").Any(p=>after.ContentHashes[p.Key]!=p.Value)||after.Rows["rankseasonfinalizationaudits"]!=0)throw new InvalidOperationException("Additive DDL changed pre-existing business content.");
        await File.WriteAllTextAsync(Path.Combine(folder,"migration-result.json"),JsonSerializer.Serialize(new{Migration,Before=before,After=after,SqlSha256=Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(sql))),CloneAccessed=false},FixtureRegistry.Json));
        Console.WriteLine("PASS additive audit migration, verified source backup, no business DML and no clone access.");
    }
    public static async Task Verify(string cs,string folder)
    {
        TargetEvidence.Guard(cs,false);var state=await TargetEvidence.Read(cs,false);
        if(state.Migrations.Length!=17||state.Migrations[^1]!=Migration||state.Rows.Count!=34||!state.Rows.ContainsKey("rankseasonfinalizationaudits"))throw new InvalidOperationException("Phase 11 inventory mismatch.");
        await using var c=Phase7Schema.Context(cs);await c.Database.OpenConnectionAsync();var store=new SportHub.API.Repositories.MatchIntegrationRepository(c);
        if(c.Database.HasPendingModelChanges())throw new InvalidOperationException("EF model/snapshot differs.");
        foreach(var (query,count) in new[]{
            ("SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND LOWER(TABLE_NAME)='rankseasonfinalizationaudits' AND DELETE_RULE='RESTRICT'",2),
            ("SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND LOWER(TABLE_NAME)='rankseasonfinalizationaudits' AND CONSTRAINT_TYPE='CHECK'",2),
            ("SELECT COUNT(*) FROM information_schema.STATISTICS WHERE TABLE_SCHEMA=DATABASE() AND LOWER(TABLE_NAME)='rankseasonfinalizationaudits' AND COLUMN_NAME='SeasonId' AND NON_UNIQUE=0",1)})
        {await using var q=store.Command(query);if(Convert.ToInt32(await q.ExecuteScalarAsync())!=count)throw new InvalidOperationException("Audit physical FK/CHECK/unique constraint mismatch.");}
        var assembly=c.GetService<IMigrationsAssembly>();var migration=assembly.CreateMigration(assembly.Migrations[Migration],c.Database.ProviderName!);
        foreach(var op in migration.UpOperations.OfType<SqlOperation>())
        {
            var m=Regex.Match(op.Sql.Trim(),@"^CREATE TRIGGER (\w+) BEFORE (UPDATE|INSERT) ON (\w+) FOR EACH ROW\s+(BEGIN[\s\S]+END)$");if(!m.Success)throw new InvalidOperationException("Unexpected audit trigger.");
            await using var q=store.Command("SELECT ACTION_STATEMENT FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME=@name AND EVENT_MANIPULATION=@event AND ACTION_TIMING='BEFORE'",("@name",m.Groups[1].Value),("@event",m.Groups[2].Value));
            var actual=Convert.ToString(await q.ExecuteScalarAsync());if(actual is null||Regex.Replace(actual,@"\s+"," ").Trim()!=Regex.Replace(m.Groups[4].Value,@"\s+"," ").Trim())throw new InvalidOperationException("Finalization audit trigger differs.");
        }
    }
}
