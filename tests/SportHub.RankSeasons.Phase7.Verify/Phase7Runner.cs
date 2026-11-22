using System.Text.Json;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;

namespace SportHub.RankSeasons.Phase7.Verify;

internal static class Phase7Runner
{
    public static async Task Verify(string cs,bool clone,string folder)
    {
        TargetEvidence.Guard(cs,clone);Directory.CreateDirectory(folder);await Phase7Schema.Verify(cs,clone);
        var before=await TargetEvidence.Read(cs,clone);
        var journal=new MatchFixtures{Parents=new(){Prefix="rs_p7_"+Guid.NewGuid().ToString("N"),Database=clone?TargetEvidence.CloneDatabase:TargetEvidence.Source}};
        journal.Save(folder);var failures=new List<string>();var cases=new List<object>();var suite=new Phase7Suite(cs,folder,journal);
        try
        {
            foreach(var (name,test) in suite.Cases())
            {
                var count=suite.Assertions;
                try{await test();cases.Add(new{Name=name,Passed=true,Assertions=suite.Assertions-count});Console.WriteLine("PASS "+name+" assertions="+(suite.Assertions-count));}
                catch(Exception e){var safe=Safe(e);cases.Add(new{Name=name,Passed=false,Failure=safe});failures.Add(name+": "+safe);Console.Error.WriteLine("FAIL "+name+": "+safe);}
            }
        }
        finally
        {
            try{await journal.CleanupAsync(cs,folder);}catch(Exception e){failures.Add("Cleanup: "+Safe(e));}
            var after=await TargetEvidence.Read(cs,clone);
            if(!TargetEvidence.SameContent(before,after) || before.SchemaHash!=after.SchemaHash)failures.Add("Inventory/content/schema changed after fixture cleanup.");
            await File.WriteAllTextAsync(Path.Combine(folder,"results.json"),JsonSerializer.Serialize(new{Database=before.Database,Prefix=journal.Parents.Prefix,Cases=cases,Assertions=suite.Assertions,Failures=failures,
                Before=before,After=after,FixturesCleaned=journal.Cleaned,EmptySeasonPolicyApproved=true,ProductionFinalizeEnabled=false},FixtureRegistry.Json));
        }
        if(failures.Count>0)throw new InvalidOperationException("Phase 7 fixture failures: "+string.Join("; ",failures));
    }
    internal static string Safe(Exception e)=>e switch{MySql.Data.MySqlClient.MySqlException m=>"MySQL "+m.Number,
        Microsoft.EntityFrameworkCore.DbUpdateException {InnerException:MySql.Data.MySqlClient.MySqlException m}=>"DbUpdate/MySQL "+m.Number,
        _=>e.GetType().Name+": "+e.Message};
}
