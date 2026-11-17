using System.Text.Json;
using SportHub.API.Data;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase7.Verify;
using SportHub.RankSeasons.Phase11.Verify;
using Microsoft.EntityFrameworkCore;

var root=Path.Combine(Directory.GetCurrentDirectory(),".local-database","rank-seasons-phase11");Directory.CreateDirectory(root);
var folder=Path.Combine(root,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"_"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
var failures=new List<string>();
try
{
    await using var configured=new AppDbContextFactory().CreateDbContext([]);var cs=configured.Database.GetConnectionString()!;TargetEvidence.Guard(cs,false);
    var before=await TargetEvidence.Read(cs,false);await File.WriteAllTextAsync(Path.Combine(folder,"before.json"),JsonSerializer.Serialize(before,FixtureRegistry.Json));
    var mode=args.Length==0?"--inspect":args[0];
    if(mode=="--prepare-schema" && args.Length==1)await Phase11Schema.Prepare(cs,folder);
    else if(mode=="--inspect" && args.Length<=1){await Phase11Schema.Preflight(cs,folder);Console.WriteLine($"Source sporthub only: {before.Migrations.Length} migrations, {before.Rows.Count} tables. No mutation.");}
    else if(mode=="--verify" && args.Length==1)await Phase11Runner.Run(cs,folder);
    else if(mode=="--benchmark-phase12" && args.Length==1)await Phase11Runner.Run(cs,folder,benchmarkOnly:true);
    else if(mode=="--verify-phase13" && args.Length==1)await Phase11Runner.Run(cs,folder,phase13Only:true);
    else if(mode=="--recover" && args.Length==2)
    {
        await Phase11Schema.Verify(cs,folder);var path=Path.GetFullPath(args[1]);
        if(!path.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||Path.GetFileName(path)!="fixtures.json")throw new InvalidOperationException("Only a Phase 11 workspace registry may be recovered.");
        var journal=JsonSerializer.Deserialize<MatchFixtures>(await File.ReadAllTextAsync(path),FixtureRegistry.Json)??throw new InvalidOperationException("Invalid registry.");
        var parents=FixtureRegistry.Read(Path.Combine(Path.GetDirectoryName(path)!,"parents.json"));
        if(parents.Database!="sporthub"||!parents.Prefix.StartsWith("rs_p11_",StringComparison.Ordinal)||parents.Prefix!=journal.Parents.Prefix)throw new InvalidOperationException("Exact Phase 11 ownership mismatch.");
        journal.Parents=parents;await journal.CleanupAsync(cs,Path.GetDirectoryName(path)!);
    }
    else throw new InvalidOperationException("Use --inspect, --prepare-schema, --verify or --recover <exact registry>. No clone, promotion or legacy apply mode.");
    await File.WriteAllTextAsync(Path.Combine(folder,"after.json"),JsonSerializer.Serialize(await TargetEvidence.Read(cs,false),FixtureRegistry.Json));
}
catch(Exception e){var message=e switch {MySql.Data.MySqlClient.MySqlException m=>"MySQL "+m.Number,DbUpdateException {InnerException:MySql.Data.MySqlClient.MySqlException m}=>"DbUpdate/MySQL "+m.Number,_=>e.GetType().Name+": "+e.Message};failures.Add(message);Console.Error.WriteLine("FAIL "+message);}
await File.WriteAllTextAsync(Path.Combine(folder,"run-result.json"),JsonSerializer.Serialize(new{Failures=failures,ProductionFinalizeEnabled=false,SchedulerEnabled=false,RealLegacyRehearsalVerified=false,CloneAccessed=false},FixtureRegistry.Json));
Console.WriteLine("Evidence: "+folder);return failures.Count==0?0:1;
