using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Domain.Ranking;
using SportHub.API.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SportHub.API.DTOs.Rank;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase4.Verify;
using SportHub.API.Enums;

namespace SportHub.RankSeasons.Phase11.Verify;
internal sealed partial class Phase11Suite
{
    private async Task Phase13Benchmark()
    {
        var results=new List<object>();var comparisons=new List<object>();var finalizations=new List<object>();var concurrentSamples=new List<object>();
        foreach(var additional in new[]{0,200,500})
        foreach(var activity in new[]{"empty","pending","normal1","normal7"})
        {
            var settled=activity.StartsWith("normal",StringComparison.Ordinal);
            TournamentFixture f;
            if(activity=="empty")
            {
                var g=await journal.Parents.CreateAsync("p13empty"+additional,Enumerable.Repeat(600,14+additional).ToArray(),cs,Path.Combine(folder,"parents.json"),initialStatus:RankSeasonStatus.CLOSING,zeroCounters:true);
                await Grant(g.UserIds[0],SportHub.API.Helpers.Permissions.ManageRankSeasons);await Grant(g.UserIds[0],SportHub.API.Helpers.Permissions.FinalizeRankSeasons);
                f=new(g,0,g.UserIds[0],[],[],[],[],0);
            }
            else f=await Create("p13_"+additional+"_"+activity,additional:additional,settled:settled,close:activity!="normal7");
            if(activity=="normal7")
            {
                await using var c=Context();var store=new MatchIntegrationRepository(c);var rounds=await new TournamentBracketStore(c).GetBracketAsync(f.Tournament);
                foreach(var round in rounds.OrderBy(r=>r.RoundNumber))
                foreach(var m in (await new TournamentBracketStore(c).GetBracketAsync(f.Tournament)).Single(r=>r.RoundNumber==round.RoundNumber).Matches)
                {
                    if(m.Id==f.Match)continue;
                    var record=(await store.FindAsync(m.Id,false))!;var roster=await store.RosterAsync(record,default);
                    var selected=roster.GroupBy(r=>r.TournamentTeamId).Select(r=>r.First().UserId).ToArray();
                    Check((await Matches(c).StartAsync(m.Id,selected,f.Actor)).Success,"NORMAL matrix start failed.");
                    Check((await Matches(c).RecordResultAsync(m.Id,new(2,0),f.Actor)).Success,"NORMAL matrix result failed.");
                }
                await using var closing=Context();await new RankSeasonRepository(closing).TransitionAsync(f.Group.SeasonId,RankSeasonStatus.CLOSING,(await Ended(f.Group.SeasonId)).GetUtcNow().UtcDateTime);
            }
            var clock=await Ended(f.Group.SeasonId);
            await using(var c=Context())
            {
                await using var tx=await ReadOnlyInspectionTransaction.BeginAsync(c,default);
                var season=await c.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==f.Group.SeasonId);
                var inspector=Inspector(c,clock);
                var reference=await inspector.CaptureAsync(season,1,20,default,reference:true);
                var batch=await inspector.CaptureAsync(season,1,20,default);
                Check(reference==batch || JsonSerializer.Serialize(reference with{CapturedAtUtc=batch.CapturedAtUtc})==JsonSerializer.Serialize(batch),"Reference/batch preview or fingerprint changed.");
                var ids=(journal.Rows.GetValueOrDefault("matches")??[]).ToArray();
                var old=await new MatchIntegrationRepository(c).EvidenceAsync(ids,default,reference:true);
                var fresh=await new MatchIntegrationRepository(c).EvidenceAsync(ids,default);
                Check(JsonSerializer.Serialize(old)==JsonSerializer.Serialize(fresh),"Batch changed Match/history/roster identity or ordering.");
                foreach(var legacy in new[]{true,false})
                for(var sample=0;sample<3;sample++)
                {
                    async Task<long> Questions(){await using var q=new MatchIntegrationRepository(c).Command("SHOW SESSION STATUS LIKE 'Questions'");await using var r=await q.ExecuteReaderAsync();await r.ReadAsync();return long.Parse(r.GetString(1));}
                    var count=await Questions();var bytes=GC.GetTotalAllocatedBytes(true);var watch=Stopwatch.StartNew();
                    var p=await inspector.CaptureAsync(season,1,20,default,reference:legacy);watch.Stop();
                    Check(p.EvidenceFingerprint==batch.EvidenceFingerprint,"Repeated reference/batch fingerprint drift.");
                    comparisons.Add(new{Players=p.PlayerCount,Activity=activity,ReferenceLoader=legacy,Sample=sample,LatencyMs=watch.Elapsed.TotalMilliseconds,Queries=await Questions()-count-1,ProcessAllocatedBytes=GC.GetTotalAllocatedBytes(true)-bytes});
                }
            }
            foreach(var size in new[]{1,20,100})
            for(var sample=0;sample<3;sample++)
            {
                var ef=new EvidenceCommandMetrics();await using var c=Context(ef);await c.Database.OpenConnectionAsync();var store=new MatchIntegrationRepository(c);
                async Task<long> Questions(){await using var q=store.Command("SHOW SESSION STATUS LIKE 'Questions'");await using var r=await q.ExecuteReaderAsync();await r.ReadAsync();return long.Parse(r.GetString(1));}
                async Task<Dictionary<string,long>> Reads(){await using var q=store.Command("SHOW SESSION STATUS LIKE 'Handler_read%'");await using var r=await q.ExecuteReaderAsync();var data=new Dictionary<string,long>();while(await r.ReadAsync())data[r.GetString(0)]=long.Parse(r.GetString(1));return data;}
                var readsBefore=await Reads();
                var start=await Questions();var allocated=GC.GetTotalAllocatedBytes(true);var watch=Stopwatch.StartNew();var p=await Inspector(c,clock).PreviewAsync(f.Group.SeasonId,f.Actor,1,size);watch.Stop();
                var queries=await Questions()-start-1;var readsAfter=await Reads();
                results.Add(new{Players=p.PlayerCount,Activity=activity,BoundMatches=p.CompletedMatchCount+p.PendingMatchCount,Size=size,Sample=sample,LatencyMs=watch.Elapsed.TotalMilliseconds,Queries=queries,ProcessAllocatedBytes=GC.GetTotalAllocatedBytes(true)-allocated,PayloadBytes=JsonSerializer.SerializeToUtf8Bytes(p).Length,EfCommands=ef.Commands,HandlerReadDelta=readsAfter.ToDictionary(pair=>pair.Key,pair=>pair.Value-readsBefore[pair.Key])});
            }
            var preview=await Preview(f);
            await using(var c=Context())
            {
                await c.Database.OpenConnectionAsync();var plans=new List<object>();
                foreach(var sql in new[]{"SELECT id FROM matches WHERE rank_season_id=@id ORDER BY result_sequence,id","SELECT id,user_id FROM match_participants WHERE match_id=@id ORDER BY user_id","SELECT id,user_id,match_id FROM match_participants WHERE match_id IN (@id,@other) ORDER BY match_id,user_id"})
                {await using var q=new MatchIntegrationRepository(c).Command("EXPLAIN "+sql,("@id",sql.Contains("match_participants")?f.Match:f.Group.SeasonId),("@other",journal.Rows.GetValueOrDefault("matches")?.FirstOrDefault(id=>id!=f.Match)??0));
                 await using var r=await q.ExecuteReaderAsync();while(await r.ReadAsync())plans.Add(new{SqlFingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sql))),Key=r.IsDBNull(r.GetOrdinal("key"))?null:r.GetString(r.GetOrdinal("key")),Access=r.GetString(r.GetOrdinal("type")),Rows=r.GetValue(r.GetOrdinal("rows")),Extra=r.IsDBNull(r.GetOrdinal("Extra"))?null:r.GetString(r.GetOrdinal("Extra"))});}
                await File.WriteAllTextAsync(Path.Combine(folder,$"phase13-explain-{additional}-{activity}.json"),JsonSerializer.Serialize(plans,FixtureRegistry.Json));
            }
            var concurrent=await Task.WhenAll(Enumerable.Range(0,4).Select(async sample=>{
                await using var c=Context();var timer=Stopwatch.StartNew();var p=await Inspector(c,clock).PreviewAsync(f.Group.SeasonId,f.Actor,1,20);timer.Stop();
                return new{Players=p.PlayerCount,Activity=activity,Sample=sample,LatencyMs=timer.Elapsed.TotalMilliseconds,p.EvidenceFingerprint,p.CandidateGatePassed};}));
            Check(concurrent.All(p=>p.EvidenceFingerprint==preview.EvidenceFingerprint&&p.CandidateGatePassed==preview.CandidateGatePassed),"Concurrent population preview mixed evidence.");
            concurrentSamples.AddRange(concurrent);
            var finalTimer=Stopwatch.StartNew();var outcome=await Finalize(f,preview);finalTimer.Stop();
            finalizations.Add(new{Players=preview.PlayerCount,Activity=activity,LatencyMs=finalTimer.Elapsed.TotalMilliseconds,Outcome=outcome.Outcome.ToString(),outcome.SnapshotCount,
                SnapshotsPerSecond=outcome.SnapshotCount/finalTimer.Elapsed.TotalSeconds});
            if(settled)Check(outcome.Outcome==SeasonFinalizeOutcome.Finalized,"Population matrix finalize failed.");
            else Check(!preview.CandidateGatePassed&&outcome.Outcome==SeasonFinalizeOutcome.MatchCompletionBlocked,"Empty/pending population incorrectly finalized.");
        }
        await File.WriteAllTextAsync(Path.Combine(folder,"phase13-population.json"),JsonSerializer.Serialize(new{Status="MEASURED_PARTIAL",ProductionPerformancePass=false,Results=results,SameSnapshotComparisons=comparisons,Concurrent=concurrentSamples,Finalizations=finalizations},FixtureRegistry.Json));
    }
}

internal sealed class EvidenceCommandMetrics:DbCommandInterceptor
{
    public List<object> Commands{get;}=[];
    public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command,CommandExecutedEventData data,DbDataReader result,CancellationToken token=default)
    {Commands.Add(new{Fingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Regex.Replace(command.CommandText,@"\s+"," ")))),ElapsedMs=data.Duration.TotalMilliseconds});return ValueTask.FromResult(result);}
}
