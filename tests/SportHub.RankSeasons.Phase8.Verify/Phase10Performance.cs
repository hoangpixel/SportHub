using System.Data.Common;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase7.Verify;

namespace SportHub.RankSeasons.Phase8.Verify;

// Read workload only; setup/teardown reuse the exact-ID fixture journal and executable-only gate.
internal static class Phase10Performance
{
    private sealed class Queries : DbCommandInterceptor
    {
        public List<(string Sql, (string,object?)[] Parameters)> Commands {get;}=[];
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,CommandEventData data,InterceptionResult<DbDataReader> result,CancellationToken token=default)
        { Commands.Add((command.CommandText,command.Parameters.Cast<DbParameter>().Select(p=>(p.ParameterName,(object?)p.Value)).ToArray()));return ValueTask.FromResult(result); }
    }
    public static async Task Run(string cs,string folder)
    {
        await Phase8Schema.Verify(cs,folder);var before=await TargetEvidence.Read(cs,false);
        if(before.Rows.Any(p=>p.Key!="__efmigrationshistory" && p.Value!=0))throw new InvalidOperationException("Global benchmark requires observed empty development source; no real workload may be mixed with fixtures.");
        var journal=new MatchFixtures{Parents=new(){Prefix="rs_p8_"+Guid.NewGuid().ToString("N"),Database="sporthub"}};journal.Save(folder);
        var suite=new Phase8Suite(cs,folder,journal);var failures=new List<string>();var measurements=new List<object>();IReadOnlyList<object> http=[];
        try
        {
            const int players=512;
            var g=await journal.Parents.CreateAsync("p10_perf",Enumerable.Repeat(600,players).ToArray(),cs,Path.Combine(folder,"parents.json"),initialStatus:RankSeasonStatus.ACTIVE,zeroCounters:true);
            var currentId=g.SeasonId;
            for(var i=0;i<6;i++)
            {
                var old=await suite.Season(currentId);
                await using(var c=suite.Context())await new RankSeasonRepository(c).TransitionAsync(currentId,RankSeasonStatus.CLOSING,old.EndAt);
                await using(var c=suite.Context())
                    if((await new RankSeasonFinalizeService(c,new FixtureMatchCompletionGate(journal.Parents,c),new TestClock(old.EndAt)).FinalizeAsync(currentId)).Outcome!=SportHub.API.DTOs.Rank.SeasonFinalizeOutcome.Finalized)throw new InvalidOperationException("Owned fixture snapshot setup failed.");
                await using(var c=suite.Context())
                {
                    var next=await new RankSeasonRepository(c).CreateAsync(new RankSeason(g.SportId,i+2,journal.Parents.Prefix+"_p10_S"+(i+2),old.EndAt,old.EndAt.AddDays(30),DateTime.UtcNow));
                    currentId=next.Id;
                }
                await using(var c=suite.Context())await new SeasonEnrollmentService(c,new TestClock(old.EndAt)).ActivateAsync(currentId);
            }
            var workloads=new (string Name,Func<AppDbContext,Task<object>> Read)[]{
                ("current_leaderboard_512",async c=>await new SeasonRankingReader(c).CurrentAsync(g.SportId,1,20,default)),
                ("closed_leaderboard_page4",async c=>await new SeasonRankingReader(c).LeaderboardAsync(g.SeasonId,4,20,default)),
                ("own_history_8_seasons",async c=>{
                    var history=await new SeasonRankingReader(c).MineAsync(g.UserIds[0],null,1,20,default);
                    if(history.Total!=8 || history.Items.Count(i=>i.Final is not null)!=6 || history.Items.Count(i=>i.Current is not null)!=2 || history.Items.Any(i=>i.Final is not null && (i.Final.UserId!=g.UserIds[0] || i.Final.Position!=1)))throw new InvalidOperationException("Batched own history changed snapshot identity/positions or lifecycle semantics.");
                    return history;
                }),
                ("admin_list",async c=>await new RankSeasonAdminReader(c,TimeProvider.System).ListAsync(g.SportId,null,null,1,20,default)),
                ("readiness_sport",async c=>(await new RankSeasonAdminReader(c,TimeProvider.System).ReadinessAsync(null,g.SportId,1,20,default))!),
                ("readiness_global",async c=>(await new RankSeasonAdminReader(c,TimeProvider.System).ReadinessAsync(null,null,1,20,default))!)
            };
            foreach(var (name,read) in workloads)
            {
                // Warm query translation/connection caches independently; no timing claim about cold production requests.
                await using(var warm=suite.Context())await read(warm);
                var samples=new List<object>();var explains=new List<object>();
                for(var repetition=0;repetition<5;repetition++)
                {
                    var query=new Queries();await using var c=suite.Context(query);await c.Database.OpenConnectionAsync();var connection=(MySqlConnection)c.Database.GetDbConnection();
                    async Task<long> Questions(){await using var q=new MySqlCommand("SHOW SESSION STATUS LIKE 'Questions'",connection);await using var r=await q.ExecuteReaderAsync();await r.ReadAsync();return Convert.ToInt64(r.GetValue(1));}
                    var startQuestions=await Questions();var allocated=GC.GetTotalAllocatedBytes(true);var watch=Stopwatch.StartNew();var result=await read(c);watch.Stop();allocated=GC.GetTotalAllocatedBytes(true)-allocated;
                    var totalStatements=await Questions()-startQuestions-1;var payload=JsonSerializer.SerializeToUtf8Bytes(result,new JsonSerializerOptions(JsonSerializerDefaults.Web));
                    samples.Add(new{Milliseconds=watch.Elapsed.TotalMilliseconds,AllocatedBytes=allocated,EfReaderCommands=query.Commands.Count,SessionStatementsIncludingTransactionControl=totalStatements,PayloadBytes=payload.Length,PayloadHash=Convert.ToHexString(SHA256.HashData(payload))});
                    if(repetition==0)
                    {
                        foreach(var captured in query.Commands.DistinctBy(q=>q.Sql))
                        {
                            if(!captured.Sql.TrimStart().StartsWith("SELECT",StringComparison.OrdinalIgnoreCase))continue;
                            await using var cmd=new MySqlCommand("EXPLAIN "+captured.Sql,connection);foreach(var (key,value) in captured.Parameters)cmd.Parameters.AddWithValue(key,value??DBNull.Value);
                            var rows=new List<Dictionary<string,string?>>();await using var r=await cmd.ExecuteReaderAsync();while(await r.ReadAsync())rows.Add(Enumerable.Range(0,r.FieldCount).ToDictionary(i=>r.GetName(i),i=>r.IsDBNull(i)?null:Convert.ToString(r.GetValue(i))));
                            explains.Add(new{Sql=captured.Sql,Plan=rows});
                        }
                    }
                }
                measurements.Add(new{Name=name,PlayersPerSport=players,Samples=samples,Explain=explains});Console.WriteLine("MEASURED "+name);
            }
            http=await Phase10HttpPerformance.Run(cs,suite,g.UserIds[0],g.SportId,g.SeasonId);
        }
        catch(Exception e){failures.Add(e.GetType().Name+": "+e.Message);throw;}
        finally
        {
            try{await journal.CleanupAsync(cs,folder);}catch(Exception e){failures.Add("Cleanup: "+e.GetType().Name);}
            var after=await TargetEvidence.Read(cs,false);if(!TargetEvidence.SameContent(before,after)||before.SchemaHash!=after.SchemaHash)failures.Add("Source content/schema changed after cleanup.");
            await File.WriteAllTextAsync(Path.Combine(folder,"performance.json"),JsonSerializer.Serialize(new{MeasuredAtUtc=DateTime.UtcNow,Database="sporthub",Synthetic=true,ColdHttpLatencyMeasured=false,WarmLoopbackHttpLatencyMeasured=http.Count>0,PerformanceBudgetApproved=false,Measurements=measurements,Http=http,Failures=failures,Before=before,After=after,FixturesCleaned=journal.Cleaned,CloneAccessed=false,SchedulerEnabledByDefault=false,ProductionFinalizeEnabled=false},FixtureRegistry.Json));
        }
        if(failures.Count>0)throw new InvalidOperationException("Performance evidence/cleanup failed; retain exact registry.");
    }
}
