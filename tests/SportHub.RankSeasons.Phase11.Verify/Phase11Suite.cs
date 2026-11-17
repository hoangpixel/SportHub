using System.Data.Common;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Exceptions;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.DTOs.Rank;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase4.Verify;
using SportHub.RankSeasons.Phase7.Verify;

namespace SportHub.RankSeasons.Phase11.Verify;

internal sealed class FixedClock(DateTime now):TimeProvider
{ public override DateTimeOffset GetUtcNow()=>new(now); }

// Test assembly only. An exact owned season AND its sport must be registered before the real gate is called.
internal sealed class OwnedCandidateGate(MatchFixtures journal,MatchEvidenceCompletionGate candidate):ISeasonMatchCompletionGate
{
    public Task<bool> IsCompleteAsync(SeasonMatchCompletionRequest request,CancellationToken token=default)
    {
        if(!System.Text.RegularExpressions.Regex.IsMatch(journal.Parents.Prefix,"^rs_p11_[0-9a-f]{32}$")||journal.Parents.Database!="sporthub"||
           !journal.Parents.Sports.ContainsKey(request.SportId)||!journal.Parents.Seasons.TryGetValue(request.SeasonId,out var name)||!name.StartsWith(journal.Parents.Prefix+"_",StringComparison.Ordinal))
            throw new InvalidOperationException("Controlled gate escaped exact Phase 11 fixture ownership.");
        return candidate.IsCompleteAsync(request,token);
    }
}

internal sealed partial class Phase11Suite(string cs,string folder,MatchFixtures journal)
{
    public int Assertions{get;private set;}
    internal void Check(bool condition,string reason){Assertions++;if(!condition)throw new InvalidOperationException(reason);}
    internal AppDbContext Context(params IInterceptor[] extra)=>new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs)
        .AddInterceptors(new FixtureCommitJournal(journal,folder)).AddInterceptors(extra).Options);
    internal static RankedMatchService Matches(AppDbContext c,TimeProvider? clock=null)=>new(c,new(c),new TeamEloPolicyV1(new EloRatingService()),clock??TimeProvider.System);
    internal static MatchEvidenceCompletionGate Candidate(AppDbContext c)=>new(c,new(c),Matches(c));
    internal SeasonFinalizationInspector Inspector(AppDbContext c,TimeProvider clock)=>new(c,Candidate(c),clock);
    internal RankSeasonFinalizeService Engine(AppDbContext c,TimeProvider clock,bool controlled=true)=>new(c,
        controlled?new OwnedCandidateGate(journal,Candidate(c)):new UnavailableSeasonMatchCompletionGate(),clock,Inspector(c,clock));
    internal async Task<RankSeason> Season(int id){await using var c=Context();return await c.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==id);}
    internal async Task<TimeProvider> Ended(int id)=>new FixedClock((await Season(id)).EndAt.AddSeconds(1));
    internal async Task<FinalizationPreview> Preview(TournamentFixture f,int page=1,int size=20)
    {await using var c=Context();return await Inspector(c,await Ended(f.Group.SeasonId)).PreviewAsync(f.Group.SeasonId,f.Actor,page,size);}
    internal static SeasonFinalizationCommand Command(TournamentFixture f,FinalizationPreview p)=>new(f.Actor,p.Version,p.EvidenceFingerprint,SeasonFinalizationCommand.Acknowledgement);
    internal async Task<SeasonFinalizeResult> Finalize(TournamentFixture f,FinalizationPreview p,params IInterceptor[] extra)
    {await using var c=Context(extra);return await Engine(c,await Ended(f.Group.SeasonId)).FinalizeControlledAsync(f.Group.SeasonId,Command(f,p));}

    internal async Task Grant(int actor,string permission)
    {
        if(!journal.Parents.Users.ContainsKey(actor)||permission is not (Permissions.ManageRankSeasons or Permissions.FinalizeRankSeasons))throw new InvalidOperationException("Only owned actor grants.");
        await using var c=Context();await using var tx=await c.Database.BeginTransactionAsync();var sql=new MatchIntegrationRepository(c);
        async Task<int> Insert(string table,string query,params (string,object?)[] args)
        {await sql.ExecuteAsync(query,args);await using var q=sql.Command("SELECT LAST_INSERT_ID()");var id=Convert.ToInt32(await q.ExecuteScalarAsync());journal.Add(table,id);journal.Save(folder);return id;}
        await using var find=sql.Command("SELECT Id FROM Permissions WHERE Name=@p",("@p",permission));var existing=await find.ExecuteScalarAsync();
        var permissionId=existing is null?await Insert("permissions","INSERT INTO Permissions(Name,Description,CreatedAt) VALUES(@p,@d,UTC_TIMESTAMP(6))",("@p",permission),("@d",journal.Parents.Prefix)):Convert.ToInt32(existing);
        if(!journal.PermissionIds.Contains(permissionId))journal.PermissionIds.Add(permissionId);
        var role=await Insert("roles","INSERT INTO Roles(Name,Description,CreatedAt) VALUES(@n,@d,UTC_TIMESTAMP(6))",("@n",journal.Parents.Prefix+"_"+Guid.NewGuid().ToString("N")[..8]),("@d",journal.Parents.Prefix));
        await Insert("rolepermissions","INSERT INTO RolePermissions(RoleId,PermissionId,CreatedAt) VALUES(@r,@p,UTC_TIMESTAMP(6))",("@r",role),("@p",permissionId));
        await Insert("userroles","INSERT INTO UserRoles(UserId,RoleId,CreatedAt) VALUES(@u,@r,UTC_TIMESTAMP(6))",("@u",actor),("@r",role));await tx.CommitAsync();
    }

    internal async Task Revoke(int actor)
    {
        if(!journal.Parents.Users.ContainsKey(actor))throw new InvalidOperationException("Only owned grant revocation.");
        await using var c=Context();var ids=await c.RolePermissions.Where(rp=>rp.Permission.Name==Permissions.FinalizeRankSeasons&&rp.Role.UserRoles.Any(ur=>ur.UserId==actor)).Select(rp=>new{rp.Id,rp.RoleId}).ToListAsync();
        if(ids.Any(id=>!journal.Rows["roles"].Contains(id.RoleId)))throw new InvalidOperationException("Refuse to revoke a real role.");
        var exact=ids.Select(i=>i.Id).ToArray();await c.RolePermissions.Where(rp=>exact.Contains(rp.Id)).ExecuteDeleteAsync();
    }
    internal async Task PermissionRaces()
    {
        var f=await Create("revokewins");var p=await Preview(f);
        await using(var blocker=Context())
        {
            await using var tx=await blocker.Database.BeginTransactionAsync();await RankSeasonWriteLock.AcquireAsync(blocker,f.Group.SportId);
            var finalize=Finalize(f,p);await Revoke(f.Actor);await tx.RollbackAsync();
            Check((await finalize).Outcome==SeasonFinalizeOutcome.Forbidden,"Revocation before authorization lock ignored.");
        }
        f=await Create("finalizewins");p=await Preview(f);var pause=new PauseAfterSnapshots();var running=Finalize(f,p,pause);
        await pause.Reached.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Task revoke;
        try
        {
            revoke=Revoke(f.Actor);await Task.WhenAny(revoke,Task.Delay(200));Check(!revoke.IsCompleted,"Permission revoke did not wait for locked authorization.");
        }
        finally{pause.Release.TrySetResult();}
        Check((await running).Outcome==SeasonFinalizeOutcome.Finalized,"Authorized finalize lost its serialization point.");
        await revoke.WaitAsync(TimeSpan.FromSeconds(20));Check((await Finalize(f,p)).Outcome==SeasonFinalizeOutcome.Forbidden,"Retry ignored revoked permission.");
    }

    internal async Task<TournamentFixture> Create(string name,bool settled=true,string kind="NORMAL",bool carry=false,int additional=0,int[]? a=null,int[]? b=null,bool close=true)
    {
        var f=await new Phase4Suite(cs,folder,journal).Create(name,a??[600,600],b??[430,430],activate:false);
        await Grant(f.Actor,Permissions.ManageRankSeasons);await Grant(f.Actor,Permissions.FinalizeRankSeasons);
        if(additional>0)
        {
            var others=await journal.Parents.CreateAsync(name+"extra",Enumerable.Range(0,additional).Select(i=>i==0?int.MinValue:i==1?int.MaxValue:i==2?-3:i==3?1:600).ToArray(),cs,Path.Combine(folder,"parents.json"),initialStatus:RankSeasonStatus.UPCOMING,zeroCounters:true);
            await using var c=Context();await using var tx=await c.Database.BeginTransactionAsync();
            var copied=await c.UserSportRanks.AsNoTracking().Where(r=>r.SportId==others.SportId).OrderBy(r=>r.UserId).ToListAsync();
            foreach(var old in copied)c.UserSportRanks.Add(new(old.UserId,f.Group.SportId){RatingPoints=old.RatingPoints,RankTier=old.RankTier});
            await c.SaveChangesAsync();await tx.CommitAsync();
        }
        if(carry)
        {await using var c=Context();await c.UserSportRanks.Where(r=>r.SportId==f.Group.SportId&&r.UserId==f.Selected[0]).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RankedMatches,30).SetProperty(r=>r.Wins,20).SetProperty(r=>r.Losses,10));}
        await using(var c=Context())await new SeasonLifecycleService(c,new(c,TimeProvider.System),TimeProvider.System,NullLogger<SeasonLifecycleService>.Instance)
            .AdvanceAsync(f.Group.SeasonId,RankSeasonStatus.ACTIVE,SeasonLifecycleActor.Manual(f.Actor),1);
        await using(var c=Context())Check((await Matches(c).StartAsync(f.Match,f.Selected,f.Actor)).Success,"Real match start failed.");
        if(settled)
        {
            var result=kind switch{
                "FORFEIT"=>new MatchResultCommand(Kind:"FORFEIT",ForfeitingTeamId:f.Registrations[7],Reason:"Owned fixture no-show after start"),
                "DRAW"=>new MatchResultCommand(2,2,TieBreakWinnerTeamId:f.Registrations[0],TieBreakType:"PENALTIES"),
                _=>new MatchResultCommand(2,0)};
            await using var c=Context();Check((await Matches(c).RecordResultAsync(f.Match,result,f.Actor)).Success,"Real match settlement failed: "+kind);
        }
        if(close)await using(var c=Context())
        {var clock=await Ended(f.Group.SeasonId);await new SeasonLifecycleService(c,new(c,clock),clock,NullLogger<SeasonLifecycleService>.Instance)
            .AdvanceAsync(f.Group.SeasonId,RankSeasonStatus.CLOSING,SeasonLifecycleActor.Manual(f.Actor),2);}
        return f;
    }

    private async Task<string> State(int seasonId)
    {
        await using var c=Context();var s=await c.RankSeasons.AsNoTracking().SingleAsync(x=>x.Id==seasonId);
        return JsonSerializer.Serialize(new{Season=s,Ranks=await c.UserSportRanks.AsNoTracking().Where(r=>r.SportId==s.SportId).OrderBy(r=>r.Id).ToListAsync(),Snapshots=await c.UserSeasonRankResults.AsNoTracking().Where(r=>r.SeasonId==seasonId).OrderBy(r=>r.Id).ToListAsync(),Audits=await c.RankSeasonFinalizationAudits.AsNoTracking().Where(r=>r.SeasonId==seasonId).ToListAsync()});
    }
    public IEnumerable<(string,Func<Task>)> Cases()
    {
        yield return("A/B Preview read-only, stable fingerprint and 600/30 baseline -> 609/31 -> 304",PreviewMath);
        yield return("C Missing/changed receipts, unbound legacy and pending evidence rejected",Evidence);
        yield return("D Empty A/B/C require VOID, WALKOVER has no Elo activity",Empty);
        yield return("E FORFEIT-only uses real receipts",()=>Administrative("FORFEIT"));
        yield return("F DRAW/tie-break uses real Team Elo V1",()=>Administrative("DRAW"));
        yield return("G/N HTTP JWT, current DB grants, revocation, production default unavailable",()=>Phase11HttpChecks.Run(cs,folder,journal,this));
        yield return("H stale version/fingerprint and acknowledgment rejected",Stale);
        yield return("I/J >50 ranks, ties, reset extremes/tiers/cumulative counters",AllRanks);
        yield return("K concurrent finalize and CLOSED audit integrity retry",Concurrent);
        yield return("L match result/start, VOID, CLOSING and NEW_RANK serialization",Boundaries);
        yield return("M four failure boundaries and response lost after commit",Faults);
        yield return("O durable audit DB uniqueness/immutability and EF delete guard",Audit);
        yield return("P next-season activation uses post-reset baseline; CLOSED retry ignores live ratings",NextSeason);
        yield return("Q diagnostics fail-closed for no data/legacy",Diagnostics);
        yield return("R representative match/receipt workload measured (not production capacity)",Performance);
        yield return("Phase 12 multi-Sport bracket workload, concurrent preview/result and measurements",Phase12Benchmark);
        yield return("Phase 13 batch/reference equivalence and bounded population matrix",Phase13Benchmark);
    }
    private async Task PreviewMath()
    {
        var f=await Create("baseline",carry:true);var before=await TargetEvidence.Read(cs,false);var p=await Preview(f);var p2=await Preview(f,2,1);var after=await TargetEvidence.Read(cs,false);
        Check(TargetEvidence.SameContent(before,after),"Preview changed database content.");Check(p.EvidenceFingerprint==p2.EvidenceFingerprint,"Paging changed fingerprint.");
        Check(p.CandidateGatePassed&&p.Blockers.Count==0&&p.CompletedMatchCount==1&&p.PendingMatchCount==0&&p.ExpectedSnapshotCount==14,"Valid evidence rejected.");
        var row=p.Items.Single(r=>r.UserId==f.Selected[0]);Check(row.FinalRating==609&&row.RankedMatches==1&&row.Wins==1&&row.Losses==0&&row.NextSeasonInitialRating==304,"Required baseline projection incorrect.");
        Check(!p.ProductionFinalizeEnabled&&p.Notice=="Đây là bản xem trước. Điều kiện chốt mùa sẽ được kiểm tra lại khi thực hiện.","Preview readiness notice lost.");
        var finalized=await Finalize(f,p);Check(finalized.Outcome==SeasonFinalizeOutcome.Finalized&&finalized.AuditId>0,"Controlled finalize failed.");
        await using var c=Context();var rank=await c.UserSportRanks.SingleAsync(r=>r.UserId==f.Selected[0]&&r.SportId==f.Group.SportId);
        Check(rank.RatingPoints==304&&rank.RankedMatches==31&&rank.Wins==21&&rank.Losses==10&&rank.Draws==0,"Live reset lost cumulative counters.");
        var snap=await c.UserSeasonRankResults.SingleAsync(r=>r.SeasonId==f.Group.SeasonId&&r.UserId==f.Selected[0]);Check(snap.FinalRating==609&&snap.RankedMatches==1&&snap.Wins==1,"Persisted snapshot math incorrect.");
    }
    private async Task Evidence()
    {
        foreach(var mode in new[]{"rankdrift","missingreceipt","unbound","pending","missingactivation"})
        {
            var f=await Create(mode,settled:mode!="pending");
            await using(var c=Context())
            {
                if(mode=="rankdrift")await c.UserSportRanks.Where(r=>r.UserId==f.Selected[0]&&r.SportId==f.Group.SportId).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RatingPoints,r=>r.RatingPoints+1));
                if(mode=="missingreceipt")await c.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM match_participants WHERE match_id={f.Match} AND user_id={f.Selected[0]}");
                if(mode=="unbound")
                {
                 // Select only another match of this owned tournament; no global match edits.
                 await c.Database.OpenConnectionAsync();var store=new MatchIntegrationRepository(c);await using var q=store.Command("SELECT id FROM matches WHERE tournament_id=@t AND id<>@id ORDER BY id LIMIT 1",("@t",f.Tournament),("@id",f.Match));var other=Convert.ToInt32(await q.ExecuteScalarAsync());
                 await store.ExecuteAsync("UPDATE matches SET status='IN_PROGRESS',actual_start_at=UTC_TIMESTAMP(6) WHERE id=@id AND tournament_id=@t",("@id",other),("@t",f.Tournament));}
                if(mode=="missingactivation")
                    await c.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM UserSeasonEnrollments WHERE SeasonId={f.Group.SeasonId} AND UserId={f.Selected[0]}");
            }
            var p=await Preview(f);var state=await State(f.Group.SeasonId);Check(!p.CandidateGatePassed&&p.Items.Count==0,mode+" incorrectly projected valid snapshot.");
            Check((await Finalize(f,p)).Outcome==SeasonFinalizeOutcome.MatchCompletionBlocked,mode+" finalized.");Check(await State(f.Group.SeasonId)==state,mode+" mutated on rejection.");
        }
    }
    private async Task Empty()
    {
        foreach(var count in new[]{0,1,2})
        {
            var g=await journal.Parents.CreateAsync("empty"+count,Enumerable.Repeat(600,count).ToArray(),cs,Path.Combine(folder,"parents.json"),extraUsers:1,initialStatus:RankSeasonStatus.UPCOMING,zeroCounters:true);
            var actor=g.UserIds[^1];await Grant(actor,Permissions.ManageRankSeasons);await Grant(actor,Permissions.FinalizeRankSeasons);
            if(count==2){await using var c=Context();await c.UserSportRanks.Where(r=>r.SportId==g.SportId).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RankedMatches,30).SetProperty(r=>r.Wins,20).SetProperty(r=>r.Losses,10));}
            await using(var c=Context())await new SeasonEnrollmentService(c,TimeProvider.System).ActivateAsync(g.SeasonId);
            await using(var c=Context())await new RankSeasonRepository(c).TransitionAsync(g.SeasonId,RankSeasonStatus.CLOSING,(await Ended(g.SeasonId)).GetUtcNow().UtcDateTime);
            await using var read=Context();var p=await Inspector(read,await Ended(g.SeasonId)).PreviewAsync(g.SeasonId,actor,1,20);Check(!p.CandidateGatePassed&&p.Blockers.Contains("EMPTY_SEASON_REQUIRES_VOID"),"Empty season eligible.");
            await using var write=Context();Check((await Engine(write,await Ended(g.SeasonId)).FinalizeControlledAsync(g.SeasonId,new(actor,p.Version,p.EvidenceFingerprint,SeasonFinalizationCommand.Acknowledgement))).Outcome==SeasonFinalizeOutcome.MatchCompletionBlocked,"Empty finalized.");
        }
        var walk=await new Phase4Suite(cs,folder,journal).Create("walkover");await Grant(walk.Actor,Permissions.ManageRankSeasons);await Grant(walk.Actor,Permissions.FinalizeRankSeasons);
        await using(var c=Context())Check((await Matches(c).RecordResultAsync(walk.Match,new(Kind:"WALKOVER",ForfeitingTeamId:walk.Registrations[7],Reason:"Owned unstarted absence"),walk.Actor)).Success,"WALKOVER failed.");
        await using(var c=Context())await new RankSeasonRepository(c).TransitionAsync(walk.Group.SeasonId,RankSeasonStatus.CLOSING,(await Ended(walk.Group.SeasonId)).GetUtcNow().UtcDateTime);
        var preview=await Preview(walk);Check(!preview.CandidateGatePassed&&preview.CompletedMatchCount==0,"WALKOVER manufactured ranked activity.");
    }
    private async Task Administrative(string kind)
    {
        var f=await Create(kind,kind:kind,a:[350,350],b:[350,350]);var p=await Preview(f);Check(p.CandidateGatePassed,"Valid "+kind+" rejected.");
        var players=p.Items.Where(r=>f.Selected.Contains(r.UserId)).ToArray();Check(players.Length==4&&players.All(r=>r.RankedMatches==(kind=="FORFEIT"?0:1)),"Participant counters wrong.");
        if(kind=="DRAW")Check(players.All(r=>r.Draws==1&&r.Wins==0&&r.Losses==0&&r.FinalRating==350),"Tie-break altered Elo DRAW.");
        if(kind=="FORFEIT")Check(players.All(r=>r.FinalRating==350&&r.Wins==0&&r.Losses==0&&r.Draws==0),"FORFEIT changed existing no-rating/counter policy.");
        Check((await Finalize(f,p)).Outcome==SeasonFinalizeOutcome.Finalized,"Administrative result finalize failed.");
    }
    private async Task Stale()
    {
        var f=await Create("stale");var p=await Preview(f);var before=await State(f.Group.SeasonId);
        await using(var early=Context())Check((await Inspector(early,TimeProvider.System).PreviewAsync(f.Group.SeasonId,f.Actor,1,20)).Blockers.Contains("END_NOT_REACHED"),"EndAt guard missing.");
        await using var c=Context();var engine=Engine(c,await Ended(f.Group.SeasonId));
        Check((await engine.FinalizeControlledAsync(f.Group.SeasonId,Command(f,p) with{ExpectedVersion=p.Version+1})).Outcome==SeasonFinalizeOutcome.StaleVersion,"Stale version accepted.");
        Check((await engine.FinalizeControlledAsync(f.Group.SeasonId,Command(f,p) with{ExpectedEvidenceFingerprint=new string('0',64)})).Outcome==SeasonFinalizeOutcome.StaleEvidence,"Stale hash accepted.");
        try{await engine.FinalizeControlledAsync(f.Group.SeasonId,Command(f,p) with{Confirmation="yes"});throw new Exception("Missing acknowledgment accepted.");}catch(ArgumentException){Check(true,"Acknowledgment rejected.");}
        Check(await State(f.Group.SeasonId)==before,"Stale requests mutated state.");
    }
    private async Task AllRanks()
    {
        var f=await Create("allranks",additional:62);var pages=new List<FinalizationPlayer>();FinalizationPreview? first=null;
        for(var page=1;;page++){var p=await Preview(f,page,20);first??=p;pages.AddRange(p.Items);if(pages.Count>=p.Total)break;}
        Check(first!.CandidateGatePassed&&pages.Count==76&&pages.Select(r=>r.FinalPosition).SequenceEqual(Enumerable.Range(1,76)),"All ranks pagination/positions missing.");
        Check(pages.Select(r=>r.UserId).SequenceEqual(pages.OrderByDescending(r=>r.FinalRating).ThenBy(r=>r.UserId).Select(r=>r.UserId)),"Tie ordering wrong.");
        Check(pages.All(r=>r.NextSeasonInitialRating==SeasonRatingCalculator.Calculate(r.FinalRating)),"50% reset rounding differs.");
        Check(pages.Any(r=>r.FinalRating==int.MinValue&&r.NextSeasonInitialRating==-1073741824)&&pages.Any(r=>r.FinalRating==int.MaxValue&&r.NextSeasonInitialRating==1073741823)&&pages.Any(r=>r.FinalRating==-3&&r.NextSeasonInitialRating==-2),"Extreme/negative Elo missing.");
        Check((await Finalize(f,first)).SnapshotCount==76,"Finalization truncated ranks.");await using var c=Context();
        var live=await c.UserSportRanks.AsNoTracking().Where(r=>r.SportId==f.Group.SportId).ToListAsync();Check(live.All(r=>r.RankTier==RankTierCalculator.Calculate(r.RatingPoints)),"Reset tier mismatch.");
    }
    private async Task Concurrent()
    {
        var f=await Create("race");var p=await Preview(f);var results=await Task.WhenAll(Finalize(f,p),Finalize(f,p));
        Check(results.Count(r=>r.Outcome==SeasonFinalizeOutcome.Finalized)==1&&results.Count(r=>r.Outcome==SeasonFinalizeOutcome.AlreadyFinalized)==1,"Concurrent finalize not serialized.");
        Check(results[0].AuditId==results[1].AuditId&&results[0].ClosedAt==results[1].ClosedAt,"Retry changed durable decision.");
        var state=await State(f.Group.SeasonId);Check((await Finalize(f,p)).Outcome==SeasonFinalizeOutcome.AlreadyFinalized&&await State(f.Group.SeasonId)==state,"CLOSED retry reset twice.");
        // Deleting one owned immutable row simulates privileged storage damage; controlled retry must detect it.
        await using(var c=Context())await c.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM UserSeasonRankResults WHERE SeasonId={f.Group.SeasonId} AND UserId={f.Selected[0]}");
        Check((await Finalize(f,p)).Outcome==SeasonFinalizeOutcome.AuditConflict,"CLOSED retry ignored snapshot corruption.");
    }
    private async Task Boundaries()
    {
        var f=await Create("pendingrace",settled:false);var p=await Preview(f);Check(!p.CandidateGatePassed,"Pending accepted.");
        await using(var c=Context())Check(!(await Matches(c).StartAsync(f.Match,f.Selected,f.Actor)).Success,"CLOSING start accepted.");
        var results=await Task.WhenAll(Finalize(f,p),Task.Run(async()=>{await using var c=Context();return (await Matches(c).RecordResultAsync(f.Match,new(2,0),f.Actor)).Success?new SeasonFinalizeResult(f.Group.SeasonId,f.Group.SportId,SeasonFinalizeOutcome.Finalized):throw new Exception("In-flight result could not settle.");}));
        Check(results[0].Outcome is SeasonFinalizeOutcome.MatchCompletionBlocked or SeasonFinalizeOutcome.StaleEvidence,"Pending race finalized.");
        var fresh=await Preview(f);Check(fresh.CandidateGatePassed,"Settled evidence not ready.");
        var commands=await Task.WhenAll(Finalize(f,fresh),Task.Run(async()=>{await using var c=Context();var v=await new RankSeasonVoidService(c,await Ended(f.Group.SeasonId)).VoidAsync(f.Group.SeasonId,f.Actor,"Owned fixture race");Check(!v.Success,"Nonempty season VOIDED.");return new SeasonFinalizeResult(f.Group.SeasonId,f.Group.SportId,SeasonFinalizeOutcome.MatchCompletionBlocked);}));
        Check(commands[0].Outcome==SeasonFinalizeOutcome.Finalized,"Nonempty finalize/VOID race lost integrity.");
        var boundary=await Create("lifecycleboundary");var boundaryPreview=await Preview(boundary);
        var outsider=await journal.Parents.CreateAsync("newrankactor",[],cs,Path.Combine(folder,"parents.json"),extraUsers:1,initialStatus:RankSeasonStatus.UPCOMING,zeroCounters:true);
        async Task RejectNewRank()
        {
            await using var c=Context();var repository=new UserSportRankRepository(c);
            try{await repository.WithSeasonBarrierAsync(boundary.Group.SportId,false,async()=>{await repository.AddAsync(new(outsider.UserIds[0],boundary.Group.SportId));await repository.SaveChangesAsync();});throw new Exception("NEW_RANK accepted during finalization boundary.");}
            catch(ConflictException){Check(true,"NEW_RANK rejected under shared sport barrier.");}
        }
        async Task ClosingRetry()
        {
            await using var c=Context();var clock=await Ended(boundary.Group.SeasonId);
            try
            {var result=await new SeasonLifecycleService(c,new(c,clock),clock,NullLogger<SeasonLifecycleService>.Instance).AdvanceAsync(boundary.Group.SeasonId,RankSeasonStatus.CLOSING,SeasonLifecycleActor.Manual(boundary.Actor),boundaryPreview.Version);
             Check(result.Code=="AlreadyClosing"&&!result.Changed,"CLOSING retry mutated version.");}
            catch(ConflictException){Check((await Season(boundary.Group.SeasonId)).Status==RankSeasonStatus.CLOSED,"Unexpected lifecycle conflict.");}
        }
        async Task StartRace()
        {await using var c=Context();Check(!(await Matches(c).StartAsync(boundary.Match,boundary.Selected,boundary.Actor)).Success,"New start crossed CLOSING/CLOSED boundary.");}
        var finalizing=Finalize(boundary,boundaryPreview);
        await Task.WhenAll(RejectNewRank(),ClosingRetry(),StartRace(),finalizing);
        Check((await finalizing).Outcome==SeasonFinalizeOutcome.Finalized,"Finalize failed with lifecycle/NEW_RANK/start competitors.");
        await using(var c=Context())Check(!await c.UserSportRanks.AnyAsync(r=>r.SportId==boundary.Group.SportId&&r.UserId==outsider.UserIds[0]),"NEW_RANK escaped closing barrier.");
        var active=await Create("activeclose",close:false);var activePreview=await Preview(active);
        var activeFinalize=Finalize(active,activePreview);
        await using(var c=Context())
        {var clock=await Ended(active.Group.SeasonId);var closed=await new SeasonLifecycleService(c,new(c,clock),clock,NullLogger<SeasonLifecycleService>.Instance)
            .AdvanceAsync(active.Group.SeasonId,RankSeasonStatus.CLOSING,SeasonLifecycleActor.Manual(active.Actor),activePreview.Version);
         Check(closed.Changed&&closed.Status=="CLOSING","Concurrent close did not transition.");}
        Check((await activeFinalize).Outcome is SeasonFinalizeOutcome.InvalidState or SeasonFinalizeOutcome.StaleVersion,"ACTIVE preview finalized across CLOSING transition.");
        Check((await Finalize(active,await Preview(active))).Outcome==SeasonFinalizeOutcome.Finalized,"Fresh preview after close could not finalize.");
        // Hold Sport A in a real MySQL transaction. Sport B must complete before A is released.
        var a=await Create("sportA");var b=await Create("sportB");var ap=await Preview(a);var bp=await Preview(b);
        await using var blocker=Context();await using var tx=await blocker.Database.BeginTransactionAsync();await RankSeasonWriteLock.AcquireAsync(blocker,a.Group.SportId);
        var blocked=Finalize(a,ap);var independent=await Finalize(b,bp).WaitAsync(TimeSpan.FromSeconds(15));Check(independent.Outcome==SeasonFinalizeOutcome.Finalized&&!blocked.IsCompleted,"Independent sport blocked or missing barrier.");
        await tx.RollbackAsync();Check((await blocked).Outcome==SeasonFinalizeOutcome.Finalized,"Sport barrier did not resume.");
    }
    private async Task Faults()
    {
        foreach(var stage in new[]{"after-snapshots","after-reset","before-audit","before-commit"})
        {
            var f=await Create("fault"+stage.Replace("-",""));var p=await Preview(f);var before=await State(f.Group.SeasonId);
            IInterceptor fault=stage=="before-commit"?new CommitFault(false):new SaveFault(stage);
            await using var c=Context(fault);try{await Engine(c,await Ended(f.Group.SeasonId)).FinalizeControlledAsync(f.Group.SeasonId,Command(f,p));throw new Exception("Fault did not fire.");}catch(InjectedFault){Check(!c.ChangeTracker.Entries().Any(),"Rollback leaked tracked mutations.");}
            Check(await State(f.Group.SeasonId)==before,"Fault left partial snapshots/reset/CLOSED/audit: "+stage);
            Check((await Finalize(f,p)).Outcome==SeasonFinalizeOutcome.Finalized,"Retry after rollback failed.");
        }
        var lost=await Create("responselost");var preview=await Preview(lost);
        try{await Finalize(lost,preview,new CommitFault(true));throw new Exception("Lost response fault did not fire.");}catch(Exception e)when(e is InjectedFault or InvalidOperationException){Check((await Season(lost.Group.SeasonId)).Status==RankSeasonStatus.CLOSED,"Commit response loss rolled back durable decision.");}
        var state=await State(lost.Group.SeasonId);Check((await Finalize(lost,preview)).Outcome==SeasonFinalizeOutcome.AlreadyFinalized&&await State(lost.Group.SeasonId)==state,"Response-loss retry changed state.");
    }
    private async Task Audit()
    {
        var f=await Create("audit");var p=await Preview(f);var r=await Finalize(f,p);Check(r.AuditId>0,"Audit not persisted.");
        await using(var c=Context())
        {
            var audit=await c.RankSeasonFinalizationAudits.SingleAsync(a=>a.SeasonId==f.Group.SeasonId);c.Remove(audit);
            try{await c.SaveChangesAsync();throw new Exception("EF deleted immutable audit.");}catch(InvalidOperationException e)when(e.Message.Contains("append-only",StringComparison.OrdinalIgnoreCase)){Check(true,"EF guard.");}
        }
        foreach(var (sql,number) in new[]{("UPDATE RankSeasonFinalizationAudits SET Outcome=Outcome WHERE SeasonId={0}",1644),("INSERT INTO RankSeasonFinalizationAudits(SeasonId,SportId,ActorUserId,PreviousVersion,NewVersion,PolicyId,Outcome,EvidenceFingerprint,SnapshotFingerprint,SnapshotCount,FinalizedAt) SELECT SeasonId,SportId,ActorUserId,PreviousVersion,NewVersion,PolicyId,Outcome,EvidenceFingerprint,SnapshotFingerprint,SnapshotCount,FinalizedAt FROM RankSeasonFinalizationAudits WHERE SeasonId={0}",1062)})
        {await using var c=Context();try{await c.Database.ExecuteSqlRawAsync(sql,f.Group.SeasonId);throw new Exception("DB audit immutability/unique constraint bypassed.");}catch(MySql.Data.MySqlClient.MySqlException e)when(e.Number==number){Check(true,"DB audit constraint.");}}
    }
    private async Task NextSeason()
    {
        var f=await Create("next",carry:true);var p=await Preview(f);await Finalize(f,p);var next=await journal.Parents.AddUpcomingAsync(f.Group.SportId,cs,Path.Combine(folder,"parents.json"));
        var nextSeason=await Season(next);var nextClock=new FixedClock(nextSeason.StartAt.AddSeconds(1));
        await using(var c=Context())await new SeasonEnrollmentService(c,nextClock).ActivateAsync(next);
        await using(var c=Context())
        {var baseline=await c.UserSeasonEnrollments.AsNoTracking().SingleAsync(e=>e.SeasonId==next&&e.UserId==f.Selected[0]);Check(baseline.InitialRating==304&&baseline.BaselineRankedMatches==31&&baseline.BaselineWins==21,"Next-season baseline wrong.");}
        // Play another real, previously unstarted first-round match in the same owned tournament.
        await using(var c=Context())
        {
            var bracket=await new TournamentBracketStore(c).GetBracketAsync(f.Tournament);var m=bracket.SelectMany(x=>x.Matches).First(x=>x.Team1Id==f.Registrations[1]&&x.Team2Id==f.Registrations[6]);
            var players=f.Rosters[1].Concat(f.Rosters[6]).ToArray();Check((await Matches(c,nextClock).StartAsync(m.Id,players,f.Actor)).Success,"Next-season match start failed.");
            Check((await Matches(c,nextClock).RecordResultAsync(m.Id,new(2,0),f.Actor)).Success,"Next-season result failed.");
        }
        var before=await State(f.Group.SeasonId);Check((await Finalize(f,p)).Outcome==SeasonFinalizeOutcome.AlreadyFinalized&&await State(f.Group.SeasonId)==before,"Historical retry incorrectly used later live rank state.");
    }
    private async Task Diagnostics()
    {
        await using var c=Context();var inspection=await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync();
        await File.WriteAllTextAsync(Path.Combine(folder,"fixture-diagnostics.json"),JsonSerializer.Serialize(inspection,FixtureRegistry.Json));
        Check(!inspection.ProductionFinalizeEnabled&&inspection.Sports.Any(s=>s.DataReadiness=="BLOCKED_LEGACY_OR_INCONSISTENT"),"Diagnostics enabled production or promoted missing/legacy evidence.");
    }
    private async Task Performance()
    {
        var f=await Create("measured",additional:52);var watch=Stopwatch.StartNew();var p=await Preview(f);var previewMs=watch.Elapsed.TotalMilliseconds;watch.Restart();var r=await Finalize(f,p);var finalizeMs=watch.Elapsed.TotalMilliseconds;
        Check(p.CandidateGatePassed&&r.Outcome==SeasonFinalizeOutcome.Finalized,"Measured workload invalid.");
        await File.WriteAllTextAsync(Path.Combine(folder,"performance.json"),JsonSerializer.Serialize(new{Status="MEASURED_PARTIAL",Players=p.PlayerCount,BoundMatches=p.CompletedMatchCount,Receipts=4,PreviewMs=previewMs,FinalizeMs=finalizeMs,ProductionPerformancePass=false},FixtureRegistry.Json));
    }
}

internal sealed class InjectedFault:Exception;
internal sealed class PauseAfterSnapshots:SaveChangesInterceptor
{
    public TaskCompletionSource Reached{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release{get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool inserted;
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data,InterceptionResult<int> result,CancellationToken token=default)
    {inserted=data.Context!.ChangeTracker.Entries<UserSeasonRankResult>().Any(e=>e.State==EntityState.Added);return ValueTask.FromResult(result);}
    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData data,int result,CancellationToken token=default)
    {if(inserted){Reached.TrySetResult();await Release.Task.WaitAsync(TimeSpan.FromSeconds(30),token);}return result;}
}
internal sealed class SaveFault(string stage):SaveChangesInterceptor
{
    private bool snapshots,reset;
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData data,InterceptionResult<int> result,CancellationToken token=default)
    {
        if(stage=="before-audit"&&data.Context!.ChangeTracker.Entries<RankSeasonFinalizationAudit>().Any(e=>e.State==EntityState.Added))throw new InjectedFault();
        snapshots=data.Context!.ChangeTracker.Entries<UserSeasonRankResult>().Any(e=>e.State==EntityState.Added);
        reset=data.Context.ChangeTracker.Entries<UserSportRank>().Any(e=>e.State==EntityState.Modified);return ValueTask.FromResult(result);
    }
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData data,int result,CancellationToken token=default)
    {if(stage=="after-snapshots"&&snapshots||stage=="after-reset"&&reset)throw new InjectedFault();return ValueTask.FromResult(result);}
}
internal sealed class CommitFault(bool after):DbTransactionInterceptor
{
    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction tx,TransactionEventData data,InterceptionResult result,CancellationToken token=default)
    {if(!after)throw new InjectedFault();return ValueTask.FromResult(result);}
    public override Task TransactionCommittedAsync(DbTransaction tx,TransactionEndEventData data,CancellationToken token=default)
    {if(after)throw new InjectedFault();return Task.CompletedTask;}
}
