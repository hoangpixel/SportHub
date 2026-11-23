using System.Text.Json;
using System.Text;
using System.Security.Cryptography;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase7.Verify;

namespace SportHub.RankSeasons.Phase11.Verify;

internal static partial class ApplicationE2E
{
    internal const string Database = "sporthub_rs_e2e";
    internal const string Phase143bDatabase = "sporthub_rs_e2e_phase143b";
    internal static async Task Plan(string source,string folder,bool phase143b=false)
    {
        TargetEvidence.Guard(source,false);
        var database=phase143b?Phase143bDatabase:Database;
        if(phase143b)await ProtectedSnapshot(source,folder,"protected-before.json");
        await using var connection=new MySqlConnection(source);await connection.OpenAsync();
        await using var exists=new MySqlCommand("SELECT COUNT(*) FROM information_schema.SCHEMATA WHERE SCHEMA_NAME=@name",connection);
        exists.Parameters.AddWithValue("@name",database);
        var present=Convert.ToInt32(await exists.ExecuteScalarAsync())!=0;
        await File.WriteAllTextAsync(Path.Combine(folder,"e2e-preflight.json"),JsonSerializer.Serialize(new{Host="localhost",Port=3306,Database=database,Exists=present,Created=false},FixtureRegistry.Json));
        if(present)throw new InvalidOperationException($"BLOCKED: {database} already exists; no reuse or overwrite authorized.");
        await using var context=new AppDbContextFactory().CreateDbContext([]);
        var migrations=context.Database.GetMigrations().ToArray();
        if(migrations.Length!=17)throw new InvalidOperationException("Expected exactly 17 compiled migrations.");
        await File.WriteAllTextAsync(Path.Combine(folder,"e2e-migrations.json"),JsonSerializer.Serialize(migrations,FixtureRegistry.Json));
        await File.WriteAllTextAsync(Path.Combine(folder,"e2e-reviewed-ef.sql"),context.GetService<IMigrator>().GenerateScript());
        foreach(var name in new[]{"V003__ranked_match_provenance.sql","V004__team_elo_registration.sql","V005__season_receipt_sequence.sql"})
            File.Copy(Path.Combine("docs","database","versions",name),Path.Combine(folder,name));
        Console.WriteLine("PASS isolated database absent; 17 compiled migrations and supplemental SQL exported for review. No writes.");
    }

    // Both protected databases are read-only. Persist hashes/counts, never application data or secrets.
    internal static async Task ProtectedSnapshot(string source,string folder,string file)
    {
        TargetEvidence.Guard(source,false);
        var snapshots=new List<object>();
        foreach(var database in new[]{"sporthub",Database})
        {
            var cs=new MySqlConnectionStringBuilder(source){Database=database}.ConnectionString;
            await using var c=new MySqlConnection(cs);await c.OpenAsync();
            var tables=new List<string>();
            await using(var q=new MySqlCommand("SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() ORDER BY TABLE_NAME",c))
            await using(var r=await q.ExecuteReaderAsync())while(await r.ReadAsync())tables.Add(r.GetString(0));
            await using(var q=new MySqlCommand("SET TRANSACTION READ ONLY",c))await q.ExecuteNonQueryAsync();
            await using var tx=await c.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
            var content=new SortedDictionary<string,object>();var schema=new StringBuilder();
            foreach(var table in tables)
            {
                var name="`"+table.Replace("`","``")+"`";
                await using(var q=new MySqlCommand("SHOW CREATE TABLE "+name,c,tx))
                await using(var r=await q.ExecuteReaderAsync()){await r.ReadAsync();schema.AppendLine(r.GetString(1));}
                var hashes=new List<string>();
                await using(var q=new MySqlCommand("SELECT * FROM "+name,c,tx))
                await using(var r=await q.ExecuteReaderAsync())while(await r.ReadAsync())
                {
                    var row=new StringBuilder();for(var i=0;i<r.FieldCount;i++)
                    {
                        var v=r.IsDBNull(i)?"<NULL>":r.GetValue(i) switch{byte[] b=>Convert.ToHexString(b),DateTime d=>d.ToString("O",CultureInfo.InvariantCulture),var x=>Convert.ToString(x,CultureInfo.InvariantCulture)??""};
                        row.Append(r.GetDataTypeName(i)).Append(':').Append(v.Length).Append(':').Append(v);
                    }
                    hashes.Add(Hash(row.ToString()));
                }
                hashes.Sort(StringComparer.Ordinal);content[table]=new{Count=hashes.Count,Hash=Hash(string.Join("\n",hashes))};
            }
            await using(var q=new MySqlCommand("SELECT TRIGGER_NAME,ACTION_TIMING,EVENT_MANIPULATION,EVENT_OBJECT_TABLE,ACTION_STATEMENT FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() ORDER BY TRIGGER_NAME",c,tx))
            await using(var r=await q.ExecuteReaderAsync())while(await r.ReadAsync())for(var i=0;i<r.FieldCount;i++)schema.AppendLine(r.GetString(i));
            await tx.RollbackAsync();snapshots.Add(new{Database=database,Content=content,SchemaHash=Hash(schema.ToString())});
        }
        await File.WriteAllTextAsync(Path.Combine(folder,file),JsonSerializer.Serialize(snapshots,FixtureRegistry.Json));
    }
    static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    internal static async Task Create(string source,string folder,string plan)
    {
        TargetEvidence.Guard(source,false);
        plan=Path.GetFullPath(plan);
        var root=Path.GetFullPath(Path.Combine(".local-database","rank-seasons-phase11"))+Path.DirectorySeparatorChar;
        if(!plan.StartsWith(root,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Plan must be workspace evidence.");
        using var manifest=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(plan,"e2e-preflight.json")));
        if(manifest.RootElement.GetProperty("Database").GetString()!=Phase143bDatabase||manifest.RootElement.GetProperty("Exists").GetBoolean())throw new InvalidOperationException("Invalid plan target.");
        await using var configured=new AppDbContextFactory().CreateDbContext([]);
        var ef=configured.GetService<IMigrator>().GenerateScript();
        if(ef!=await File.ReadAllTextAsync(Path.Combine(plan,"e2e-reviewed-ef.sql")))throw new InvalidOperationException("Reviewed SQL drift.");
        var versions=new[]{"V003__ranked_match_provenance.sql","V004__team_elo_registration.sql","V005__season_receipt_sequence.sql"};
        foreach(var v in versions)if(await File.ReadAllTextAsync(Path.Combine(plan,v))!=await File.ReadAllTextAsync(Path.Combine("docs","database","versions",v)))throw new InvalidOperationException("Supplemental SQL drift.");
        foreach(var sql in new[]{ef}.Concat(versions.Select(v=>File.ReadAllText(Path.Combine(plan,v)))))
            if(System.Text.RegularExpressions.Regex.IsMatch(sql,@"\b(DROP\s+(DATABASE|TABLE)|TRUNCATE|USE\s+`?sporthub)\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase))throw new InvalidOperationException("Forbidden destructive/target-changing SQL.");
        var cs=new MySqlConnectionStringBuilder(source){Database=Phase143bDatabase}.ConnectionString;
        await using var c=new MySqlConnection(source);await c.OpenAsync();
        await using(var q=new MySqlCommand("SELECT COUNT(*) FROM information_schema.SCHEMATA WHERE SCHEMA_NAME=@name",c))
        {q.Parameters.AddWithValue("@name",Phase143bDatabase);if(Convert.ToInt32(await q.ExecuteScalarAsync())!=0)throw new InvalidOperationException("BLOCKED: new target already exists.");}
        await File.WriteAllTextAsync(Path.Combine(folder,"creation-intent.json"),JsonSerializer.Serialize(new{Database=Phase143bDatabase,Plan=plan,SqlSha256=Hash(ef)},FixtureRegistry.Json));
        await using(var q=new MySqlCommand("CREATE DATABASE `sporthub_rs_e2e_phase143b` CHARACTER SET utf8mb4",c))await q.ExecuteNonQueryAsync();
        await File.WriteAllTextAsync(Path.Combine(folder,"created.json"),JsonSerializer.Serialize(new{Database=Phase143bDatabase,Created=true},FixtureRegistry.Json));
        try
        {
            await using var context=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs).Options);
            await context.Database.MigrateAsync();
            await using var target=new MySqlConnection(cs);await target.OpenAsync();
            foreach(var v in versions)foreach(var statement in SportHub.RankSeasons.Phase3.Verify.SupplementalSchema.Statements(await File.ReadAllTextAsync(Path.Combine(plan,v))))
            {await using var q=new MySqlCommand(statement,target);await q.ExecuteNonQueryAsync();}
            var applied=(await context.Database.GetAppliedMigrationsAsync()).ToArray();
            if(applied.Length!=17||context.Database.HasPendingModelChanges())throw new InvalidOperationException("Migration/model mismatch.");
            var expected=await SportHub.RankSeasons.Phase6.Verify.SchemaEvidence.FingerprintAsync(source,true);
            var actual=await SportHub.RankSeasons.Phase6.Verify.SchemaEvidence.FingerprintAsync(cs,true);
            await File.WriteAllTextAsync(Path.Combine(folder,"schema-result.json"),JsonSerializer.Serialize(new{Database=Phase143bDatabase,Migrations=applied,ExpectedSchema=expected,ActualSchema=actual,SchemaEqual=expected==actual},FixtureRegistry.Json));
            if(expected!=actual)throw new InvalidOperationException("Physical schema differs from source; do not start application.");
            Console.WriteLine("PASS created exact isolated target; 17 migrations + V003-V005; physical schema matches source.");
        }
        finally{await ProtectedSnapshot(source,folder,"protected-after.json");}
    }

    internal static async Task InspectOwned(string source,string folder,string creation)
    {
        TargetEvidence.Guard(source,false);
        creation=Path.GetFullPath(creation);
        if(!creation.StartsWith(Path.GetFullPath(".local-database/rank-seasons-phase11")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Owned registry required.");
        using var marker=JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(creation,"created.json")));
        if(marker.RootElement.GetProperty("Database").GetString()!=Phase143bDatabase||!marker.RootElement.GetProperty("Created").GetBoolean())throw new InvalidOperationException("Invalid creation marker.");
        var cs=new MySqlConnectionStringBuilder(source){Database=Phase143bDatabase}.ConnectionString;
        await using var context=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs).Options);
        var schema=await SportHub.RankSeasons.Phase6.Verify.SchemaEvidence.FingerprintAsync(cs,true);
        var expected=await SportHub.RankSeasons.Phase6.Verify.SchemaEvidence.FingerprintAsync(source,true);
        var migrations=(await context.Database.GetAppliedMigrationsAsync()).Count();
        var pending=context.Database.HasPendingModelChanges();
        await using var c=new MySqlConnection(cs);await c.OpenAsync();
        var tables=new List<string>();
        await using(var q=new MySqlCommand("SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() ORDER BY TABLE_NAME",c))
        await using(var r=await q.ExecuteReaderAsync())while(await r.ReadAsync())tables.Add(r.GetString(0));
        var rows=new SortedDictionary<string,long>();foreach(var table in tables)
        {await using var q=new MySqlCommand("SELECT COUNT(*) FROM `"+table.Replace("`","``")+"`",c);rows[table]=Convert.ToInt64(await q.ExecuteScalarAsync());}
        await File.WriteAllTextAsync(Path.Combine(folder,"isolated-final-inspect.json"),JsonSerializer.Serialize(new{Database=Phase143bDatabase,Rows=rows,Migrations=migrations,PendingModelChanges=pending,SchemaHash=schema,SchemaEqual=expected==schema},FixtureRegistry.Json));
        await ProtectedSnapshot(source,folder,"protected-after.json");
        if(migrations!=17||tables.Count!=34||pending||schema!=expected)throw new InvalidOperationException("Final isolated schema integrity mismatch.");
        Console.WriteLine("PASS final isolated inventory/model/schema; protected databases read only.");
    }
}
