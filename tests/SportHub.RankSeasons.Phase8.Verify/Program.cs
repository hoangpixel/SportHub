using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Services;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase6.Verify;
using SportHub.RankSeasons.Phase7.Verify;
using SportHub.RankSeasons.Phase8.Verify;

var root=Path.Combine(Directory.GetCurrentDirectory(),".local-database","rank-seasons-phase8");Directory.CreateDirectory(root);
var folder=Path.Combine(root,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"_"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);var failures=new List<string>();
try
{
    await using var configured=new AppDbContextFactory().CreateDbContext([]);var cs=configured.Database.GetConnectionString()!;TargetEvidence.Guard(cs,false);
    var before=await TargetEvidence.Read(cs,false);await File.WriteAllTextAsync(Path.Combine(folder,"before.json"),JsonSerializer.Serialize(before,FixtureRegistry.Json));
    var mode=args.Length==0?"--inspect":args[0];
    if(mode=="--migrate" && args.Length==1)await Phase8Schema.Migrate(cs,folder);
    else if(mode=="--verify" && args.Length==1)await Phase8Runner.Run(cs,folder);
    else if(mode=="--measure" && args.Length==1)await Phase10Performance.Run(cs,folder);
    else if(mode=="--recover" && args.Length==2)
    {
        await Phase8Schema.Verify(cs,folder);var path=Path.GetFullPath(args[1]);
        if(!path.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||Path.GetFileName(path)!="fixtures.json")throw new InvalidOperationException("Only Phase 8 workspace registry recovery is supported.");
        var fixture=JsonSerializer.Deserialize<MatchFixtures>(await File.ReadAllTextAsync(path),FixtureRegistry.Json)??throw new InvalidOperationException("Invalid registry.");
        var parents=FixtureRegistry.Read(Path.Combine(Path.GetDirectoryName(path)!,"parents.json"));
        if(parents.Database!="sporthub"||parents.Prefix!=fixture.Parents.Prefix||!parents.Prefix.StartsWith("rs_p8_",StringComparison.Ordinal))throw new InvalidOperationException("Source-only Phase 8 ownership mismatch.");
        fixture.Parents=parents;await fixture.CleanupAsync(cs,Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(Path.Combine(folder,"recovery.json"),JsonSerializer.Serialize(new{Registry=path,fixture.Cleaned,CloneAccessed=false},FixtureRegistry.Json));
    }
    else if(mode=="--inspect" && args.Length<=1)
    {
        await Phase8Schema.Preflight(cs,folder);
        if(before.Migrations.Length is 16 or 17){await Phase8Schema.Verify(cs,folder);await using var c=Phase7Schema.Context(cs);await DiagnosticArtifacts.SaveAsync(folder,await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync());}
        Console.WriteLine($"Source only: {before.Migrations.Length} migrations; {before.Rows.Count} tables; business rows={before.Rows.Where(p=>p.Key!="__efmigrationshistory").Sum(p=>p.Value)}. Scheduler disabled by default; no clone access.");
    }
    else throw new InvalidOperationException("Use --inspect (default), --migrate, --verify, --measure or --recover <registry>. No clone/finalize/VOID/backfill mode.");
    await File.WriteAllTextAsync(Path.Combine(folder,"after.json"),JsonSerializer.Serialize(await TargetEvidence.Read(cs,false),FixtureRegistry.Json));
}
catch(Exception e){var safe=e switch{MySql.Data.MySqlClient.MySqlException m=>"MySQL "+m.Number,DbUpdateException {InnerException:MySql.Data.MySqlClient.MySqlException m}=>"DbUpdate/MySQL "+m.Number,_=>e.GetType().Name+": "+e.Message};failures.Add(safe);Console.Error.WriteLine("FAIL "+safe);}
await File.WriteAllTextAsync(Path.Combine(folder,"run-result.json"),JsonSerializer.Serialize(new{Failures=failures,SchedulerEnabledByDefault=false,ProductionFinalizeEnabled=false,CloneAccessed=false},FixtureRegistry.Json));
Console.WriteLine("Evidence: "+folder);return failures.Count==0?0:1;
