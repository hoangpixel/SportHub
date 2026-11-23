using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using MySql.Data.MySqlClient;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase5.Verify;
using SportHub.RankSeasons.Phase7.Verify;

namespace SportHub.RankSeasons.Phase8.Verify;

internal static class Phase8Schema
{
    public const string Migration="20261116074446_AddRankSeasonLifecycleAudits";
    public static async Task Preflight(string cs,string folder)
    {
        TargetEvidence.Guard(cs,false);var inventory=await DatabaseInspection.ReadAsync(cs,true);
        if(inventory.Migrations.Count is not (15 or 16 or 17))throw new InvalidOperationException("Only intact Phase 7/8/11 source is supported.");
        await Phase5Schema.ApplyOrVerifyAsync(cs,inventory,false,folder,true);await Phase7Schema.Verify(cs,false);
    }
    public static async Task Migrate(string cs,string folder)
    {
        await Preflight(cs,folder);var before=await TargetEvidence.Read(cs,false);
        if(before.Migrations.Length!=15)throw new InvalidOperationException("Use InspectOnly for already upgraded source; no DDL replay.");
        await using var c=Phase7Schema.Context(cs);await c.Database.OpenConnectionAsync();var connection=(MySqlConnection)c.Database.GetDbConnection();
        await using(var q=new MySqlCommand("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='rankseasonlifecycleaudits'",connection))
            if(Convert.ToInt32(await q.ExecuteScalarAsync())!=0)throw new InvalidOperationException("Partial lifecycle audit migration; hold for reviewed forward recovery.");
        await using(var q=new MySqlCommand("SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE DB='sporthub' AND ID<>CONNECTION_ID() AND COMMAND<>'Sleep'",connection))
            if(Convert.ToInt32(await q.ExecuteScalarAsync())!=0)throw new InvalidOperationException("Coordinate active source writers before migration.");
        var assembly=c.GetService<IMigrationsAssembly>();var migration=assembly.CreateMigration(assembly.Migrations[Migration],c.Database.ProviderName!);
        if(migration.UpOperations.Any(o=>o switch{CreateTableOperation t=>t.Name!="RankSeasonLifecycleAudits",CreateIndexOperation i=>i.Table!="RankSeasonLifecycleAudits",SqlOperation s=>!s.Sql.TrimStart().StartsWith("CREATE TRIGGER TR_LifecycleAudit_",StringComparison.Ordinal),_=>true}))throw new InvalidOperationException("Migration escaped lifecycle audit ownership.");
        var sql=c.GetService<IMigrator>().GenerateScript(before.Migrations[^1],Migration);await File.WriteAllTextAsync(Path.Combine(folder,"reviewed-phase8-migration.sql"),sql);
        await SupplementalSchema.Backup(cs,folder);var dump=Path.Combine(folder,"sporthub-before.sql");
        var cutoff=await TargetEvidence.Read(cs,false);if(!TargetEvidence.SameContent(before,cutoff)||before.SchemaHash!=cutoff.SchemaHash)throw new InvalidOperationException("Source changed during backup.");
        await c.GetService<IMigrator>().MigrateAsync(Migration);await Verify(cs,folder);var after=await TargetEvidence.Read(cs,false);
        if(before.Rows.Where(p=>p.Key!="__efmigrationshistory").Any(p=>after.ContentHashes[p.Key]!=before.ContentHashes[p.Key]) || after.Rows["rankseasonlifecycleaudits"]!=0)throw new InvalidOperationException("Migration changed pre-existing business content.");
        await File.WriteAllTextAsync(Path.Combine(folder,"migration-verified.json"),JsonSerializer.Serialize(new{Migration,Before=before,After=after,BackupBytes=new FileInfo(dump).Length,BackupSha256=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(dump))),MigrationSha256=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql))),CloneAccessed=false},FixtureRegistry.Json));
        Console.WriteLine("PASS Source-only lifecycle audit migration; existing content retained; clone not accessed.");
    }
    public static async Task Verify(string cs,string folder)
    {
        await Preflight(cs,folder);var state=await TargetEvidence.Read(cs,false);
        var phase11=state.Migrations.Length==17 && state.Migrations[^1]=="20261117102249_AddRankSeasonFinalizationAudit" && state.Rows.ContainsKey("rankseasonfinalizationaudits");
        if(!(state.Migrations.Length==16 && state.Migrations[^1]==Migration || phase11)||state.Rows.Count!=(phase11?34:33))throw new InvalidOperationException("Phase 8 migration inventory mismatch.");
        await using var c=Phase7Schema.Context(cs);await c.Database.OpenConnectionAsync();var connection=(MySqlConnection)c.Database.GetDbConnection();
        foreach(var query in new[]{"SELECT COUNT(*) FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME='rankseasonlifecycleaudits' AND DELETE_RULE='RESTRICT'","SELECT COUNT(*) FROM information_schema.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA=DATABASE() AND TABLE_NAME='rankseasonlifecycleaudits' AND CONSTRAINT_TYPE='CHECK'"})
        {await using var q=new MySqlCommand(query,connection);if(Convert.ToInt32(await q.ExecuteScalarAsync())!=2)throw new InvalidOperationException("Lifecycle audit FK/CHECKs differ.");}
        var assembly=c.GetService<IMigrationsAssembly>();var migration=assembly.CreateMigration(assembly.Migrations[Migration],c.Database.ProviderName!);
        foreach(var op in migration.UpOperations.OfType<SqlOperation>())
        {
            var match=Regex.Match(op.Sql.Trim(),@"^CREATE TRIGGER (\w+) BEFORE (UPDATE|INSERT) ON (\w+) FOR EACH ROW\s+(BEGIN[\s\S]+END)$");
            await using var q=new MySqlCommand("SELECT ACTION_STATEMENT FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() AND TRIGGER_NAME=@name AND EVENT_OBJECT_TABLE=@table AND EVENT_MANIPULATION=@event",connection);
            q.Parameters.AddWithValue("@name",match.Groups[1].Value);q.Parameters.AddWithValue("@table",match.Groups[3].Value);q.Parameters.AddWithValue("@event",match.Groups[2].Value);
            var actual=Convert.ToString(await q.ExecuteScalarAsync());if(actual is null || Regex.Replace(actual,@"\s+"," ").Trim()!=Regex.Replace(match.Groups[4].Value,@"\s+"," ").Trim())throw new InvalidOperationException("Lifecycle protective trigger differs.");
        }
    }
}
