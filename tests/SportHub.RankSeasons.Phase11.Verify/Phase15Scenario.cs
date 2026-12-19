using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Services;
using SportHub.RankSeasons.Phase2.Verify;

namespace SportHub.RankSeasons.Phase11.Verify;

internal static partial class ApplicationE2E
{
    private sealed class Phase15Environment:IHostEnvironment
    {
        public string EnvironmentName{get;set;}="Development";
        public string ApplicationName{get;set;}="OwnedPhase15";
        public string ContentRootPath{get;set;}=".";
        public IFileProvider ContentRootFileProvider{get;set;}=new NullFileProvider();
    }
    internal static async Task RunPhase15(string cs,string folder,string prefix,int season,int sport,int tournament,int actor,int role,string token,
        Func<string,string,string?,object?,int,Task<JsonElement>> send,
        Func<bool,int[],bool,int[],Task<string>> restart,Func<int,Task<string>> login,Func<string,Task> browser,Func<Task> journal,Action<bool,string> check,Func<string,int,Task> registerCreation,Func<int,string,Task> revokePermission,Func<string,string,object?,Task<string>> beginOperation,Func<string,object,Task> confirmOperation)
    {
        AppDbContext Context(params IInterceptor[] faults)=>new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs).AddInterceptors(faults).Options);
        Task Save(string name,object value)=>File.WriteAllTextAsync(Path.Combine(folder,name),JsonSerializer.Serialize(value,FixtureRegistry.Json));
        Task<JsonElement> Get(string path)=>send("GET",path,token,null,200);
        Task<JsonElement> Post(string path,object body,int status=200)=>send("POST",path,token,body,status);
        async Task Grant(bool enabled)
        {
            await using var c=Context();var permission=await c.Permissions.SingleAsync(p=>p.Name=="FINALIZE_RANK_SEASONS");
            if(enabled){var operation=await beginOperation("CONTROLLED_EF","rolepermissions",new{role,Permission="FINALIZE_RANK_SEASONS"});var grant=new SportHub.API.Entities.RolePermission{RoleId=role,PermissionId=permission.Id,CreatedAt=DateTime.UtcNow};c.RolePermissions.Add(grant);await c.SaveChangesAsync();await registerCreation("rolepermissions",grant.Id);await confirmOperation(operation,new{Table="RolePermissions",Id=grant.Id});}
            else await revokePermission(role,"FINALIZE_RANK_SEASONS");
            await journal();
        }
        static object Intent(JsonElement p)=>new{expectedVersion=p.GetProperty("version").GetInt32(),expectedEvidenceFingerprint=p.GetProperty("evidenceFingerprint").GetString(),confirmation="FINALIZE_SEASON_V1"};
        await browser("disabled");
        token=await restart(true,[season],false,[]);
        var preview=await Get($"rank-seasons/{season}/finalize-preview");var original=Intent(preview);
        check(preview.GetProperty("canFinalize").GetBoolean()&&preview.GetProperty("controlledFinalizeEnabled").GetBoolean(),"Real runtime advertises authorized controlled scope");
        await Post($"rank-seasons/{season}/finalize",new{expectedVersion=999,expectedEvidenceFingerprint=preview.GetProperty("evidenceFingerprint").GetString(),confirmation="FINALIZE_SEASON_V1"},409);
        await Post($"rank-seasons/{season}/finalize",new{expectedVersion=3,expectedEvidenceFingerprint=new string('0',64),confirmation="FINALIZE_SEASON_V1"},409);
        await Grant(false);await Post($"rank-seasons/{season}/finalize",original,403);await Grant(true);

        // Reuse existing engine fault interceptors in test assembly only, never a runtime HTTP switch.
        var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
            ["ConnectionStrings:DefaultConnection"]=cs,["RankSeasons:Finalization:Mode"]="ControlledE2E",["RankSeasons:Finalization:SeasonIds:0"]=season.ToString()}).Build();
        var policy=new RankSeasonRuntimePolicy(config,new Phase15Environment());
        await using var beforeContext=Context();var before=await beforeContext.UserSportRanks.AsNoTracking().Where(r=>r.SportId==sport).OrderBy(r=>r.UserId).ToListAsync();
        var watch=System.Diagnostics.Stopwatch.StartNew();var faults=new List<object>();
        foreach(var (name,interceptor) in new (string,IInterceptor)[]{("after-snapshots",new SaveFault("after-snapshots")),("after-reset",new SaveFault("after-reset")),("before-audit",new SaveFault("before-audit")),("before-commit",new CommitFault(false))})
        {
            await using var c=Context(interceptor);var matches=new RankedMatchService(c,new(c),new TeamEloPolicyV1(new EloRatingService()),TimeProvider.System);
            var candidate=new MatchEvidenceCompletionGate(c,new(c),matches);var inspector=new SeasonFinalizationInspector(c,candidate,TimeProvider.System,policy);
            var engine=new RankSeasonFinalizeService(c,new ControlledSeasonCompletionGate(c,policy,candidate),TimeProvider.System,inspector);
            var failed=false;
            try{await engine.FinalizeControlledAsync(season,new(actor,3,preview.GetProperty("evidenceFingerprint").GetString()!,"FINALIZE_SEASON_V1"));}catch(InjectedFault){failed=true;}
            await using var verify=Context();var current=await verify.UserSportRanks.AsNoTracking().Where(r=>r.SportId==sport).OrderBy(r=>r.UserId).ToListAsync();
            var restoredSeason=await verify.RankSeasons.SingleAsync(s=>s.Id==season);
            check(failed&&current.Select(r=>(r.RatingPoints,r.RankedMatches,r.Wins,r.Losses,r.Draws,r.UpdatedAt)).SequenceEqual(before.Select(r=>(r.RatingPoints,r.RankedMatches,r.Wins,r.Losses,r.Draws,r.UpdatedAt)))&&
                !await verify.UserSeasonRankResults.AnyAsync(r=>r.SeasonId==season)&&!await verify.RankSeasonFinalizationAudits.AnyAsync(r=>r.SeasonId==season)&&restoredSeason.Status==RankSeasonStatus.CLOSING&&restoredSeason.Version==3,"Rollback boundary "+name);
            faults.Add(new{Stage=name,Rollback=true});
        }
        await Save("phase15-rollback.json",faults);
        await browser("controlled-finalize");await journal();
        await using(var verify=Context())
        {
            var current=await verify.UserSportRanks.AsNoTracking().Where(r=>r.SportId==sport).ToDictionaryAsync(r=>r.UserId);
            var snapshots=await verify.UserSeasonRankResults.AsNoTracking().Where(r=>r.SeasonId==season).ToDictionaryAsync(r=>r.UserId);
            check(snapshots.Count==before.Count&&await verify.RankSeasonFinalizationAudits.CountAsync(a=>a.SeasonId==season)==1,"UI commit persists all snapshots and exactly one audit");
            foreach(var previous in before)
            {
                var next=current[previous.UserId];var snapshot=snapshots[previous.UserId];
                check(next.RatingPoints==(int)Math.Floor(previous.RatingPoints*0.5m)&&snapshot.FinalRating==previous.RatingPoints&&snapshot.NextSeasonInitialRating==next.RatingPoints,"50 percent floor reset "+previous.UserId);
                check((next.RankedMatches,next.Wins,next.Losses,next.Draws)==(previous.RankedMatches,previous.Wins,previous.Losses,previous.Draws),"Cumulative counters unchanged "+previous.UserId);
            }
            await Save("phase15-primary-finalization.json",new{Season=await verify.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==season),Snapshots=snapshots.Values,Audit=await verify.RankSeasonFinalizationAudits.AsNoTracking().SingleAsync(a=>a.SeasonId==season)});
        }
        await Post($"rank-seasons/{season}/finalize",original);
        token=await restart(true,[season],false,[]);await Post($"rank-seasons/{season}/finalize",original);
        var start=DateTime.UtcNow;var end=start.AddSeconds(45);
        var nextSeason=(await Post("rank-seasons",new{sportId=sport,seasonNumber=2,name=prefix+" Next",startAt=start,endAt=end},201)).GetProperty("seasonId").GetInt32();
        await Post($"rank-seasons/{nextSeason}/activate",new{expectedVersion=1});
        await using(var verify=Context())
        {
            var enrollment=await verify.UserSeasonEnrollments.AsNoTracking().Where(e=>e.SeasonId==nextSeason).ToListAsync();
            check(enrollment.Count==before.Count&&enrollment.All(e=>e.InitialRating==(int)Math.Floor(before.Single(r=>r.UserId==e.UserId).RatingPoints*0.5m)&&e.BaselineRankedMatches==before.Single(r=>r.UserId==e.UserId).RankedMatches),"Next activation captures post-reset Elo/cumulative baseline");
        }
        var rounds=await Get($"tournaments/{tournament}/bracket");var match=rounds.EnumerateArray().SelectMany(r=>r.GetProperty("matches").EnumerateArray()).First(m=>m.GetProperty("status").GetString()=="SCHEDULED"&&m.GetProperty("team1Id").ValueKind==JsonValueKind.Number&&m.GetProperty("team2Id").ValueKind==JsonValueKind.Number);
        var matchId=match.GetProperty("id").GetInt32();var winningTeam=match.GetProperty("team1Id").GetInt32();var losingTeam=match.GetProperty("team2Id").GetInt32();
        var players=new List<int>();
        await using(var c=Context()){await c.Database.OpenConnectionAsync();var store=new SportHub.API.Repositories.MatchIntegrationRepository(c);await using var q=store.Command("SELECT user_id FROM tournament_team_members WHERE tournament_team_id IN (@a,@b) ORDER BY user_id",("@a",winningTeam),("@b",losingTeam));await using var r=await q.ExecuteReaderAsync();while(await r.ReadAsync())players.Add(r.GetInt32(0));}
        await Post($"matches/{matchId}/start",new{userIds=players});await Post($"matches/{matchId}/result",new{team1Score=2,team2Score=0,winnerTeamId=winningTeam,kind="NORMAL"});
        while(DateTime.UtcNow<end)await Task.Delay(250);await Post($"rank-seasons/{nextSeason}/close",new{expectedVersion=2});
        token=await restart(true,[season,nextSeason],false,[]);
        var nextPreview=await Get($"rank-seasons/{nextSeason}/finalize-preview");var nextIntent=Intent(nextPreview);
        await using(var c=Context())
        {
            var second=await c.Users.SingleAsync(u=>u.Id==before[1].UserId);if(!second.Username.StartsWith(prefix,StringComparison.Ordinal))throw new InvalidOperationException("Second actor ownership mismatch.");
            var operation=await beginOperation("CONTROLLED_EF","userroles",new{UserId=second.Id,RoleId=role});
            var grant=new SportHub.API.Entities.UserRole{UserId=second.Id,RoleId=role,CreatedAt=DateTime.UtcNow};c.UserRoles.Add(grant);await c.SaveChangesAsync();await registerCreation("userroles",grant.Id);await confirmOperation(operation,new{Table="UserRoles",Id=grant.Id});
        }
        await journal();var secondToken=await login(1);
        using(var client=new HttpClient{BaseAddress=new Uri("http://localhost:5190/api/")})
        {
            Task<JsonElement> Concurrent(string auth)=>send("POST",$"rank-seasons/{nextSeason}/finalize",auth,nextIntent,200);
            var results=await Task.WhenAll(Concurrent(token),Concurrent(secondToken));check(results.Select(r=>r.GetProperty("code").GetString()).Order().SequenceEqual(new[]{"AlreadyFinalized","Finalized"}),"Concurrent real HTTP from two owned Admins returns Finalized + AlreadyFinalized");
            check(results[0].GetProperty("auditId").GetInt32()==results[1].GetProperty("auditId").GetInt32(),"Concurrent actors share durable audit");await Save("phase15-concurrent.json",results);
        }
        await journal();
        var schedulerSport=(await Post("admin/sports",new{name=prefix+" Scheduler",defaultMatchDurationMinutes=60,status="ACTIVE"},201)).GetProperty("id").GetInt32();
        var scheduledStart=DateTime.UtcNow.AddSeconds(2);var scheduledEnd=scheduledStart.AddSeconds(25);
        var scheduled=(await Post("rank-seasons",new{sportId=schedulerSport,seasonNumber=1,name=prefix+" Scheduled",startAt=scheduledStart,endAt=scheduledEnd},201)).GetProperty("seasonId").GetInt32();
        token=await restart(true,[season,nextSeason,scheduled],true,[scheduled]);
        var deadline=DateTime.UtcNow.AddSeconds(55);
        while(DateTime.UtcNow<deadline){var detail=await Get($"rank-seasons/{scheduled}");await Get("rank-seasons/scheduler");if(detail.GetProperty("season").GetProperty("status").GetString()=="CLOSING")break;await Task.Delay(1000);}
        var scheduledDetail=await Get($"rank-seasons/{scheduled}");check(scheduledDetail.GetProperty("season").GetProperty("status").GetString()=="CLOSING","Real enabled worker activates and closes owned scope");
        await Task.Delay(11000);
        await using(var verify=Context())check(await verify.RankSeasonLifecycleAudits.CountAsync(a=>a.SeasonId==scheduled&&a.Source=="SCHEDULER")==2&&!await verify.RankSeasonFinalizationAudits.AnyAsync(a=>a.SeasonId==scheduled),"Scheduler transitions not duplicated and never finalizes");
        await Save("phase15-scheduler.json",await Get("rank-seasons/scheduler"));
        await browser("controlled-scheduler");
        var emptyPreview=await Get($"rank-seasons/{scheduled}/finalize-preview");check(!emptyPreview.GetProperty("candidateGatePassed").GetBoolean(),"Empty candidate remains invalid in enabled runtime");await Post($"rank-seasons/{scheduled}/finalize",Intent(emptyPreview),409);
        await Post($"rank-seasons/{scheduled}/void",new{reason="Owned Phase15 empty season reviewed"});
        await journal();await using(var verify=Context())check((await verify.RankSeasons.SingleAsync(s=>s.Id==scheduled)).Status==RankSeasonStatus.VOIDED&&await verify.RankSeasonVoidAudits.CountAsync(a=>a.SeasonId==scheduled)==1,"Manual VOID remains separate and audited");
        token=await restart(false,[],false,[]);var disabled=await Get("rank-seasons/scheduler");check(!disabled.GetProperty("enabled").GetBoolean(),"Worker disabled again on final process");
        await Save("phase15-measurements.json",new{Players=before.Count,CompletedMatchesPerSeason=1,ElapsedMs=watch.Elapsed.TotalMilliseconds,ProductionPerformanceApproved=false,JwtExpiryEvidence="phase15-real-jwt-expiry.json"});
        await using(var c=Context())
        {
            await c.Database.OpenConnectionAsync();var store=new SportHub.API.Repositories.MatchIntegrationRepository(c);var plan=new List<Dictionary<string,object?>>();
            await using var q=store.Command("EXPLAIN SELECT id FROM matches WHERE rank_season_id=@season ORDER BY result_sequence,id",("@season",season));await using var r=await q.ExecuteReaderAsync();
            while(await r.ReadAsync()){var row=new Dictionary<string,object?>();for(var i=0;i<r.FieldCount;i++)row[r.GetName(i)]=r.IsDBNull(i)?null:r.GetValue(i);plan.Add(row);}
            await Save("phase15-explain.json",new{SeasonId=season,Plan=plan,Scope="Bounded owned E2E workload, not production capacity proof"});
        }
    }
}
