using System.Text.Json;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase7.Verify;

namespace SportHub.RankSeasons.Phase8.Verify;

internal static class Phase8Runner
{
    public static async Task Run(string cs,string folder)
    {
        await Phase8Schema.Verify(cs,folder);var before=await TargetEvidence.Read(cs,false);
        var journal=new MatchFixtures{Parents=new(){Prefix="rs_p8_"+Guid.NewGuid().ToString("N"),Database="sporthub"}};journal.Save(folder);
        var cases=new List<object>();var failures=new List<string>();var suite=new Phase8Suite(cs,folder,journal);
        try
        {
            foreach(var (name,test) in suite.Cases())
            {
                var count=suite.Assertions;
                try{await test();cases.Add(new{Name=name,Passed=true,Assertions=suite.Assertions-count});Console.WriteLine("PASS "+name+" assertions="+(suite.Assertions-count));}
                catch(Exception e){var safe=e is MySql.Data.MySqlClient.MySqlException m?"MySQL "+m.Number:e is Microsoft.EntityFrameworkCore.DbUpdateException {InnerException:MySql.Data.MySqlClient.MySqlException d}?"DbUpdate/MySQL "+d.Number:e.GetType().Name+": "+e.Message;failures.Add(name+": "+safe);cases.Add(new{Name=name,Passed=false,Failure=safe,Trace=e.StackTrace});Console.Error.WriteLine("FAIL "+name+": "+safe);}
            }
        }
        finally
        {
            try{await journal.CleanupAsync(cs,folder);}catch(Exception e){failures.Add("Cleanup: "+e.GetType().Name+" "+e.Message);}
            var after=await TargetEvidence.Read(cs,false);if(!TargetEvidence.SameContent(before,after)||before.SchemaHash!=after.SchemaHash)failures.Add("Content/schema differs after cleanup.");
            await File.WriteAllTextAsync(Path.Combine(folder,"results.json"),JsonSerializer.Serialize(new{Database="sporthub",Prefix=journal.Parents.Prefix,Cases=cases,Assertions=suite.Assertions,Failures=failures,Before=before,After=after,FixturesCleaned=journal.Cleaned,SchedulerEnabledByDefault=false,ProductionFinalizeEnabled=false,CloneAccessed=false},FixtureRegistry.Json));
        }
        if(failures.Count>0)throw new InvalidOperationException("Phase 8 verification failed; inspect results and exact registry.");
    }
}
