using System.Text.Json;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase7.Verify;

namespace SportHub.RankSeasons.Phase11.Verify;

internal static class Phase11Runner
{
    public static async Task Run(string cs,string folder,bool benchmarkOnly=false,bool phase13Only=false)
    {
        await Phase11Schema.Verify(cs,folder);
        var before=await TargetEvidence.Read(cs,false);
        await using(var c=Phase7Schema.Context(cs))
        {
            var diagnostics=await new SportHub.API.Services.RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync();
            if(diagnostics.ProductionFinalizeEnabled||(before.Rows["sports"]==0&&diagnostics.DataReadiness!="NOT_ESTABLISHED_NO_DATA"))
                throw new InvalidOperationException("No-data diagnostics were promoted to ready.");
            await File.WriteAllTextAsync(Path.Combine(folder,"pre-fixture-diagnostics.json"),JsonSerializer.Serialize(diagnostics,FixtureRegistry.Json));
        }
        var journal=new MatchFixtures{Parents=new(){Prefix="rs_p11_"+Guid.NewGuid().ToString("N")}};
        journal.Save(folder);
        var suite=new Phase11Suite(cs,folder,journal);
        var results=new List<object>();var failures=new List<string>();
        try
        {
            foreach(var (name,run) in suite.Cases().Where(c=>(!benchmarkOnly||c.Item1.StartsWith("Phase 12 ",StringComparison.Ordinal))&&(!phase13Only||c.Item1.StartsWith("Phase 13 ",StringComparison.Ordinal))))
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                try{await run();results.Add(new{Name=name,Status="PASS",ElapsedMs=watch.ElapsedMilliseconds});Console.WriteLine("PASS "+name);}
                catch(Exception e){failures.Add(name+": "+e.GetType().Name+": "+e.Message);results.Add(new{Name=name,Status="FAIL",ElapsedMs=watch.ElapsedMilliseconds});Console.WriteLine("FAIL "+failures[^1]);}
            }
        }
        finally
        {
            await File.WriteAllTextAsync(Path.Combine(folder,"case-results.json"),JsonSerializer.Serialize(new{suite.Assertions,Results=results,Failures=failures},FixtureRegistry.Json));
            await journal.CleanupAsync(cs,folder);
            var after=await TargetEvidence.Read(cs,false);
            var clean=TargetEvidence.SameContent(before,after)&&before.SchemaCanonicalHash==after.SchemaCanonicalHash;
            await File.WriteAllTextAsync(Path.Combine(folder,"cleanup-comparison.json"),JsonSerializer.Serialize(new{Verified=clean,Before=before,After=after},FixtureRegistry.Json));
            if(!clean)throw new InvalidOperationException("Fixture cleanup changed pre-existing content or schema.");
            await using(var c=Phase7Schema.Context(cs))
            {
                var diagnostics=await new SportHub.API.Services.RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync();
                if(diagnostics.ProductionFinalizeEnabled||(after.Rows["sports"]==0&&diagnostics.DataReadiness!="NOT_ESTABLISHED_NO_DATA"))throw new InvalidOperationException("Cleanup diagnostics not fail-closed.");
                await File.WriteAllTextAsync(Path.Combine(folder,"post-cleanup-diagnostics.json"),JsonSerializer.Serialize(diagnostics,FixtureRegistry.Json));
            }
            Console.WriteLine("PASS exact-ID cleanup; all table content hashes and canonical schema unchanged.");
        }
        if(failures.Count>0)throw new InvalidOperationException(string.Join(" | ",failures));
    }
}
