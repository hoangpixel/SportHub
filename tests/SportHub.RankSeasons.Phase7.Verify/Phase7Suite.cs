using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.DTOs.Rank;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase4.Verify;
using SportHub.RankSeasons.Phase6.Verify;

namespace SportHub.RankSeasons.Phase7.Verify;

internal sealed class FixedClock(DateTime now):TimeProvider {public override DateTimeOffset GetUtcNow()=>new(now);}
internal sealed class Phase7Suite(string cs,string folder,MatchFixtures journal)
{
    public int Assertions{get;private set;}
    private void Check(bool value,string reason){Assertions++;if(!value)throw new Exception(reason);}
    internal AppDbContext Context(params IInterceptor[] extra)=>new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs).AddInterceptors(new FixtureCommitJournal(journal,folder)).AddInterceptors(extra).Options);
    private static RankedMatchService Matches(AppDbContext c)=>new(c,new(c),new TeamEloPolicyV1(new EloRatingService()),TimeProvider.System);
    private async Task<RankSeason> Season(int id){await using var c=Context();return await c.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==id);}
    private async Task<TimeProvider> Ended(int id)=>new FixedClock((await Season(id)).EndAt.AddSeconds(1));
    private async Task<SeasonVoidResult> Void(int id,int actor,string reason="fixture empty season",params IInterceptor[] extra)
    {await using var c=Context(extra);return await new RankSeasonVoidService(c,await Ended(id)).VoidAsync(id,actor,reason);}
    private async Task Close(int id){await using var c=Context();await new RankSeasonRepository(c).TransitionAsync(id,RankSeasonStatus.CLOSING,SeasonEnrollmentService.UtcNow(TimeProvider.System));}
    internal async Task Grant(int actor,string name)
    {
        await using var c=Context();await using var tx=await c.Database.BeginTransactionAsync();var sql=new MatchIntegrationRepository(c);
        async Task<int> Insert(string table,string text,params (string,object?)[] args)
        {await sql.ExecuteAsync(text,args);await using var q=sql.Command("SELECT LAST_INSERT_ID()");var id=Convert.ToInt32(await q.ExecuteScalarAsync());journal.Add(table,id);journal.Save(folder);return id;}
        await using var p=sql.Command("SELECT Id FROM Permissions WHERE Name=@name",("@name",Permissions.ManageRankSeasons));var existing=await p.ExecuteScalarAsync();
        var permission=existing is null?await Insert("permissions","INSERT INTO Permissions(Name,Description,CreatedAt) VALUES(@name,@description,UTC_TIMESTAMP(6))",("@name",Permissions.ManageRankSeasons),("@description",journal.Parents.Prefix)):Convert.ToInt32(existing);
        if(!journal.PermissionIds.Contains(permission))journal.PermissionIds.Add(permission);
        var role=await Insert("roles","INSERT INTO Roles(Name,Description,CreatedAt) VALUES(@name,@description,UTC_TIMESTAMP(6))",("@name",journal.Parents.Prefix+"_"+Guid.NewGuid().ToString("N")[..10]),("@description",journal.Parents.Prefix));
        await Insert("rolepermissions","INSERT INTO RolePermissions(RoleId,PermissionId,CreatedAt) VALUES(@r,@p,UTC_TIMESTAMP(6))",("@r",role),("@p",permission));
        await Insert("userroles","INSERT INTO UserRoles(UserId,RoleId,CreatedAt) VALUES(@u,@r,UTC_TIMESTAMP(6))",("@u",actor),("@r",role));await tx.CommitAsync();
    }
    internal async Task<FixtureGroup> Group(string name,int[]? ratings=null,bool close=true,bool carry=false,bool past=false,int extra=0)
    {
        var g=await journal.Parents.CreateAsync(name,ratings??[600],cs,Path.Combine(folder,"parents.json"),extra,RankSeasonStatus.UPCOMING,zeroCounters:true);
        await using(var c=Context())
        {
            if(carry)await c.UserSportRanks.Where(r=>r.SportId==g.SportId).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RankedMatches,30).SetProperty(r=>r.Wins,20).SetProperty(r=>r.Losses,10));
            if(past)await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET EndAt={DateTime.UtcNow.AddDays(-1)} WHERE Id={g.SeasonId}");
        }
        var clock=past?new FixedClock((await Season(g.SeasonId)).EndAt.AddDays(-1)):TimeProvider.System;
        await using(var c=Context())await new SeasonEnrollmentService(c,clock).ActivateAsync(g.SeasonId);
        if(close)await Close(g.SeasonId);
        if(g.UserIds.Length>0)await Grant(g.UserIds[0],name);
        return g;
    }
    private async Task<string> RankState(int sport)
    {await using var c=Context();return JsonSerializer.Serialize(await c.UserSportRanks.AsNoTracking().Where(r=>r.SportId==sport).OrderBy(r=>r.Id).Select(r=>new{r.Id,r.RatingPoints,r.RankTier,r.RankedMatches,r.Wins,r.Losses,r.Draws,r.UpdatedAt}).ToListAsync());}
    private async Task ExpectRejected(int season,int actor)
    {Check(!(await Void(season,actor)).Success,"Nonempty/unverifiable Season was VOIDED.");}
    public IEnumerable<(string,Func<Task>)> Cases()
    {
        yield return("A empty A/B/C invariants and immutable decision",EmptyCases);
        yield return("B lifecycle/time/proof/enrollment/legacy rejection",Invalid);
        yield return("C pending/NORMAL/DRAW/FORFEIT cannot VOID",RankedActivity);
        yield return("D real HTTP JWT/current DB permission authorization",Security);
        yield return("E concurrent Admin requests and retry",ConcurrentVoid);
        yield return("F Start/Result/CLOSING/new-rank/finalize barriers",Races);
        yield return("G faults after audit INSERT and before COMMIT",Faults);
        yield return("H 600 Elo/30 matches continuation and historical reads",Continuation);
        yield return("I physical MySQL CHECK/FK/unique/trigger enforcement",Constraints);
        yield return("J VOIDED audit diagnostics and read-only dry-run",Diagnostics);
        yield return("K synthetic legacy diagnostic regression Phase 6",SyntheticLegacy);
        yield return("L default finalize and exact target boundaries",Boundaries);
    }
    private async Task EmptyCases()
    {
        var a=await Group("emptyA",carry:true);var before=await RankState(a.SportId);var other=await RankState(a.OtherSportId);
        var result=await Void(a.SeasonId,a.UserIds[0]);Check(result.Success && result.Code=="Voided","A failed VOID.");
        await using(var c=Context())
        {
            var s=await c.RankSeasons.SingleAsync(s=>s.Id==a.SeasonId);var audit=await c.RankSeasonVoidAudits.SingleAsync(v=>v.SeasonId==s.Id);
            Check(s.Status==RankSeasonStatus.VOIDED && audit.Matches(s) && audit.ActorUserId==a.UserIds[0] && audit.EmptyClassification=="A" && audit.Reason=="fixture empty season","A audit/status invalid.");
            Check(!await c.UserSeasonRankResults.AnyAsync(r=>r.SeasonId==s.Id) && await c.UserSeasonEnrollments.CountAsync(e=>e.SeasonId==s.Id)==1,"VOID changed enrollment or created snapshots.");
        }
        Check(before==await RankState(a.SportId) && other==await RankState(a.OtherSportId),"VOID changed rating/tier/counters/timestamps or another Sport.");
        var b=await Group("emptyB",[],extra:1);Check((await Void(b.SeasonId,b.UserIds[0])).Success,"B failed VOID.");
        await using(var c=Context())Check((await c.RankSeasonVoidAudits.SingleAsync(v=>v.SeasonId==b.SeasonId)).EmptyClassification=="B","Zero-enrollment proof was not retained.");
        var walk=await new Phase4Suite(cs,folder,journal).Create("emptyC");await Grant(walk.Actor,"walkAdmin");
        await using(var c=Context())Check((await Matches(c).RecordResultAsync(walk.Match,new(Kind:"WALKOVER",ForfeitingTeamId:walk.Registrations[7],Reason:"fixture withdrawal"),walk.Actor)).Success,"Walkover setup failed.");
        await Close(walk.Group.SeasonId);Check((await Void(walk.Group.SeasonId,walk.Actor)).Success,"C failed VOID.");
        await using(var c=Context())
        {Check((await c.RankSeasonVoidAudits.SingleAsync(v=>v.SeasonId==walk.Group.SeasonId)).EmptyClassification=="C","Walkover observation not classified C.");var m=(await new MatchIntegrationRepository(c).FindAsync(walk.Match,false))!;Check(m.SeasonId is null && m.Kind=="WALKOVER" && m.RecordedAt is not null,"VOID rewrote WALKOVER audit/binding.");}
    }
    private async Task Invalid()
    {
        var active=await Group("invalidActive",close:false);await ExpectRejected(active.SeasonId,active.UserIds[0]);
        var upcoming=await journal.Parents.AddUpcomingAsync(active.OtherSportId,cs,Path.Combine(folder,"parents.json"));await ExpectRejected(upcoming,active.UserIds[0]);
        var notEnded=await Group("notEnded");await using(var c=Context())Check((await new RankSeasonVoidService(c,TimeProvider.System).VoidAsync(notEnded.SeasonId,notEnded.UserIds[0],"fixture")).Code=="SeasonNotEnded","Early VOID allowed.");
        var noProof=await journal.Parents.CreateAsync("noProof",[350],cs,Path.Combine(folder,"parents.json"),initialStatus:RankSeasonStatus.UPCOMING,zeroCounters:true);await Grant(noProof.UserIds[0],"noProof");
        await using(var c=Context())await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET Status='CLOSING',Version=3 WHERE Id={noProof.SeasonId}");await ExpectRejected(noProof.SeasonId,noProof.UserIds[0]);
        var enrollment=await Group("missingEnroll");await using(var c=Context())await c.UserSeasonEnrollments.Where(e=>e.SeasonId==enrollment.SeasonId).ExecuteDeleteAsync();await ExpectRejected(enrollment.SeasonId,enrollment.UserIds[0]);
        var counter=await Group("badCounter",carry:true);await using(var c=Context())await c.UserSportRanks.Where(r=>r.SportId==counter.SportId).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RatingPoints,601));await ExpectRejected(counter.SeasonId,counter.UserIds[0]);
        var closed=await Group("closed");await using(var c=Context())await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET Status='CLOSED',ClosedAt=EndAt,Version=4 WHERE Id={closed.SeasonId}");await ExpectRejected(closed.SeasonId,closed.UserIds[0]);
        var unbound=await new Phase4Suite(cs,folder,journal).Create("unbound");await Grant(unbound.Actor,"unboundAdmin");
        await using(var c=Context())await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE matches SET status='IN_PROGRESS' WHERE id={unbound.Match}");await Close(unbound.Group.SeasonId);await ExpectRejected(unbound.Group.SeasonId,unbound.Actor);
    }
    private async Task RankedActivity()
    {
        foreach(var kind in new[]{"PENDING","NORMAL","DRAW","FORFEIT"})
        {
            var f=await new Phase4Suite(cs,folder,journal).Create("activity"+kind);await Grant(f.Actor,"activityAdmin"+kind);
            await using(var c=Context())Check((await Matches(c).StartAsync(f.Match,f.Selected,f.Actor)).Success,"Activity start failed.");
            if(kind!="PENDING")
            {
                var command=kind switch{"FORFEIT"=>new MatchResultCommand(Kind:"FORFEIT",ForfeitingTeamId:f.Registrations[7],Reason:"fixture"),
                    "DRAW"=>new(1,1,TieBreakWinnerTeamId:f.Registrations[0],TieBreakType:"FIXTURE_TIEBREAK"),_=>new(1,0)};
                await using var c=Context();Check((await Matches(c).RecordResultAsync(f.Match,command,f.Actor)).Success,"Activity result failed.");
            }
            await Close(f.Group.SeasonId);var before=await RankState(f.Group.SportId);await ExpectRejected(f.Group.SeasonId,f.Actor);
            Check(before==await RankState(f.Group.SportId),"Rejected VOID changed ranked counters.");
        }
    }
    private Task Security()=>HttpVoidChecks.Run(cs,folder,journal,this,Check);
    private async Task ConcurrentVoid()
    {
        var g=await Group("twoAdmin",[600,350],carry:true);await Grant(g.UserIds[1],"secondAdmin");var before=await RankState(g.SportId);
        var results=await Task.WhenAll(Void(g.SeasonId,g.UserIds[0]),Void(g.SeasonId,g.UserIds[1]));
        Check(results.Count(r=>r.Code=="Voided")==1 && results.Count(r=>r.Code=="AlreadyVoided")==1,"Two Admin VOID did not serialize.");
        var s=await Season(g.SeasonId);var retry=await Void(g.SeasonId,g.UserIds[1],"different retry reason");
        await using var c=Context();var audit=await c.RankSeasonVoidAudits.SingleAsync(a=>a.SeasonId==s.Id);
        Check(retry.Code=="AlreadyVoided" && retry.Version==s.Version && retry.VoidedAt==s.VoidedAt && audit.Reason=="fixture empty season" && before==await RankState(g.SportId),"Retry rewrote immutable decision/version/ranks.");
    }
    private async Task Races()
    {
        var start=await new Phase4Suite(cs,folder,journal).Create("startRace");await Grant(start.Actor,"startRaceAdmin");await Close(start.Group.SeasonId);
        async Task<MatchIntegrationResult> Start(){await using var c=Context();return await Matches(c).StartAsync(start.Match,start.Selected,start.Actor);}
        var voidTask=Void(start.Group.SeasonId,start.Actor);var startTask=Start();await Task.WhenAll(voidTask,startTask);
        Check(voidTask.Result.Success && !startTask.Result.Success,"Start crossed VOID/CLOSING barrier.");
        var result=await new Phase4Suite(cs,folder,journal).Create("resultRace");await Grant(result.Actor,"resultRaceAdmin");
        await using(var c=Context())Check((await Matches(c).StartAsync(result.Match,result.Selected,result.Actor)).Success,"Result race setup.");await Close(result.Group.SeasonId);
        async Task<MatchIntegrationResult> Result(){await using var c=Context();return await Matches(c).RecordResultAsync(result.Match,new(1,0),result.Actor);}
        var reject=Void(result.Group.SeasonId,result.Actor);var record=Result();await Task.WhenAll(reject,record);
        Check(!reject.Result.Success && record.Result.Success && (await Season(result.Group.SeasonId)).Status==RankSeasonStatus.CLOSING,"Result and VOID produced invalid terminal state.");
        var closing=await Group("closingRace",close:false);var v=Void(closing.SeasonId,closing.UserIds[0]);var close=Close(closing.SeasonId);await Task.WhenAll(v,close);
        Check((await Void(closing.SeasonId,closing.UserIds[0])).Success,"Closing/VOID retry did not reach terminal state.");
        var rank=await Group("rankRace",extra:1);
        async Task<bool> NewRank(){try{await using var c=Context();await new UserSportRankService(new UserSportRankRepository(c)).CreateUserSportRankAsync(rank.UserIds[^1],rank.SportId);return true;}catch(SportHub.API.Exceptions.ConflictException){return false;}}
        var voidRank=Void(rank.SeasonId,rank.UserIds[0]);var create=NewRank();await Task.WhenAll(voidRank,create);Check(voidRank.Result.Success && !create.Result,"New rank entered closing/voided enrollment.");
        var final=await Group("finalRace");async Task<SeasonFinalizeResult> Finalize(){await using var c=Context();return await new RankSeasonFinalizeService(c,new MatchEvidenceCompletionGate(c,new(c),Matches(c)),TimeProvider.System).FinalizeAsync(final.SeasonId);}
        var finalVoid=Void(final.SeasonId,final.UserIds[0]);var finalize=Finalize();await Task.WhenAll(finalVoid,finalize);
        Check(finalVoid.Result.Success && finalize.Result.Outcome is SeasonFinalizeOutcome.InvalidState or SeasonFinalizeOutcome.MatchCompletionBlocked,"Empty finalize crossed VOID.");
        var isolated=await Group("otherSportLock");await using var other=Context();await using var tx=await other.Database.BeginTransactionAsync();await RankSeasonWriteLock.AcquireAsync(other,isolated.OtherSportId);
        Check((await Void(isolated.SeasonId,isolated.UserIds[0]).WaitAsync(TimeSpan.FromSeconds(10))).Success,"Unrelated Sport barrier blocked VOID.");await tx.RollbackAsync();
    }
    private async Task Faults()
    {
        foreach(var afterInsert in new[]{true,false})
        {
            var g=await Group("fault"+afterInsert);var before=await RankState(g.SportId);
            IInterceptor fault=afterInsert?new AuditInsertFault(journal,folder):new BeforeCommitFault();
            try{await Void(g.SeasonId,g.UserIds[0],"fixture",fault);throw new Exception("Fault did not fire.");}catch(FixtureFault) {Check(true,"Fault injected.");}
            await using(var c=Context())Check((await c.RankSeasons.SingleAsync(s=>s.Id==g.SeasonId)).Status==RankSeasonStatus.CLOSING && !await c.RankSeasonVoidAudits.AnyAsync(a=>a.SeasonId==g.SeasonId) && before==await RankState(g.SportId),"Fault left partial audit/status/ranks.");
            Check((await Void(g.SeasonId,g.UserIds[0])).Code=="Voided","Retry after rollback failed.");
        }
    }
    private async Task Continuation()
    {
        var g=await Group("continuation",carry:true);Check((await Void(g.SeasonId,g.UserIds[0])).Success,"Continuation VOID setup.");var old=await Season(g.SeasonId);
        int next;
        await using(var c=Context())next=(await new RankSeasonRepository(c).CreateAsync(new(g.SportId,2,journal.Parents.Prefix+"_next",old.EndAt,old.EndAt.AddDays(30),DateTime.UtcNow))).Id;
        await using(var c=Context())await new SeasonEnrollmentService(c,new FixedClock(old.EndAt.AddSeconds(1))).ActivateAsync(next);
        await using(var c=Context())
        {
            var e=await c.UserSeasonEnrollments.SingleAsync(e=>e.SeasonId==next);var r=await c.UserSportRanks.SingleAsync(r=>r.SportId==g.SportId);
            Check(e.InitialRating==600 && e.BaselineRankedMatches==30 && r.RatingPoints==600 && r.RankedMatches==30 && e.EnrollmentSource==SeasonEnrollmentSource.LEGACY_CARRY_FORWARD,"VOID created a phantom reset/season baseline.");
            Check(!await c.UserSeasonRankResults.AnyAsync(s=>s.SeasonId==old.Id) && await c.UserSeasonEnrollments.AnyAsync(e=>e.SeasonId==old.Id),"Historical enrollment lost or snapshot invented.");
        }
        foreach(var candidate in new[]{new RankSeason(g.SportId,1,journal.Parents.Prefix+"_reuse",old.EndAt.AddDays(60),old.EndAt.AddDays(90),DateTime.UtcNow),new(g.SportId,3,journal.Parents.Prefix+"_overlap",old.StartAt,old.EndAt,DateTime.UtcNow)})
        {try{await using var c=Context();await new RankSeasonRepository(c).CreateAsync(candidate);throw new Exception("Reused number/overlap accepted.");}catch(InvalidOperationException){Check(true,"Historical number/period retained.");}}
        await using(var c=Context())
        {
            var report=await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync([g.SportId]);var s=report.Sports.Single().Seasons.Single(s=>s.Id==old.Id);
            Check(s.EvidenceConsistent && s.Findings.Any(f=>f.Code==DiagnosticCode.VOIDED_WITHOUT_RESET),"Next activation invalidated VOID history.");
        }
    }
    private async Task ExpectSql(int code,Func<AppDbContext,Task> action)
    {await using var c=Context();await using var tx=await c.Database.BeginTransactionAsync();try{await action(c);throw new Exception("SQL constraint did not reject.");}catch(MySqlException e)when(e.Number==code){Check(true,"Physical SQL rejected.");}finally{await tx.RollbackAsync();}}
    private async Task Constraints()
    {
        var g=await Group("physical");
        await ExpectSql(1644,c=>c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET Status='VOIDED',VoidedAt=DATE_ADD(EndAt,INTERVAL 1 SECOND),Version=Version+1 WHERE Id={g.SeasonId}"));
        async Task Insert(AppDbContext c,int actor,string reason)=>await c.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO RankSeasonVoidAudits(SeasonId,SportId,ActorUserId,PreviousStatus,PreviousVersion,PolicyId,EmptyClassification,Reason,VoidedAt,CreatedAt,EvidenceFingerprint) SELECT Id,SportId,{actor},'CLOSING',Version,'EMPTY_SEASON_VOID_V1','A',{reason},DATE_ADD(EndAt,INTERVAL 1 SECOND),DATE_ADD(EndAt,INTERVAL 1 SECOND),REPEAT('A',64) FROM RankSeasons WHERE Id={g.SeasonId}");
        await ExpectSql(1452,c=>Insert(c,int.MaxValue,"fixture"));await ExpectSql(3819,c=>Insert(c,g.UserIds[0]," "));
        await ExpectSql(1062,async c=>{await Insert(c,g.UserIds[0],"fixture");await Insert(c,g.UserIds[0],"duplicate");});
        Check((await Void(g.SeasonId,g.UserIds[0])).Success,"Physical VOID setup failed.");
        await ExpectSql(1644,c=>c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasonVoidAudits SET Reason='rewrite' WHERE SeasonId={g.SeasonId}"));
        await ExpectSql(1644,c=>c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET Status='ACTIVE',VoidedAt=NULL,Version=Version+1 WHERE Id={g.SeasonId}"));
        await ExpectSql(1644,c=>c.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO UserSeasonRankResults(SeasonId,UserId,FinalRating,FinalTier,FinalPosition,RankedMatches,Wins,Losses,Draws,NextSeasonInitialRating,ArchivedAt) VALUES({g.SeasonId},{g.UserIds[0]},600,'DIAMOND',1,0,0,0,0,300,UTC_TIMESTAMP(6))"));
    }
    private async Task Diagnostics()
    {
        var g=await Group("diagnostics");await Void(g.SeasonId,g.UserIds[0]);
        await using(var c=Context())
        {
            var report=await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync([g.SportId]);var s=report.Sports.Single().Seasons.Single(s=>s.Id==g.SeasonId);
            Check(s.EvidenceConsistent && !s.CandidateGateEligible && report.EmptySeasonPolicyApproved && !report.ProductionFinalizeEnabled,"VOID diagnostics/readiness invalid.");
            var plan=ReconciliationDryRun.Create(report);Check(!plan.DatabaseMutationAuthorized && !plan.Proposals.Any(p=>p.TargetId==g.SeasonId && p.Code==DiagnosticCode.SNAPSHOT_MISMATCH),"VOID suggested fake achievement snapshot.");
            await DiagnosticArtifacts.SaveAsync(Path.Combine(folder,"voided-example"),report);
        }
        // Privileged deletion of an owned fixture models corruption; there is no application audit-delete path.
        await using(var c=Context())await c.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM RankSeasonVoidAudits WHERE SeasonId={g.SeasonId}");
        await using(var c=Context())
        {var r=await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync([g.SportId]);Check(r.Sports.Single().Seasons.Single(s=>s.Id==g.SeasonId).Findings.Any(f=>f.Code==DiagnosticCode.VOID_AUDIT_MISMATCH),"Missing immutable decision was silently accepted.");}
        Check((await Void(g.SeasonId,g.UserIds[0])).Code=="IntegrityConflict","Retry fabricated a replacement audit.");
    }
    private async Task SyntheticLegacy()
    {
        var legacyFolder=Path.Combine(folder,"synthetic-legacy");Directory.CreateDirectory(legacyFolder);
        var legacy=new MatchFixtures{Parents=new(){Prefix="rs_p7_"+Guid.NewGuid().ToString("N"),Database=journal.Parents.Database}};legacy.Save(legacyFolder);
        var suite=new Phase6Suite(cs,legacyFolder,legacy);var cases=new List<object>();
        try
        {
            foreach(var (name,test) in suite.Cases())
            {try{await test();cases.Add(new{Name=name,Passed=true});}catch(Exception e){throw new InvalidOperationException("Synthetic "+name+": "+Phase7Runner.Safe(e));}}
            await using var c=Context();await DiagnosticArtifacts.SaveAsync(Path.Combine(legacyFolder,"synthetic-inventory"),await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync());
            Check(cases.Count==16,"Synthetic regression incomplete.");
        }
        finally
        {
            await legacy.CleanupAsync(cs,legacyFolder);
            await File.WriteAllTextAsync(Path.Combine(legacyFolder,"synthetic-phase6-results.json"),JsonSerializer.Serialize(new{Scope="OWNED_SYNTHETIC_FIXTURES",Database=legacy.Parents.Database,Cases=cases,suite.Assertions,FixturesCleaned=legacy.Cleaned,RealLegacyRehearsalVerified=false},FixtureRegistry.Json));
        }
    }
    private async Task Boundaries()
    {
        Check(!await new UnavailableSeasonMatchCompletionGate().IsCompleteAsync(new(1,1,DateTime.UtcNow,DateTime.UtcNow,1)),"Production finalize was enabled.");
        foreach(var name in new[]{"sporthub_db","sporthub_integrated","sporthub_rs_phase7_clone_other"})
        {var b=new MySqlConnectionStringBuilder(cs){Database=name};try{TargetEvidence.Guard(b.ConnectionString,true);throw new Exception("Target guard accepted another database.");}catch(InvalidOperationException){Check(true,"Exact target guard.");}}
        Check(journal.Parents.Database==new MySqlConnectionStringBuilder(cs).Database,"Registry crossed source/clone boundary.");
    }
}
internal sealed class FixtureFault:Exception;
internal sealed class AuditInsertFault(MatchFixtures journal,string folder):SaveChangesInterceptor
{
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData data,int result,CancellationToken token=default)
    {
        if(data.Context is AppDbContext c && c.RankSeasonVoidAudits.Local.FirstOrDefault() is {Id:>0} audit)
        {journal.Add("rankseasonvoidaudits",audit.Id);journal.Save(folder);throw new FixtureFault();}
        return ValueTask.FromResult(result);
    }
}
internal sealed class BeforeCommitFault:DbTransactionInterceptor
{
    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction tx,TransactionEventData data,InterceptionResult result,CancellationToken token=default)=>throw new FixtureFault();
}
