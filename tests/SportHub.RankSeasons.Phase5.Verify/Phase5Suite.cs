using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.DTOs.Rank;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase4.Verify;

namespace SportHub.RankSeasons.Phase5.Verify;

internal sealed class Phase5Suite(string cs,string folder,MatchFixtures journal)
{
    public int Assertions { get; private set; }
    private void Check(bool value,string reason){Assertions++;if(!value)throw new Exception(reason);}
    private AppDbContext Context(params IInterceptor[] extra)=>new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(cs)
        .AddInterceptors(new FixtureCommitJournal(journal,folder)).AddInterceptors(extra).Options);
    private static RankedMatchService Matches(AppDbContext c,TimeProvider? clock=null)=>new(c,new(c),new TeamEloPolicyV1(new EloRatingService()),clock??TimeProvider.System);
    private static MatchEvidenceCompletionGate Candidate(AppDbContext c)=>new(c,new(c),Matches(c));
    private static RankSeasonFinalizeService Finalizer(AppDbContext c,ISeasonMatchCompletionGate? gate=null)=>new(c,gate??Candidate(c),TimeProvider.System);
    private Task<FixtureGroup> Group(string name,int[] ratings,int extra=0)=>journal.Parents.CreateAsync(name,ratings,cs,Path.Combine(folder,"parents.json"),extra,RankSeasonStatus.UPCOMING,zeroCounters:true);
    private Task<TournamentFixture> Tournament(string name,bool activate=true)=>new Phase4Suite(cs,folder,journal).Create(name,activate:activate);
    private async Task Activate(int id){await using var c=Context();await new SeasonEnrollmentService(c,TimeProvider.System).ActivateAsync(id);}
    private async Task Close(int id){await using var c=Context();await new RankSeasonRepository(c).TransitionAsync(id,RankSeasonStatus.CLOSING,DateTime.UtcNow);}
    private async Task Reject(Func<Task> call,string reason)
    {try{await call();}catch(Exception e)when(e is ConflictException or ArgumentException or InvalidOperationException){Check(true,reason);return;}throw new Exception(reason);}
    private async Task<bool> Gate(int id,AppDbContext? existing=null)
    {
        if(existing is not null)
        {
            var s=await existing.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==id);
            return await Candidate(existing).IsCompleteAsync(new(s.Id,s.SportId,s.StartAt,s.EndAt,s.Version));
        }
        await using var c=Context();await using var tx=await c.Database.BeginTransactionAsync();
        var season=await c.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==id);
        await RankSeasonWriteLock.AcquireAsync(c,season.SportId);
        return await Candidate(c).IsCompleteAsync(new(season.Id,season.SportId,season.StartAt,season.EndAt,season.Version));
    }
    private async Task Start(TournamentFixture f,int? match=null,int[]? users=null,TimeProvider? clock=null)
    {await using var c=Context();var r=await Matches(c,clock).StartAsync(match??f.Match,users??f.Selected,f.Actor);Check(r.Success,"Start: "+r.Code);}
    private async Task<MatchIntegrationResult> Result(TournamentFixture f,MatchResultCommand command,int? match=null,TimeProvider? clock=null)
    {await using var c=Context();return await Matches(c,clock).RecordResultAsync(match??f.Match,command,f.Actor);}
    private async Task<MatchRecord> Read(int id){await using var c=Context();return (await new MatchIntegrationRepository(c).FindAsync(id,false))!;}
    private async Task<List<MatchHistory>> History(int id){await using var c=Context();return await new MatchIntegrationRepository(c).HistoryAsync(id,default);}
    private async Task<UserSportRank> Rank(int user,int sport){await using var c=Context();return await c.UserSportRanks.AsNoTracking().SingleAsync(r=>r.UserId==user && r.SportId==sport);}
    private async Task<int> ExtraUser(string name)
    {
        await using var c=Context();await using var tx=await c.Database.BeginTransactionAsync();
        var u=new User{Username=journal.Parents.Prefix+"_"+name,Email=journal.Parents.Prefix+"_"+name+"@example.test",PasswordHash="FIXTURE_NOT_A_LOGIN"};
        c.Users.Add(u);await c.SaveChangesAsync();journal.Parents.Users.Add(u.Id,u.Username);journal.Save(folder);await tx.CommitAsync();return u.Id;
    }
    public IEnumerable<(string,Func<Task>)> Cases()
    {
        yield return ("A activation enrolls all 65 ranks atomically",Activation);
        yield return ("B ACTIVE new rank and enrollment share one commit/retry",NewRank);
        yield return ("C concurrent activation/new-rank duplicate uniqueness",ConcurrentEnrollment);
        yield return ("D 600 Elo / 30 legacy counters retained as baseline",LegacyBaseline);
        yield return ("E first receipt anchored to InitialRating",FirstReceipt);
        yield return ("F two matches/equal timestamps ordered by committed sequence",ReceiptChain);
        yield return ("G missing/tampered receipt/sequence/enrollment blocked",Tampering);
        yield return ("H FORFEIT/WALKOVER preserve counters and rating chain",Administrative);
        yield return ("I two Sports activate independently",SportIsolation);
        yield return ("J CLOSING/CLOSED reject enrollment and new ranked results",Closing);
        yield return ("K season-only snapshots/50% reset/cumulative counter preservation",Finalize);
        yield return ("L CLOSED retry never resets twice",FinalizeRetry);
        yield return ("M result/finalize/closing races use Sport barrier",Races);
        yield return ("N activation/enrollment/finalize fault rollback",Rollback);
        yield return ("O existing ACTIVE legacy/zero match seasons fail closed",UnknownLegacy);
        yield return ("P V1 draw/tie-break/registration/frozen roster regression",PolicyRegression);
        yield return ("Q MySQL constraints/immutability/model/runtime default",Constraints);
    }
    private async Task Activation()
    {
        var g=await Group("activation",Enumerable.Range(0,65).Select(i=>300+i).ToArray());
        await using var c=Context();
        Check(await c.UserSeasonEnrollments.CountAsync(e=>e.SeasonId==g.SeasonId)==0,"UPCOMING already enrolled.");
        var before=DateTime.UtcNow;await Activate(g.SeasonId);
        var entries=await c.UserSeasonEnrollments.AsNoTracking().Where(e=>e.SeasonId==g.SeasonId).ToListAsync();
        Check(entries.Count==65 && entries.All(e=>e.EnrollmentSource==SeasonEnrollmentSource.FRESH_START && e.BaselineRankedMatches==0 && e.EnrolledAt>=before.AddMilliseconds(-1) && e.EnrolledAt.Kind==DateTimeKind.Utc),"Activation omitted ranks or backdated enrollment.");
        Check((await c.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==g.SeasonId)).Status==RankSeasonStatus.ACTIVE,"Activation state missing.");
        await Activate(g.SeasonId);Check(await c.UserSeasonEnrollments.CountAsync(e=>e.SeasonId==g.SeasonId)==65,"Activation retry duplicated enrollment.");
    }
    private async Task NewRank()
    {
        var g=await Group("newrank",[350],extra:1);await Activate(g.SeasonId);var user=g.UserIds[1];
        await using var c=Context();var before=DateTime.UtcNow;
        await new UserSportRankService(new UserSportRankRepository(c)).CreateUserSportRankAsync(user,g.SportId);
        var r=await Rank(user,g.SportId);var e=await c.UserSeasonEnrollments.AsNoTracking().SingleAsync(e=>e.SeasonId==g.SeasonId && e.UserId==user);
        Check(e.UserSportRankId==r.Id && e.EnrollmentSource==SeasonEnrollmentSource.NEW_RANK && e.InitialRating==0 && e.EnrolledAt>=before.AddMilliseconds(-1),"New rank enrollment missing/backdated.");
        await new UserSportRankService(new UserSportRankRepository(c)).CreateUserSportRankAsync(user,g.SportId);
        Check(await c.UserSeasonEnrollments.CountAsync(e=>e.SeasonId==g.SeasonId && e.UserId==user)==1,"New-rank retry duplicated enrollment.");
    }
    private async Task ConcurrentEnrollment()
    {
        var g=await Group("duplicates",[350],extra:1);
        await Task.WhenAll(Activate(g.SeasonId),Activate(g.SeasonId));
        async Task Create(){await using var c=Context();await new UserSportRankService(new UserSportRankRepository(c)).CreateUserSportRankAsync(g.UserIds[1],g.SportId);}
        await Task.WhenAll(Create(),Create());
        await using var check=Context();
        Check(await check.UserSportRanks.CountAsync(r=>r.SportId==g.SportId)==2 && await check.UserSeasonEnrollments.CountAsync(e=>e.SeasonId==g.SeasonId)==2,"Concurrent requests omitted/duplicated enrollment.");
        var race=await Group("actcreate",[350],extra:1);
        async Task CreateDuringActivation()
        {await using var c=Context();try{await new UserSportRankService(new UserSportRankRepository(c)).CreateUserSportRankAsync(race.UserIds[1],race.SportId);}catch(ConflictException){}}
        await Task.WhenAll(Activate(race.SeasonId),CreateDuringActivation());
        await using var retry=Context();await new UserSportRankService(new UserSportRankRepository(retry)).CreateUserSportRankAsync(race.UserIds[1],race.SportId);
        Check(await retry.UserSeasonEnrollments.CountAsync(e=>e.SeasonId==race.SeasonId)==2,"Activation/new-rank race lost enrollment.");
    }
    private async Task LegacyBaseline()
    {
        var g=await Group("legacy",[600]);
        await using(var c=Context())await c.UserSportRanks.Where(r=>r.SportId==g.SportId).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RankedMatches,30).SetProperty(r=>r.Wins,20).SetProperty(r=>r.Losses,10).SetProperty(r=>r.Draws,0));
        await Activate(g.SeasonId);await using var read=Context();
        var e=await read.UserSeasonEnrollments.AsNoTracking().SingleAsync(e=>e.SeasonId==g.SeasonId);var r=await Rank(g.UserIds[0],g.SportId);
        Check(e.InitialRating==600 && e.InitialRankTier==RankTier.DIAMOND && e.BaselineRankedMatches==30 && e.BaselineWins==20 && e.BaselineLosses==10 && e.EnrollmentSource==SeasonEnrollmentSource.LEGACY_CARRY_FORWARD,"Legacy baseline fabricated.");
        Check(r.RatingPoints==600 && r.RankedMatches==30 && r.Wins==20 && r.Losses==10,"Activation reset legacy data.");
        await Close(g.SeasonId);Check(!await Gate(g.SeasonId),"Zero-match legacy Season auto-finalized.");
    }
    private async Task FirstReceipt()
    {
        var f=await Tournament("anchor");await Start(f);Check((await Result(f,new(2,0))).Success,"Result failed.");await Close(f.Group.SeasonId);Check(await Gate(f.Group.SeasonId),"Anchored result rejected.");
        var bad=await Tournament("badanchor");
        await using(var c=Context())await c.UserSportRanks.Where(r=>r.SportId==bad.Group.SportId && bad.Selected.Contains(r.UserId)).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RatingPoints,350).SetProperty(r=>r.RankTier,RankTier.GOLD));
        await Start(bad);Check((await Result(bad,new(1,0))).Success,"Tamper fixture result failed.");await Close(bad.Group.SeasonId);
        Check(!await Gate(bad.Group.SeasonId),"First receipt unrelated to InitialRating passed gate.");
    }
    private async Task<TournamentFixture> TwoMatches(string name)
    {
        var f=await Tournament(name);var clock=new FixedClock(SeasonEnrollmentService.UtcNow(TimeProvider.System).AddSeconds(1));
        await Start(f,clock:clock);Check((await Result(f,new(2,0),clock:clock)).Success,"First match failed.");
        var first=await Read(f.Match);var semi=first.NextMatch!.Value;int sibling;
        await using(var c=Context())
        {
            var sql=new MatchIntegrationRepository(c);await c.Database.OpenConnectionAsync();
            await using var q=sql.Command("SELECT id FROM matches WHERE next_match_id=@next AND id<>@first",("@next",semi),("@first",f.Match));
            sibling=Convert.ToInt32(await q.ExecuteScalarAsync());
        }
        var other=await Read(sibling);
        Check((await Result(f,new(Kind:"WALKOVER",ForfeitingTeamId:other.Team2,Reason:"fixture withdrawal"),sibling,clock)).Success,"Sibling walkover failed.");
        var next=await Read(semi);int[] selected;
        await using(var c=Context())
        {
            var roster=await new MatchIntegrationRepository(c).RosterAsync(next,default);
            selected=roster.Where(p=>p.TournamentTeamId==f.Registrations[0]).Take(2).Select(p=>p.UserId)
                .Concat(roster.Where(p=>p.TournamentTeamId!=f.Registrations[0]).Take(1).Select(p=>p.UserId)).ToArray();
        }
        await Start(f,semi,selected,clock);
        Check((await Result(f,new(1,1,TieBreakWinnerTeamId:next.Team1,TieBreakType:"SHOOTOUT"),semi,clock)).Success,"Second draw failed.");
        var second=await Read(semi);
        Check(first.RecordedAt==second.RecordedAt && semi<f.Match && first.ResultSequence==1 && second.ResultSequence==2,"Fixture did not demonstrate timestamp/ID ordering ambiguity.");
        var h1=await History(f.Match);var h2=await History(semi);
        foreach(var user in f.Selected.Take(2))Check(h1.Single(p=>p.UserId==user).After==h2.Single(p=>p.UserId==user).Before,"Receipt chain disconnected.");
        return f;
    }
    private async Task ReceiptChain()
    {var f=await TwoMatches("chain");await Close(f.Group.SeasonId);Check(await Gate(f.Group.SeasonId),"Sequence-based chain rejected equal timestamps.");}
    private async Task Tampering()
    {
        var f=await Tournament("tamper");await Start(f);Check((await Result(f,new(1,0))).Success,"Result failed.");await Close(f.Group.SeasonId);
        await using var c=Context();
        foreach(var sql in new[]{
            $"DELETE FROM match_participants WHERE match_id={f.Match} AND user_id={f.Selected[0]}",
            $"DELETE FROM UserSeasonEnrollments WHERE SeasonId={f.Group.SeasonId} AND UserId={f.Selected[0]}",
            $"UPDATE RankSeasons SET ResultSequence=ResultSequence+1 WHERE Id={f.Group.SeasonId}",
            $"UPDATE UserSportRanks SET RatingPoints=RatingPoints+1 WHERE SportId={f.Group.SportId} AND UserId={f.Group.UserIds[3]}"})
        {
            await using var tx=await c.Database.BeginTransactionAsync();await c.Database.ExecuteSqlRawAsync(sql);
            Check(!await Gate(f.Group.SeasonId,c),"Tampered/missing evidence passed.");await tx.RollbackAsync();c.ChangeTracker.Clear();
        }
        Check(await Gate(f.Group.SeasonId),"Rollback did not restore evidence.");
    }
    private async Task Administrative()
    {
        var f=await Tournament("admin");var before=await Rank(f.Selected[0],f.Group.SportId);
        Check((await Result(f,new(Kind:"WALKOVER",ForfeitingTeamId:f.Registrations[7],Reason:"fixture withdrawal"))).Success,"Walkover failed.");
        var walk=await Read(f.Match);Check(walk.SeasonId is null && walk.ResultSequence is null && (await History(f.Match)).Count==0,"Walkover fabricated rank evidence.");
        var forfeited=await Tournament("forfeit");await Start(forfeited);
        Check((await Result(forfeited,new(Kind:"FORFEIT",ForfeitingTeamId:forfeited.Registrations[7],Reason:"fixture withdrawal"))).Success,"Forfeit failed.");
        await Close(forfeited.Group.SeasonId);Check(await Gate(forfeited.Group.SeasonId),"Forfeit broke baseline chain.");
        var rank=await Rank(forfeited.Selected[0],forfeited.Group.SportId);Check(rank.RankedMatches==0 && rank.Wins==0 && rank.Draws==0 && rank.RatingPoints==300,"Forfeit changed counters/rating.");
        var after=await Rank(f.Selected[0],f.Group.SportId);Check(after.RatingPoints==before.RatingPoints && after.RankedMatches==before.RankedMatches,"Walkover changed counters.");
    }
    private async Task SportIsolation()
    {
        var g=await Group("sports",[350,600]);await Task.WhenAll(Activate(g.SeasonId),Activate(g.OtherSeasonId));
        await using var c=Context();
        Check(await c.UserSeasonEnrollments.CountAsync(e=>e.SeasonId==g.SeasonId && e.SportId==g.SportId)==2 &&
            await c.UserSeasonEnrollments.CountAsync(e=>e.SeasonId==g.OtherSeasonId && e.SportId==g.OtherSportId)==2,"Sport baseline leaked.");
    }
    private async Task Closing()
    {
        var f=await Tournament("states");var user=await ExtraUser("closinguser");await Start(f);await Close(f.Group.SeasonId);
        await using var c=Context();
        await Reject(()=>new UserSportRankService(new UserSportRankRepository(c)).CreateUserSportRankAsync(user,f.Group.SportId),"CLOSING accepted enrollment.");
        Check((await Result(f,new(1,0))).Success,"Bound result rejected CLOSING.");
        Check((await Finalizer(c).FinalizeAsync(f.Group.SeasonId)).Outcome==SeasonFinalizeOutcome.Finalized,"Closing finalize failed.");
        await Reject(()=>new UserSportRankService(new UserSportRankRepository(c)).CreateUserSportRankAsync(user,f.Group.SportId),"CLOSED accepted new rank.");
        var fresh=(await new TournamentBracketStore(c).GetBracketAsync(f.Tournament)).SelectMany(r=>r.Matches).First(m=>m.Team1Id is not null && m.Id!=f.Match);
        Check((await Matches(c).StartAsync(fresh.Id,[f.Group.UserIds[8],f.Group.UserIds[13]],f.Actor)).Code=="ActiveSeasonRequired","CLOSED accepted start.");
    }
    private async Task Finalize()
    {
        var f=await Tournament("snapshot",activate:false);
        await using(var c=Context())
            await c.UserSportRanks.Where(r=>r.SportId==f.Group.SportId && r.UserId==f.Selected[0]).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.RatingPoints,600).SetProperty(r=>r.RankTier,RankTier.DIAMOND).SetProperty(r=>r.RankedMatches,30).SetProperty(r=>r.Wins,20).SetProperty(r=>r.Losses,10));
        await Activate(f.Group.SeasonId);await Start(f);Check((await Result(f,new(2,0))).Success,"Legacy baseline result failed.");
        var before=await Rank(f.Selected[0],f.Group.SportId);
        await Close(f.Group.SeasonId);Check(await Gate(f.Group.SeasonId),"Legacy/carry baseline proof failed.");
        await using var context=Context();var result=await Finalizer(context).FinalizeAsync(f.Group.SeasonId);
        Check(result.Outcome==SeasonFinalizeOutcome.Finalized && result.SnapshotCount==14,"Snapshot omitted enrolled nonplayers.");
        var snapshot=await context.UserSeasonRankResults.AsNoTracking().SingleAsync(r=>r.SeasonId==f.Group.SeasonId && r.UserId==f.Selected[0]);
        var after=await Rank(f.Selected[0],f.Group.SportId);
        Check(snapshot.RankedMatches==1 && snapshot.Wins==1 && snapshot.Losses==0 && snapshot.Draws==0 && snapshot.FinalRating==before.RatingPoints,"Snapshot attributed baseline 30 matches to current Season.");
        Check(after.RatingPoints==SeasonRatingCalculator.Calculate(before.RatingPoints) && after.RankTier==RankTierCalculator.Calculate(after.RatingPoints) &&
            after.RankedMatches==31 && after.Wins==21 && after.Losses==10,"Finalize lost historical counters or reset incorrectly.");
        var reserve=await context.UserSeasonRankResults.SingleAsync(r=>r.SeasonId==f.Group.SeasonId && r.UserId==f.Group.UserIds[3]);
        Check(reserve.RankedMatches==0 && reserve.FinalRating==900,"Nonplayer lacks initial-baseline snapshot.");
        var order=await context.UserSeasonRankResults.Where(r=>r.SeasonId==f.Group.SeasonId).OrderBy(r=>r.FinalPosition).ToListAsync();
        Check(order.Select(r=>r.UserId).SequenceEqual(order.OrderByDescending(r=>r.FinalRating).ThenBy(r=>r.UserId).Select(r=>r.UserId)),"FinalPosition tie ordering changed.");
    }
    private async Task FinalizeRetry()
    {
        var f=await Tournament("retry");await Start(f);Check((await Result(f,new(1,0))).Success,"Result failed.");await Close(f.Group.SeasonId);
        await using var c=Context();var results=await Task.WhenAll(FinalizeOnce(),FinalizeOnce());
        async Task<SeasonFinalizeResult> FinalizeOnce(){await using var cx=Context();return await Finalizer(cx).FinalizeAsync(f.Group.SeasonId);}
        Check(results.Count(r=>r.Outcome==SeasonFinalizeOutcome.Finalized)==1 && results.Count(r=>r.Outcome==SeasonFinalizeOutcome.AlreadyFinalized)==1,"Finalize executed twice.");
        var before=await Rank(f.Selected[0],f.Group.SportId);var count=await c.UserSeasonRankResults.CountAsync(r=>r.SeasonId==f.Group.SeasonId);
        Check((await new RankSeasonFinalizeService(c,new UnavailableSeasonMatchCompletionGate(),TimeProvider.System).FinalizeAsync(f.Group.SeasonId)).Outcome==SeasonFinalizeOutcome.AlreadyFinalized,"CLOSED retry asked gate.");
        var after=await Rank(f.Selected[0],f.Group.SportId);
        Check(after.RatingPoints==before.RatingPoints && after.RankedMatches==before.RankedMatches && await c.UserSeasonRankResults.CountAsync(r=>r.SeasonId==f.Group.SeasonId)==count,"Retry changed snapshots/counters/rating.");
    }
    private async Task Races()
    {
        var f=await Tournament("resultrace");await Start(f);await Close(f.Group.SeasonId);
        await using var owner=Context();var held=new HeldGate(Candidate(owner));
        var finalize=Finalizer(owner,held).FinalizeAsync(f.Group.SeasonId);
        await held.Entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var pending=Result(f,new(1,0));Check(!pending.IsCompleted,"Result bypassed finalizer Sport lock.");
        await using(var other=Context())await new UserSportRankRepository(other).WithSeasonBarrierAsync(f.Group.OtherSportId,false,()=>Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(15));
        held.Release.TrySetResult();
        Check((await finalize).Outcome==SeasonFinalizeOutcome.MatchCompletionBlocked,"Incomplete match was finalized.");
        Check((await pending).Success,"Waiting result did not settle CLOSING.");
        Check((await Finalizer(owner).FinalizeAsync(f.Group.SeasonId)).Outcome==SeasonFinalizeOutcome.Finalized,"Retry finalize after result failed.");
        var race=await Tournament("startact",activate:false);
        async Task<MatchIntegrationResult> RaceStart(){await using var c=Context();return await Matches(c).StartAsync(race.Match,race.Selected,race.Actor);}
        var start=RaceStart();await Activate(race.Group.SeasonId);var initial=await start;
        if(!initial.Success)await Start(race);
        Check((await Read(race.Match)).SeasonId==race.Group.SeasonId,"Activation/start race lost provenance.");
        var g=await Group("closecreate",[350],extra:1);await Activate(g.SeasonId);
        async Task CreateDuringClose(){await using var c=Context();try{await new UserSportRankService(new UserSportRankRepository(c)).CreateUserSportRankAsync(g.UserIds[1],g.SportId);}catch(ConflictException){}}
        await Task.WhenAll(Close(g.SeasonId),CreateDuringClose());
        await using var check=Context();var ranks=await check.UserSportRanks.CountAsync(r=>r.SportId==g.SportId);var enroll=await check.UserSeasonEnrollments.CountAsync(e=>e.SeasonId==g.SeasonId);
        Check(ranks==enroll,"Closing/create race committed rank without enrollment.");
    }
    private async Task Rollback()
    {
        var g=await Group("rollback",[350],extra:1);
        await using(var c=Context(new EnrollmentFault(journal,folder)))
        {
            try{await new SeasonEnrollmentService(c,TimeProvider.System).ActivateAsync(g.SeasonId);throw new Exception("Activation fault not injected.");}catch(InjectedPhase5Fault){}
        }
        await using(var c=Context())
            Check((await c.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==g.SeasonId)).Status==RankSeasonStatus.UPCOMING && !await c.UserSeasonEnrollments.AnyAsync(e=>e.SeasonId==g.SeasonId),"Activation/enrollment partial commit.");
        await Activate(g.SeasonId);
        await using(var c=Context(new EnrollmentFault(journal,folder)))
        {
            try{await new UserSportRankService(new UserSportRankRepository(c)).CreateUserSportRankAsync(g.UserIds[1],g.SportId);throw new Exception("New-rank fault not injected.");}catch(InjectedPhase5Fault){}
        }
        await using(var c=Context())Check(!await c.UserSportRanks.AnyAsync(r=>r.SportId==g.SportId && r.UserId==g.UserIds[1]) && !await c.UserSeasonEnrollments.AnyAsync(e=>e.SeasonId==g.SeasonId && e.UserId==g.UserIds[1]),"New rank/enrollment partial commit.");
        var f=await Tournament("finalfault");await Start(f);Check((await Result(f,new(1,0))).Success,"Result failed.");await Close(f.Group.SeasonId);var before=await Rank(f.Selected[0],f.Group.SportId);
        await using(var c=Context(new SnapshotFault(journal,folder)))
        {try{await Finalizer(c).FinalizeAsync(f.Group.SeasonId);throw new Exception("Finalize fault not injected.");}catch(InjectedPhase5Fault){}}
        await using(var c=Context())Check(!await c.UserSeasonRankResults.AnyAsync(r=>r.SeasonId==f.Group.SeasonId) && (await c.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==f.Group.SeasonId)).Status==RankSeasonStatus.CLOSING,"Snapshot/CLOSED leaked rollback.");
        Check((await Rank(f.Selected[0],f.Group.SportId)).RatingPoints==before.RatingPoints,"Finalize rollback changed rating.");
    }
    private async Task UnknownLegacy()
    {
        var f=await Tournament("unknown");
        await using(var c=Context())await c.UserSeasonEnrollments.Where(e=>e.SeasonId==f.Group.SeasonId).ExecuteDeleteAsync();
        await using(var c=Context())
        {
            Check((await Matches(c).StartAsync(f.Match,f.Selected,f.Actor)).Code=="ValidEnrollmentRequired","Missing enrollment started.");
            await Reject(()=>new SeasonEnrollmentService(c,TimeProvider.System).ActivateAsync(f.Group.SeasonId),"ACTIVE legacy was bootstrapped.");
            await Reject(()=>new UserSportRankService(new UserSportRankRepository(c)).CreateUserSportRankAsync(f.Selected[0],f.Group.SportId),"Rank retry silently repaired missing legacy enrollment.");
        }
        await Close(f.Group.SeasonId);Check(!await Gate(f.Group.SeasonId),"Unknown legacy passed gate.");
        var empty=await Group("empty",[]);await Activate(empty.SeasonId);await Close(empty.SeasonId);
        Check(!await Gate(empty.SeasonId),"Zero matches became sufficient proof.");
        var oldEmpty=await Group("oldempty",[],extra:1);
        await using(var c=Context())
        {
            await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET Status='ACTIVE',Version=2 WHERE Id={oldEmpty.SeasonId}");
            await Reject(()=>new SeasonEnrollmentService(c,TimeProvider.System).ActivateAsync(oldEmpty.SeasonId),"Empty legacy ACTIVE acquired bootstrap proof on retry.");
            await Reject(()=>new UserSportRankService(new UserSportRankRepository(c)).CreateUserSportRankAsync(oldEmpty.UserIds[0],oldEmpty.SportId),"Empty legacy ACTIVE admitted NEW_RANK without bootstrap proof.");
        }
    }
    private async Task PolicyRegression()
    {
        var f=await Tournament("policy");await Start(f);
        Check((await Result(f,new(1,1))).Code=="TieBreakRequired","Draw lost tie-break rule.");
        var request=new MatchResultCommand(1,1,TieBreakWinnerTeamId:f.Registrations[7],TieBreakType:"PENALTIES");
        Check((await Result(f,request)).Success && (await Result(f,request)).Code=="AlreadyProcessed","Draw retry failed.");
        Check((await History(f.Match)).All(p=>p.Result=="DRAW") && (await Read(f.Match)).PolicyId==TeamEloPolicyV1.Identity,"Draw changed policy/outcome.");
        await using var c=Context();
        await Reject(()=>new TournamentRegistrationService(c,new(c),TimeProvider.System).NominateAsync(f.Tournament,f.Registrations[0],[f.Selected[0]],f.Actor),"Approved roster amended.");
        await Close(f.Group.SeasonId);Check(await Gate(f.Group.SeasonId),"V1 draw enrollment proof failed.");
    }
    private async Task Constraints()
    {
        var g=await Group("constraints",[350]);await Activate(g.SeasonId);await Activate(g.OtherSeasonId);
        await using var c=Context();var e=await c.UserSeasonEnrollments.AsNoTracking().SingleAsync(e=>e.SeasonId==g.SeasonId);
        try{await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE UserSeasonEnrollments SET InitialRating=InitialRating+1 WHERE Id={e.Id}");throw new Exception("Enrollment UPDATE allowed.");}catch(MySqlException x)when(x.Number==1644){Check(true,"immutable");}
        try{await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET EnrollmentActivatedAt=EnrollmentActivatedAt+INTERVAL 1 SECOND WHERE Id={g.SeasonId}");throw new Exception("Activation proof UPDATE allowed.");}catch(MySqlException x)when(x.Number==1644){Check(true,"activation immutable");}
        // During UPCOMING, duplicate and composite FKs are exercised without relaxing any trigger.
        var fresh=await Group("fk",[350]);var rank=await Rank(fresh.UserIds[0],fresh.SportId);
        await using(var tx=await c.Database.BeginTransactionAsync())
        {
            c.UserSeasonEnrollments.Add(new(fresh.SeasonId,2,rank,SeasonEnrollmentSource.FRESH_START,SeasonEnrollmentService.UtcNow(TimeProvider.System)));
            await c.SaveChangesAsync();
            c.UserSeasonEnrollments.Add(new(fresh.SeasonId,2,rank,SeasonEnrollmentSource.FRESH_START,SeasonEnrollmentService.UtcNow(TimeProvider.System)));
            try{await c.SaveChangesAsync();throw new Exception("Duplicate enrollment accepted.");}catch(DbUpdateException x)when(x.InnerException is MySqlException{Number:1062}){Check(true,"unique");}
            await tx.RollbackAsync();c.ChangeTracker.Clear();
        }
        foreach(var (tier,wins) in new[]{("IRON",0),("GOLD",-1)})
        {
            try
            {
                await c.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO UserSeasonEnrollments(SeasonId,SportId,UserId,UserSportRankId,ActivationVersion,InitialRating,InitialRankTier,BaselineRankedMatches,BaselineWins,BaselineLosses,BaselineDraws,EnrollmentSource,EnrolledAt,CreatedAt) VALUES({fresh.SeasonId},{fresh.SportId},{rank.UserId},{rank.Id},2,350,{tier},0,{wins},0,0,'FRESH_START',UTC_TIMESTAMP(6),UTC_TIMESTAMP(6))");
                throw new Exception("Invalid baseline tier/counters accepted.");
            }catch(MySqlException x)when(x.Number==3819){Check(true,"tier/counter CHECK");}
        }
        try
        {
            await c.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO UserSeasonEnrollments(SeasonId,SportId,UserId,UserSportRankId,ActivationVersion,InitialRating,InitialRankTier,BaselineRankedMatches,BaselineWins,BaselineLosses,BaselineDraws,EnrollmentSource,EnrolledAt,CreatedAt) VALUES({fresh.OtherSeasonId},{fresh.OtherSportId},{rank.UserId},{rank.Id},2,350,'GOLD',0,0,0,0,'FRESH_START',UTC_TIMESTAMP(6),UTC_TIMESTAMP(6))");
            throw new Exception("Cross-Sport rank accepted.");
        }catch(MySqlException x)when(x.Number==1452){Check(true,"composite FK");}
        Check(!c.Database.HasPendingModelChanges(),"Pending model changes.");
        Check(!await new UnavailableSeasonMatchCompletionGate().IsCompleteAsync(new(g.SeasonId,g.SportId,DateTime.UtcNow,DateTime.UtcNow,2)),"Production gate opened.");
    }
}
internal sealed class FixedClock(DateTime now):TimeProvider { public override DateTimeOffset GetUtcNow()=>new(now); }
internal sealed class InjectedPhase5Fault:Exception;
internal sealed class HeldGate(ISeasonMatchCompletionGate inner):ISeasonMatchCompletionGate
{
    public TaskCompletionSource Entered {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public async Task<bool> IsCompleteAsync(SeasonMatchCompletionRequest s,CancellationToken token=default)
    {var result=await inner.IsCompleteAsync(s,token);Entered.TrySetResult();await Release.Task.WaitAsync(TimeSpan.FromSeconds(20),token);return result;}
}
internal sealed class EnrollmentFault(MatchFixtures journal,string folder):SaveChangesInterceptor
{
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData data,int result,CancellationToken token=default)
    {
        var c=(AppDbContext)data.Context!;
        var entries=c.ChangeTracker.Entries<UserSeasonEnrollment>().Where(e=>e.Entity.Id>0).Select(e=>e.Entity).ToArray();
        if(entries.Length>0)
        {
            foreach(var r in c.ChangeTracker.Entries<UserSportRank>().Select(e=>e.Entity).Where(r=>r.Id>0))
                if(!journal.Parents.Ranks.Contains(new(r.Id,r.UserId,r.SportId)))journal.Parents.Ranks.Add(new(r.Id,r.UserId,r.SportId));
            foreach(var e in entries)journal.Parents.Enrollments.Add(new(e.Id,e.SeasonId,e.UserId));
            journal.Save(folder);throw new InjectedPhase5Fault();
        }
        return ValueTask.FromResult(result);
    }
}
internal sealed class SnapshotFault(MatchFixtures journal,string folder):SaveChangesInterceptor
{
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData data,int result,CancellationToken token=default)
    {
        var entries=data.Context!.ChangeTracker.Entries<UserSeasonRankResult>().Where(e=>e.Entity.Id>0).Select(e=>e.Entity).ToArray();
        if(entries.Length>0)
        {foreach(var e in entries)journal.Parents.Snapshots.Add(new(e.Id,e.SeasonId,e.UserId));journal.Save(folder);throw new InjectedPhase5Fault();}
        return ValueTask.FromResult(result);
    }
}
