using System.Diagnostics;
using System.Text.Json;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SportHub.API.Data;
using SportHub.API.DTOs.Rank;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.RankSeasons.Phase2.Verify;

namespace SportHub.RankSeasons.Phase11.Verify;

internal sealed partial class Phase11Suite
{
    private async Task Phase12Benchmark()
    {
        var samples=new List<object>();var cardinalities=new List<object>();
        async Task<long> Questions(AppDbContext c)
        {
            await using var q=new MatchIntegrationRepository(c).Command("SHOW SESSION STATUS LIKE 'Questions'");
            await using var r=await q.ExecuteReaderAsync();await r.ReadAsync();return long.Parse(r.GetString(1));
        }
        async Task Measure(string operation,int sport,int matches,Func<AppDbContext,Task> run)
        {
            await using var c=Context();await c.Database.OpenConnectionAsync();var queries=await Questions(c);
            var bytes=GC.GetTotalAllocatedBytes(true);var watch=Stopwatch.StartNew();await run(c);watch.Stop();
            samples.Add(new{Operation=operation,Sport=sport,BoundMatches=matches,LatencyMs=watch.Elapsed.TotalMilliseconds,
                ProcessAllocatedBytes=GC.GetTotalAllocatedBytes(true)-bytes,SessionQueries=await Questions(c)-queries-1});
        }
        async Task<Dictionary<string,long>> Locks()
        {
            await using var c=Context();await c.Database.OpenConnectionAsync();await using var q=new MatchIntegrationRepository(c).Command("SHOW GLOBAL STATUS LIKE 'Innodb_row_lock%'");
            await using var r=await q.ExecuteReaderAsync();var values=new Dictionary<string,long>();while(await r.ReadAsync())values[r.GetString(0)]=long.Parse(r.GetString(1));return values;
        }
        var locksBefore=await Locks();
        foreach(var index in Enumerable.Range(0,3))
        {
            var f=await Create("p12load"+index,additional:index*20,close:false);
            var matches=1;
            if(index>0)
            {
                await using var c=Context();var rounds=await new TournamentBracketStore(c).GetBracketAsync(f.Tournament);
                foreach(var round in rounds.OrderBy(r=>r.RoundNumber))
                foreach(var m in (await new TournamentBracketStore(c).GetBracketAsync(f.Tournament)).Single(r=>r.RoundNumber==round.RoundNumber).Matches)
                {
                    if(m.Id==f.Match)continue;
                    var store=new MatchIntegrationRepository(c);var record=(await store.FindAsync(m.Id,false))!;
                    if(round.RoundNumber==1&&matches==1)
                    {Check((await Matches(c).RecordResultAsync(m.Id,new(Kind:"WALKOVER",ForfeitingTeamId:m.Team2Id,Reason:"Owned Phase12 withdrawal"),f.Actor)).Success,"Benchmark walkover failed.");continue;}
                    var roster=await store.RosterAsync(record,default);var selected=roster.GroupBy(r=>r.TournamentTeamId).Select(r=>r.First().UserId).ToArray();
                    Check((await Matches(c).StartAsync(m.Id,selected,f.Actor)).Success,"Benchmark start failed.");
                    var result=round.RoundNumber==2?new MatchResultCommand(Kind:"FORFEIT",ForfeitingTeamId:m.Team2Id,Reason:"Owned Phase12 forfeit"):
                        new MatchResultCommand(1,1,TieBreakWinnerTeamId:m.Team1Id,TieBreakType:"SHOOTOUT");
                    if(round.RoundNumber==3)
                    {
                        await using(var close=Context())await new RankSeasonRepository(close).TransitionAsync(f.Group.SeasonId,RankSeasonStatus.CLOSING,(await Ended(f.Group.SeasonId)).GetUtcNow().UtcDateTime);
                        var pending=await Preview(f);Check(!pending.CandidateGatePassed,"Pending benchmark ready.");
                        var pause=new PreviewReadPause();await using var reading=Context(pause);
                        var snapshot=Inspector(reading,await Ended(f.Group.SeasonId)).PreviewAsync(f.Group.SeasonId,f.Actor,1,20);
                        await pause.Reached.Task.WaitAsync(TimeSpan.FromSeconds(20));
                        try{Check((await Matches(c).RecordResultAsync(m.Id,result,f.Actor)).Success,"Concurrent result failed.");}
                        finally{pause.Release.TrySetResult();}
                        Check(!(await snapshot).CandidateGatePassed,"Read-only snapshot mixed evidence from a later commit.");
                        Check((await Preview(f)).EvidenceFingerprint!=pending.EvidenceFingerprint,"Result did not refresh evidence.");
                    }
                    else Check((await Matches(c).RecordResultAsync(m.Id,result,f.Actor)).Success,"Benchmark result failed.");
                    matches++;
                }
            }
            else {await using var c=Context();await new RankSeasonRepository(c).TransitionAsync(f.Group.SeasonId,RankSeasonStatus.CLOSING,(await Ended(f.Group.SeasonId)).GetUtcNow().UtcDateTime);}
            var preview=await Preview(f);Check(preview.CandidateGatePassed,"Representative evidence rejected.");
            var clock=await Ended(f.Group.SeasonId);
            foreach(var size in new[]{1,20,100})await Measure("preview-size-"+size,f.Group.SportId,matches,async c=>{
                var p=await Inspector(c,clock).PreviewAsync(f.Group.SeasonId,f.Actor,1,size);Check(p.EvidenceFingerprint==preview.EvidenceFingerprint,"Page size changed evidence.");});
            await Task.WhenAll(Enumerable.Range(0,4).Select(_=>Measure("concurrent-preview",f.Group.SportId,matches,async c=>{Check((await Inspector(c,clock).PreviewAsync(f.Group.SeasonId,f.Actor,1,20)).CandidateGatePassed,"Concurrent preview inconsistent.");})));
            await Measure("controlled-finalize",f.Group.SportId,matches,async c=>Check((await Engine(c,clock).FinalizeControlledAsync(f.Group.SeasonId,Command(f,preview))).SnapshotCount==preview.PlayerCount,"Benchmark finalize incomplete."));
            await using(var c=Context())
            {await c.Database.OpenConnectionAsync();await using var q=new MatchIntegrationRepository(c).Command("SELECT COUNT(*) FROM match_participants WHERE match_id IN (SELECT id FROM matches WHERE tournament_id=@t)",("@t",f.Tournament));
             cardinalities.Add(new{Sport=f.Group.SportId,Seasons=1,Players=preview.PlayerCount,BoundMatches=matches,TotalTournamentMatches=7,Receipts=Convert.ToInt32(await q.ExecuteScalarAsync())});}
        }
        await File.WriteAllTextAsync(Path.Combine(folder,"phase12-performance.json"),JsonSerializer.Serialize(new{Status="MEASURED_PARTIAL",ProductionPerformancePass=false,
            Cardinalities=cardinalities,Samples=samples,GlobalLockCountersBefore=locksBefore,GlobalLockCountersAfter=await Locks(),
            Limits="Session Questions includes EF and raw ADO; process allocations include concurrent work; global lock counters may include unrelated sessions. Small local samples, no approved SLO. Failures/deadlocks/timeouts fail this case. No validation bypass or index changes."},FixtureRegistry.Json));
    }
}

internal sealed class PreviewReadPause:DbCommandInterceptor
{
    public TaskCompletionSource Reached{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command,CommandExecutedEventData data,DbDataReader result,CancellationToken token=default)
    {
        if(data.Context?.Database.CurrentTransaction is not null && command.CommandText.Contains("FROM `RankSeasons`",StringComparison.Ordinal))
        {Reached.TrySetResult();await Release.Task.WaitAsync(TimeSpan.FromSeconds(30),token);}
        return result;
    }
}
