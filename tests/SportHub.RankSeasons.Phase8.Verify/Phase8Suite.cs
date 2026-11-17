using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.DTOs.Rank;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase4.Verify;

namespace SportHub.RankSeasons.Phase8.Verify;

internal sealed class TestClock(DateTime now):TimeProvider
{private long ticks=now.Ticks;public void Set(DateTime value)=>Interlocked.Exchange(ref ticks,value.Ticks);public override DateTimeOffset GetUtcNow()=>new(new DateTime(Interlocked.Read(ref ticks),DateTimeKind.Utc));}
internal sealed class Phase8Suite(string cs,string folder,MatchFixtures journal)
{
    public int Assertions{get;private set;}
    internal void Check(bool value,string reason){Assertions++;if(!value)throw new Exception(reason);}
    internal AppDbContext Context(params IInterceptor[] extra)=>new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs).AddInterceptors(new FixtureCommitJournal(journal,folder)).AddInterceptors(extra).Options);
    internal SeasonLifecycleService Commands(AppDbContext c,TimeProvider clock)=>new(c,new(c,clock),clock,NullLogger<SeasonLifecycleService>.Instance);
    internal async Task<RankSeason> Season(int id){await using var c=Context();return await c.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==id);}
    internal async Task<FixtureGroup> Group(string name)
    {var g=await journal.Parents.CreateAsync(name,[600],cs,Path.Combine(folder,"parents.json"),extraUsers:1,initialStatus:RankSeasonStatus.UPCOMING,zeroCounters:true);await Grant(g.UserIds[0]);return g;}
    internal async Task Grant(int actor)
    {
        await using var c=Context();await using var tx=await c.Database.BeginTransactionAsync();var sql=new MatchIntegrationRepository(c);
        async Task<int> Insert(string table,string query,params(string,object?)[] args){await sql.ExecuteAsync(query,args);await using var id=sql.Command("SELECT LAST_INSERT_ID()");var value=Convert.ToInt32(await id.ExecuteScalarAsync());journal.Add(table,value);journal.Save(folder);return value;}
        await using var q=sql.Command("SELECT Id FROM Permissions WHERE Name=@p",("@p",Permissions.ManageRankSeasons));var found=await q.ExecuteScalarAsync();
        var permission=found is null?await Insert("permissions","INSERT INTO Permissions(Name,Description,CreatedAt) VALUES(@p,@d,UTC_TIMESTAMP(6))",("@p",Permissions.ManageRankSeasons),("@d",journal.Parents.Prefix)):Convert.ToInt32(found);
        if(!journal.PermissionIds.Contains(permission))journal.PermissionIds.Add(permission);
        var role=await Insert("roles","INSERT INTO Roles(Name,Description,CreatedAt) VALUES(@n,@d,UTC_TIMESTAMP(6))",("@n",journal.Parents.Prefix+"_"+Guid.NewGuid().ToString("N")[..10]),("@d",journal.Parents.Prefix));
        await Insert("rolepermissions","INSERT INTO RolePermissions(RoleId,PermissionId,CreatedAt) VALUES(@r,@p,UTC_TIMESTAMP(6))",("@r",role),("@p",permission));
        await Insert("userroles","INSERT INTO UserRoles(UserId,RoleId,CreatedAt) VALUES(@u,@r,UTC_TIMESTAMP(6))",("@u",actor),("@r",role));await tx.CommitAsync();
    }
    internal ServiceProvider Provider(TestClock clock,bool enabled=true,params IInterceptor[] extra)
    {
        var services=new ServiceCollection();services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());services.AddLogging();services.AddSingleton<TimeProvider>(clock);
        services.AddDbContext<AppDbContext>(o=>o.UseMySQL(cs).AddInterceptors(new FixtureCommitJournal(journal,folder)).AddInterceptors(extra));
        services.AddRankSeasonFinalization();services.Configure<SeasonLifecycleSchedulerOptions>(o=>{o.Enabled=enabled;o.BatchSize=100;});return services.BuildServiceProvider();
    }
    internal async Task<SeasonCommandResult> Advance(FixtureGroup g,RankSeasonStatus target,TimeProvider clock,int? version=null,params IInterceptor[] extra)
    {await using var c=Context(extra);return await Commands(c,clock).AdvanceAsync(g.SeasonId,target,SeasonLifecycleActor.Manual(g.UserIds[0]),version);}
    private async Task<string> Ranks(int sport){await using var c=Context();return JsonSerializer.Serialize(await c.UserSportRanks.AsNoTracking().Where(r=>r.SportId==sport).OrderBy(r=>r.Id).Select(r=>new{r.Id,r.RatingPoints,r.RankTier,r.RankedMatches,r.Wins,r.Losses,r.Draws,r.UpdatedAt}).ToListAsync());}
    private async Task Conflict(Func<Task> call){try{await call();throw new Exception("Expected conflict.");}catch(ConflictException){Check(true,"Conflict rejected.");}}
    public IEnumerable<(string,Func<Task>)> Cases()
    {
        yield return("A Admin create/number/overlap/idempotency",Create);
        yield return("B list/get/filter/pagination/read-only",Read);
        yield return("C manual activation/enrollment/proof/audit atomic",ManualActivate);
        yield return("D manual CLOSING/end/version/barrier",ManualClose);
        yield return("E scheduler activates at StartAt",SchedulerActivate);
        yield return("F scheduler closes at EndAt",SchedulerClose);
        yield return("G overdue UPCOMING held for review",Overdue);
        yield return("H disabled tick performs no database work",Disabled);
        yield return("I two scheduler instances serialize in MySQL",MultiInstance);
        yield return("J scheduler and Admin transition race",AdminRace);
        yield return("K CLOSING rejects Start and allows in-flight result",MatchBoundary);
        yield return("L scheduler never finalizes/VOIDs/resets",NoFinalize);
        yield return("M legacy/integrity/readiness fail-closed",Legacy);
        yield return("N independent Sports and failure isolation",Sports);
        yield return("O restart/retry/cancellation/rollback/uncertain commit",Recovery);
        yield return("P HTTP JWT/current DB permission/CRUD/transitions",Http);
        yield return("Q VOID/CLOSED history compatibility",History);
        yield return("S physical lifecycle audit constraints/immutability",AuditConstraints);
        yield return("Phase 9 public/own read contracts, baseline, immutable pagination",()=>Phase9ReadChecks.Run(cs,folder,journal,this));
        yield return("Phase 10.2 public Season search, literal matching, bounded pages",()=>Phase102SearchChecks.Run(this));
    }
    private async Task Create()
    {
        var g=await Group("create");var old=await Season(g.SeasonId);var clock=new TestClock(DateTime.UtcNow);SeasonCommandResult first;
        await using(var c=Context())first=await Commands(c,clock).CreateAsync(g.SportId,2,journal.Parents.Prefix+"_created",old.EndAt,old.EndAt.AddDays(30),g.UserIds[0]);
        Check(first.Changed && first.Status=="UPCOMING" && first.Version==1,"Create result invalid.");
        await using(var c=Context())Check(!(await Commands(c,clock).CreateAsync(g.SportId,2,journal.Parents.Prefix+"_created",old.EndAt,old.EndAt.AddDays(30),g.UserIds[0])).Changed,"Create retry duplicated a Season.");
        await Conflict(async()=>{await using var c=Context();await Commands(c,clock).CreateAsync(g.SportId,2,"different",old.EndAt.AddDays(31),old.EndAt.AddDays(60),g.UserIds[0]);});
        await Conflict(async()=>{await using var c=Context();await Commands(c,clock).CreateAsync(g.SportId,3,"overlap",old.StartAt,old.EndAt,g.UserIds[0]);});
        await using var read=Context();var audit=await read.RankSeasonLifecycleAudits.SingleAsync(a=>a.SeasonId==first.SeasonId);
        Check(audit.Source=="MANUAL" && audit.ActorUserId==g.UserIds[0] && audit.NewStatus=="UPCOMING" && audit.PreviousVersion==0,"Create audit attribution invalid.");
    }
    private async Task Read()
    {
        var g=await Group("read");var before=await Ranks(g.SportId);await using var c=Context();var reader=new RankSeasonAdminReader(c,TimeProvider.System);
        var list=JsonSerializer.SerializeToElement(await reader.ListAsync(g.SportId,null,"upcoming",1,1,default));Check(list.GetProperty("Total").GetInt32()==1 && list.GetProperty("Items").GetArrayLength()==1,"Scoped pagination invalid.");
        Check(await reader.GetAsync(g.SeasonId,1,1,default) is not null,"Get missing owned Season.");
        try{await reader.ListAsync(g.SportId,null,null,1,101,default);throw new Exception("Oversize page accepted.");}catch(ArgumentException){Check(true,"Pagination validated.");}
        Check(before==await Ranks(g.SportId),"Read API changed ranks.");
    }
    private async Task ManualActivate()
    {
        var g=await Group("manualActivate");var before=await Ranks(g.SportId);var r=await Advance(g,RankSeasonStatus.ACTIVE,TimeProvider.System,1);
        await using var c=Context();var s=await c.RankSeasons.SingleAsync(s=>s.Id==g.SeasonId);var a=await c.RankSeasonLifecycleAudits.SingleAsync(a=>a.SeasonId==s.Id);
        Check(r.Changed && s.EnrollmentActivatedAt is not null && s.Version==2 && await c.UserSeasonEnrollments.CountAsync(e=>e.SeasonId==s.Id)==1,"Manual activation not atomic.");
        Check(a.Source=="MANUAL" && a.ActorUserId==g.UserIds[0] && a.OccurredAt==s.EnrollmentActivatedAt && before==await Ranks(g.SportId),"Activation attribution or rank invariant failed.");
        Check(!(await Advance(g,RankSeasonStatus.ACTIVE,TimeProvider.System,1)).Changed,"Activation retry mutated data.");
    }
    private async Task ManualClose()
    {
        var g=await Group("manualClose");await Advance(g,RankSeasonStatus.ACTIVE,TimeProvider.System);await Conflict(()=>Advance(g,RankSeasonStatus.CLOSING,TimeProvider.System));
        var clock=new TestClock((await Season(g.SeasonId)).EndAt);var r=await Advance(g,RankSeasonStatus.CLOSING,clock,2);
        Check(r.Changed && r.Status=="CLOSING" && r.Version==3,"CLOSING boundary invalid.");Check(!(await Advance(g,RankSeasonStatus.CLOSING,clock,2)).Changed,"Closing retry mutated.");
        await Conflict(()=>Advance(g,RankSeasonStatus.CLOSING,clock,1));
    }
    private async Task SchedulerActivate()
    {
        var g=await Group("tickActivate");var s=await Season(g.SeasonId);var clock=new TestClock(s.StartAt.AddTicks(-10));using var provider=Provider(clock);var ticks=provider.GetRequiredService<SeasonLifecycleTickService>();
        Check((await ticks.RunOnceAsync(default,[g.SportId])).Items.Count==0,"Activated before StartAt.");clock.Set(s.StartAt);
        Check((await ticks.RunOnceAsync(default,[g.SportId])).Items.Single().Changed,"Did not activate at StartAt.");
        await using var c=Context();var a=await c.RankSeasonLifecycleAudits.SingleAsync(a=>a.SeasonId==s.Id);Check(a.Source=="SCHEDULER" && a.ActorUserId is null,"Worker impersonated an Admin.");
        var hosted=await Group("hostedWorker");using var provider2=Provider(new(DateTime.UtcNow));
        using var worker=new SeasonLifecycleWorker(new ScopedRunner(provider2.GetRequiredService<SeasonLifecycleTickService>(),hosted.SportId),Microsoft.Extensions.Options.Options.Create(new SeasonLifecycleSchedulerOptions{Enabled=true,PollIntervalSeconds=10}),NullLogger<SeasonLifecycleWorker>.Instance);
        await worker.StartAsync(default);
        try{for(var attempt=0;attempt<100 && (await Season(hosted.SeasonId)).Status==RankSeasonStatus.UPCOMING;attempt++)await Task.Delay(50);Check((await Season(hosted.SeasonId)).Status==RankSeasonStatus.ACTIVE,"Hosted worker did not execute its initial lifecycle tick.");}
        finally{using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(5));await worker.StopAsync(stop.Token);}
    }
    private async Task SchedulerClose()
    {
        var g=await Group("tickClose");await Advance(g,RankSeasonStatus.ACTIVE,TimeProvider.System);var clock=new TestClock((await Season(g.SeasonId)).EndAt);using var p=Provider(clock);
        var result=await p.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[g.SportId]);Check(result.Items.Single().Changed && (await Season(g.SeasonId)).Status==RankSeasonStatus.CLOSING,"Worker did not close at EndAt.");
    }
    private async Task Overdue()
    {
        var g=await Group("overdue");var old=await Season(g.SeasonId);using var p=Provider(new(old.EndAt));var result=await p.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[g.SportId]);
        await using var c=Context();Check(result.Items.Single().Outcome=="OVERDUE_REQUIRES_REVIEW" && (await Season(g.SeasonId)).Status==RankSeasonStatus.UPCOMING && !await c.UserSeasonEnrollments.AnyAsync(e=>e.SeasonId==g.SeasonId),"Overdue season activated or was silently closed.");
    }
    private async Task Disabled()
    {
        var g=await Group("disabled");var trace=new FailAnyCommand();using var p=Provider(new(DateTime.UtcNow),false,trace);var result=await p.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[g.SportId]);
        Check(!result.Enabled && result.Items.Count==0 && trace.Calls==0 && (await Season(g.SeasonId)).Status==RankSeasonStatus.UPCOMING,"Disabled worker queried or changed DB.");
    }
    private async Task MultiInstance()
    {
        var g=await Group("multi");using var a=Provider(new(DateTime.UtcNow));using var b=Provider(new(DateTime.UtcNow));await using var owner=Context();await using var tx=await owner.Database.BeginTransactionAsync();await RankSeasonWriteLock.AcquireAsync(owner,g.SportId);
        var one=a.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[g.SportId]);var two=b.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[g.SportId]);await Task.Delay(150);Check(!one.IsCompleted && !two.IsCompleted,"Both workers did not wait for the DB barrier.");await tx.RollbackAsync();
        var results=await Task.WhenAll(one,two).WaitAsync(TimeSpan.FromSeconds(20));await using var c=Context();
        Check(results.SelectMany(r=>r.Items).Count(i=>i.Changed)==1 && await c.RankSeasonLifecycleAudits.CountAsync(a=>a.SeasonId==g.SeasonId)==1 && await c.UserSeasonEnrollments.CountAsync(e=>e.SeasonId==g.SeasonId)==1,"Two workers duplicated state/enrollment/audit.");
    }
    private async Task AdminRace()
    {
        var g=await Group("adminRace");var clock=new TestClock(DateTime.UtcNow);using var p=Provider(clock);await using var owner=Context();await using var tx=await owner.Database.BeginTransactionAsync();await RankSeasonWriteLock.AcquireAsync(owner,g.SportId);
        var tick=p.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[g.SportId]);var manual=Advance(g,RankSeasonStatus.ACTIVE,clock,1);await Task.Delay(100);await tx.RollbackAsync();await Task.WhenAll(tick,manual);
        await using var c=Context();var audit=await c.RankSeasonLifecycleAudits.SingleAsync(a=>a.SeasonId==g.SeasonId);Check((manual.Result.Changed?1:0)+tick.Result.Items.Count(i=>i.Changed)==1 && (audit.Source=="SCHEDULER"?audit.ActorUserId is null:audit.ActorUserId==g.UserIds[0]),"Admin/worker race lost attribution or duplicated a transition.");
    }
    private static RankedMatchService Matches(AppDbContext c)=>new(c,new(c),new TeamEloPolicyV1(new EloRatingService()),TimeProvider.System);
    private async Task MatchBoundary()
    {
        var f=await new Phase4Suite(cs,folder,journal).Create("inflight");await Grant(f.Actor);
        await using(var c=Context())Check((await Matches(c).StartAsync(f.Match,f.Selected,f.Actor)).Success,"Inflight setup failed.");
        // Shorten only this owned fixture after Start, retaining StartedAt < EndAt, then use real UTC.
        await using(var c=Context())await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET EndAt={SeasonEnrollmentService.UtcNow(TimeProvider.System).AddMilliseconds(300)} WHERE Id={f.Group.SeasonId}");await Task.Delay(400);
        using var p=Provider(new(DateTime.UtcNow));Check((await p.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[f.Group.SportId])).Items.Single().Changed,"Pending match incorrectly prevented CLOSING.");
        await using(var c=Context())Check((await Matches(c).RecordResultAsync(f.Match,new(1,0),f.Actor)).Success,"Valid in-flight result rejected in CLOSING.");
        await using(var c=Context())
        {await c.Database.OpenConnectionAsync();var sql=new MatchIntegrationRepository(c);await using var q=sql.Command("SELECT id FROM matches WHERE tournament_id=@t AND status='SCHEDULED' AND tournament_team1_id IS NOT NULL AND tournament_team2_id IS NOT NULL ORDER BY id LIMIT 1",("@t",f.Tournament));var id=Convert.ToInt32(await q.ExecuteScalarAsync());Check(id>0 && !(await Matches(c).StartAsync(id,f.Selected,f.Actor)).Success,"New Match Start crossed CLOSING.");}
    }
    private async Task NoFinalize()
    {
        var g=await Group("noFinalize");var before=await Ranks(g.SportId);await Advance(g,RankSeasonStatus.ACTIVE,TimeProvider.System);var clock=new TestClock((await Season(g.SeasonId)).EndAt);using var p=Provider(clock);
        var ticks=p.GetRequiredService<SeasonLifecycleTickService>();await ticks.RunOnceAsync(default,[g.SportId]);await ticks.RunOnceAsync(default,[g.SportId]);
        await using var c=Context();Check((await Season(g.SeasonId)).Status==RankSeasonStatus.CLOSING && before==await Ranks(g.SportId) && !await c.UserSeasonRankResults.AnyAsync(r=>r.SeasonId==g.SeasonId) && !await c.RankSeasonVoidAudits.AnyAsync(a=>a.SeasonId==g.SeasonId),"Worker finalized/VOIDED/reset empty season.");
        Check(!await new UnavailableSeasonMatchCompletionGate().IsCompleteAsync(new(g.SeasonId,g.SportId,DateTime.UtcNow,DateTime.UtcNow,3)),"Production gate enabled.");
    }
    private async Task Legacy()
    {
        var g=await Group("legacy");await using(var c=Context())await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET Status='ACTIVE',Version=2 WHERE Id={g.SeasonId}");using var p=Provider(new((await Season(g.SeasonId)).EndAt));
        Check((await p.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[g.SportId])).Items.Single().Outcome.StartsWith("BLOCKED",StringComparison.Ordinal) && (await Season(g.SeasonId)).Status==RankSeasonStatus.ACTIVE,"Worker repaired missing activation proof.");
        await using(var c=Context()){var report=await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync([g.SportId]);Check(report.Sports.Single().Seasons.Single(s=>s.Id==g.SeasonId).Findings.Any(f=>f.Code==DiagnosticCode.MISSING_ACTIVATION_PROOF),"Missing proof was CLEAN.");}
        int empty;await using(var c=Context()){await using var tx=await c.Database.BeginTransactionAsync();var sport=new Sport{Name=journal.Parents.Prefix+"_no_data",Status="ACTIVE"};c.Sports.Add(sport);await c.SaveChangesAsync();journal.Parents.Sports[sport.Id]=sport.Name;journal.Save(folder);empty=sport.Id;await tx.CommitAsync();}
        await using(var c=Context()){var result=JsonSerializer.SerializeToElement(await new RankSeasonAdminReader(c,TimeProvider.System).ReadinessAsync(null,empty,1,20,default));Check(result.GetProperty("DataReadiness").GetString()=="NOT_ESTABLISHED_NO_DATA","No-data readiness overclaimed.");}
        var missing=await Group("missingEnroll");await Advance(missing,RankSeasonStatus.ACTIVE,TimeProvider.System);await using(var c=Context())await c.UserSeasonEnrollments.Where(e=>e.SeasonId==missing.SeasonId).ExecuteDeleteAsync();
        using(var bad=Provider(new((await Season(missing.SeasonId)).EndAt)))Check(!(await bad.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[missing.SportId])).Items.Single().Changed && (await Season(missing.SeasonId)).Status==RankSeasonStatus.ACTIVE,"Worker repaired a missing enrollment.");
        var overlap=await Group("legacyOverlap");var original=await Season(overlap.SeasonId);
        await using(var c=Context()){await using var tx=await c.Database.BeginTransactionAsync();c.RankSeasons.Add(new(overlap.SportId,2,journal.Parents.Prefix+"_overlapLegacy",original.StartAt.AddDays(1),original.EndAt.AddDays(1),DateTime.UtcNow));await c.SaveChangesAsync();await tx.CommitAsync();}
        using(var bad=Provider(new(DateTime.UtcNow)))Check((await bad.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[overlap.SportId])).Items.All(i=>!i.Changed) && (await Season(overlap.SeasonId)).Status==RankSeasonStatus.UPCOMING,"Worker activated overlapping legacy periods.");
        var unbound=await new Phase4Suite(cs,folder,journal).Create("legacyUnbound",activate:false);await using(var c=Context())await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE matches SET status='IN_PROGRESS' WHERE id={unbound.Match}");
        using(var bad=Provider(new(DateTime.UtcNow)))Check(!(await bad.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[unbound.Group.SportId])).Items.Single().Changed && (await Season(unbound.Group.SeasonId)).Status==RankSeasonStatus.UPCOMING,"Worker activated unexplained unbound legacy activity.");
    }
    private async Task Sports()
    {
        var bad=await Group("badSport");var good=await Group("goodSport");await using(var c=Context())await c.Sports.Where(s=>s.Id==bad.SportId).ExecuteUpdateAsync(s=>s.SetProperty(s=>s.Status,"INACTIVE"));
        using var p=Provider(new(DateTime.UtcNow));var result=await p.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[bad.SportId,good.SportId]);
        Check(result.Items.Single(i=>i.SportId==bad.SportId).Outcome.StartsWith("BLOCKED",StringComparison.Ordinal) && result.Items.Single(i=>i.SportId==good.SportId).Changed,"One failed Sport prevented another from progressing.");
    }
    private async Task Recovery()
    {
        var g=await Group("cancel");using var cancel=new CancellationTokenSource();var clock=new TestClock(DateTime.UtcNow);using(var p=Provider(clock,true,new CancelEnrollment(cancel,journal,folder)))
        {try{await p.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(cancel.Token,[g.SportId]);throw new Exception("Cancellation did not fire.");}catch(OperationCanceledException){Check(p.GetRequiredService<SeasonLifecycleMonitor>().LastTick?.Cancelled==true,"Cancelled tick not observed.");}}
        await using(var c=Context())Check((await Season(g.SeasonId)).Status==RankSeasonStatus.UPCOMING && !await c.UserSeasonEnrollments.AnyAsync(e=>e.SeasonId==g.SeasonId) && !await c.RankSeasonLifecycleAudits.AnyAsync(a=>a.SeasonId==g.SeasonId),"Cancellation left partial state/proof/audit.");
        using(var restarted=Provider(clock))Check((await restarted.GetRequiredService<SeasonLifecycleTickService>().RunOnceAsync(default,[g.SportId])).Items.Single().Changed,"Restart did not retry pending activation.");
        var fault=await Group("beforeCommit");try{await Advance(fault,RankSeasonStatus.ACTIVE,clock,1,new CommitFault(false));throw new Exception("Missing fault.");}catch(SyntheticFault){Check(true,"Precommit fault injected.");}
        Check((await Season(fault.SeasonId)).Status==RankSeasonStatus.UPCOMING,"Precommit fault left ACTIVE.");
        var lost=await Group("lostResponse");var lostFault=new CommitFault(true);var lostResponse=false;try{await Advance(lost,RankSeasonStatus.ACTIVE,clock,1,lostFault);}catch(Exception){lostResponse=true;}
        Check(lostFault.Fired && lostResponse,"Post-commit response fault did not fire.");
        var retry=await Advance(lost,RankSeasonStatus.ACTIVE,clock,1);await using var final=Context();Check(!retry.Changed && retry.Code=="AlreadyActive" && await final.RankSeasonLifecycleAudits.CountAsync(a=>a.SeasonId==lost.SeasonId)==1,"Uncertain commit retry duplicated transition.");
    }
    private Task Http()=>Phase8HttpChecks.Run(cs,folder,journal,this);
    private async Task History()
    {
        var g=await Group("voidHistory");await Advance(g,RankSeasonStatus.ACTIVE,TimeProvider.System);var clock=new TestClock((await Season(g.SeasonId)).EndAt);await Advance(g,RankSeasonStatus.CLOSING,clock);
        await using(var c=Context())Check((await new RankSeasonVoidService(c,clock).VoidAsync(g.SeasonId,g.UserIds[0],"fixture VOID history")).Success,"VOID history setup failed.");
        await using(var c=Context()){var result=JsonSerializer.SerializeToElement(await new RankSeasonAdminReader(c,clock).GetAsync(g.SeasonId,1,20,default));Check(result.GetProperty("Season").GetProperty("Status").GetString()=="VOIDED" && result.GetProperty("VoidAudit").ValueKind==JsonValueKind.Object,"VOID history read broke.");}
        var f=await new Phase4Suite(cs,folder,journal).Create("closedHistory");await Grant(f.Actor);
        await using(var c=Context())Check((await Matches(c).StartAsync(f.Match,f.Selected,f.Actor)).Success && (await Matches(c).RecordResultAsync(f.Match,new(1,0),f.Actor)).Success,"CLOSED history match setup.");
        var ended=new TestClock((await Season(f.Group.SeasonId)).EndAt);await using(var c=Context())await Commands(c,ended).AdvanceAsync(f.Group.SeasonId,RankSeasonStatus.CLOSING,SeasonLifecycleActor.Manual(f.Actor));
        await using(var c=Context())Check((await new RankSeasonFinalizeService(c,new MatchEvidenceCompletionGate(c,new(c),Matches(c)),ended).FinalizeAsync(f.Group.SeasonId)).Outcome==SeasonFinalizeOutcome.Finalized,"Fixture-only CLOSED history setup.");
        await using(var c=Context()){var reader=new RankSeasonAdminReader(c,ended);var result=JsonSerializer.SerializeToElement(await reader.ListAsync(f.Group.SportId,null,"history",1,20,default));Check(result.GetProperty("Items")[0].GetProperty("Status").GetString()=="CLOSED","CLOSED history filter failed.");}
    }
    private async Task AuditConstraints()
    {
        var g=await Group("auditSql");await Advance(g,RankSeasonStatus.ACTIVE,TimeProvider.System);
        async Task RejectSql(int number,Func<AppDbContext,Task> run){await using var c=Context();await using var tx=await c.Database.BeginTransactionAsync();try{await run(c);throw new Exception("SQL accepted invalid audit.");}catch(MySql.Data.MySqlClient.MySqlException e)when(e.Number==number){Check(true,"Physical SQL audit guard.");}finally{await tx.RollbackAsync();}}
        await RejectSql(1644,c=>c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasonLifecycleAudits SET Source='SCHEDULER',ActorUserId=NULL WHERE SeasonId={g.SeasonId}"));
        var fresh=await Group("auditInsert");
        Task Insert(AppDbContext c,int? actor,string source)=>c.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO RankSeasonLifecycleAudits(SeasonId,SportId,PreviousStatus,NewStatus,PreviousVersion,NewVersion,Source,ActorUserId,OccurredAt) SELECT Id,SportId,NULL,'UPCOMING',0,1,{source},{actor},CreatedAt FROM RankSeasons WHERE Id={fresh.SeasonId}");
        await RejectSql(1452,c=>Insert(c,int.MaxValue,"MANUAL"));await RejectSql(3819,c=>Insert(c,null,"SCHEDULER"));
        await RejectSql(1062,async c=>{await Insert(c,fresh.UserIds[0],"MANUAL");await Insert(c,fresh.UserIds[0],"MANUAL");});
    }
}
internal sealed class FailAnyCommand:DbCommandInterceptor
{
    public int Calls;
    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand c,CommandEventData e,InterceptionResult<DbDataReader> r,CancellationToken t=default){Calls++;throw new Exception("Disabled scheduler issued SQL.");}
}
internal sealed class CancelEnrollment(CancellationTokenSource cancel,MatchFixtures journal,string folder):SaveChangesInterceptor
{
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData e,int result,CancellationToken token=default)
    {
        if(e.Context is AppDbContext c && c.UserSeasonEnrollments.Local.Count>0)
        {foreach(var row in c.UserSeasonEnrollments.Local)journal.Parents.Enrollments.Add(new(row.Id,row.SeasonId,row.UserId));journal.Save(folder);cancel.Cancel();throw new OperationCanceledException(cancel.Token);}
        return ValueTask.FromResult(result);
    }
}
internal sealed class SyntheticFault:Exception;
internal sealed class CommitFault(bool after):DbTransactionInterceptor
{
    public bool Fired {get;private set;}
    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction tx,TransactionEventData e,InterceptionResult r,CancellationToken t=default){if(after)return ValueTask.FromResult(r);Fired=true;throw new SyntheticFault();}
    public override Task TransactionCommittedAsync(DbTransaction tx,TransactionEndEventData e,CancellationToken t=default){if(!after)return Task.CompletedTask;Fired=true;return Task.FromException(new SyntheticFault());}
}
internal sealed class ScopedRunner(SeasonLifecycleTickService tick,int sport):ISeasonLifecycleTickRunner
{public Task<SeasonTickReport> RunOnceAsync(CancellationToken token=default)=>tick.RunOnceAsync(token,[sport]);}
