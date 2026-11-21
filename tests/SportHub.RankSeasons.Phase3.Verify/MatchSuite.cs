using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs.Rank;
using SportHub.API.Exceptions;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using SportHub.RankSeasons.Phase2.Verify;

namespace SportHub.RankSeasons.Phase3.Verify;

internal sealed class FixtureRatingPolicy(MatchFixtures fixtures) : IRankedMatchRatingPolicy
{
    public string PolicyId=>fixtures.Parents.Prefix+"_single_player_fixture";
    public TaskCompletionSource? Entered { get; set; }
    public TaskCompletionSource? Release { get; set; }
    public async Task<IReadOnlyDictionary<int,int>?> CalculateAsync(MatchRatingInput input,CancellationToken token=default)
    {
        if(!fixtures.Rows.TryGetValue("matches",out var matches) || !matches.Contains(input.MatchId) ||
            input.Players.Count!=2 || input.Players.Any(p=>!fixtures.Parents.Users.ContainsKey(p.UserId)) ||
            input.Players.Count(p=>p.TournamentTeamId==input.Team1Id)!=1 || input.Players.Count(p=>p.TournamentTeamId==input.Team2Id)!=1) return null;
        var a=input.Players.Single(p=>p.TournamentTeamId==input.Team1Id);
        var b=input.Players.Single(p=>p.TournamentTeamId==input.Team2Id);
        var elo=new EloRatingService().Calculate(a.Rating,b.Rating,input.WinnerId==input.Team1Id);
        Entered?.TrySetResult();
        if(Release is not null) await Release.Task.WaitAsync(token);
        return new Dictionary<int,int>{{a.UserId,elo.DeltaA},{b.UserId,elo.DeltaB}};
    }
}

internal sealed class MatchSuite(string connection,string folder,MatchFixtures fixtures)
{
    public IEnumerable<(string Name,Func<Task> Test)> Cases()
    {
        yield return("A/J/K/N: explicit start, frozen provenance, selected tournament roster, sport isolation",StartAndRoster);
        yield return("B/C/E: season barriers, unranked isolation and CLOSED rejection",Barriers);
        yield return("D/F/H/L/M/P: CLOSING result, receipt, evidence gate and idempotent finalize (fixture policy)",ClosingAndFinalize);
        yield return("G: concurrent result executes once (fixture policy)",ConcurrentResult);
        yield return("I: result/history/Elo/bracket rollback together (fixture policy)",Rollback);
        yield return("O: rank writers wait for Sport lock then respect season barrier",RankBarrier);
        yield return("Q: legacy provenance and bracket reads reject unsafe operations",LegacyAndRuntimePolicy);
    }
    private AppDbContext Context()=>FixtureRegistry.Context(connection);
    private RankedMatchService Service(AppDbContext context,IRankedMatchRatingPolicy? policy=null,MatchIntegrationRepository? repository=null)=>
        new(context,repository??new(context),policy??new FixtureRatingPolicy(fixtures),TimeProvider.System);
    private Task<MatchFixture> Create(string name,bool ranked=true)=>fixtures.CreateAsync(connection,folder,name,ranked);
    private static void Check(bool condition,string message) {if(!condition) throw new InvalidOperationException(message);}
    private async Task<MatchRecord> Read(int id) {await using var context=Context();return (await new MatchIntegrationRepository(context).FindAsync(id,false))!;}
    private async Task<int[]> Ratings(MatchFixture fixture)
    {
        await using var context=Context();
        return await context.UserSportRanks.Where(r=>r.SportId==fixture.Group.SportId).OrderBy(r=>r.UserId).Select(r=>r.RatingPoints).ToArrayAsync();
    }
    private async Task Close(MatchFixture fixture)
    {
        await using var context=Context();
        await new RankSeasonRepository(context).TransitionAsync(fixture.Group.SeasonId,SportHub.API.Enums.RankSeasonStatus.CLOSING,DateTime.UtcNow);
    }
    private async Task<bool> Gate(MatchFixture fixture)
    {
        await using var context=Context();
        await using var transaction=await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await RankSeasonWriteLock.AcquireAsync(context,fixture.Group.SportId);
        var season=await context.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==fixture.Group.SeasonId);
        var repo=new MatchIntegrationRepository(context);
        return await new MatchEvidenceCompletionGate(context,repo,Service(context)).IsCompleteAsync(new(season.Id,season.SportId,season.StartAt,season.EndAt,season.Version));
    }
    private async Task StartAndRoster()
    {
        var fixture=await Create("start");
        await using var context=Context();
        Check(!(await Service(context).StartAsync(fixture.MatchId,[fixture.Players[0],fixture.Group.UserIds[2]],fixture.Actor)).Success,"Current TeamMembers were accepted without tournament roster.");
        Check(!(await Service(context).StartAsync(fixture.MatchId,fixture.Players,fixture.Group.UserIds[2])).Success,"Operator without permission accepted.");
        var result=await Service(context).StartAsync(fixture.MatchId,fixture.Players,fixture.Actor);
        var started=await Read(fixture.MatchId);
        Check(result.Success && started.Status=="IN_PROGRESS" && started.SeasonId==fixture.Group.SeasonId && started.StartVersion==2 &&
            started.StartedAt is not null && started.RosterCount==2,"Start failed to persist season/roster provenance.");
        Check(!(await Service(context).StartAsync(fixture.MatchId,fixture.Players,fixture.Actor)).Success,"Match restarted.");
        await using(var transaction=await context.Database.BeginTransactionAsync())
        {
            try {await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE matches SET rank_season_id={fixture.Group.OtherSeasonId} WHERE id={fixture.MatchId}");throw new Exception("Provenance mutated.");}
            catch(MySql.Data.MySqlClient.MySqlException ex) when(ex.Number==1644){}
            await transaction.RollbackAsync();
        }
        var beforeOther=await context.UserSportRanks.AsNoTracking().Where(r=>r.SportId==fixture.Group.OtherSportId).Select(r=>r.RatingPoints).ToArrayAsync();
        Check((await Service(context).RecordResultAsync(fixture.MatchId,2,1,null,fixture.Actor)).Success,"Fixture result failed.");
        Check((await Ratings(fixture)).SequenceEqual(new[]{366,334,900}),"Wrong users or ratings were updated.");
        var afterOther=await context.UserSportRanks.AsNoTracking().Where(r=>r.SportId==fixture.Group.OtherSportId).Select(r=>r.RatingPoints).ToArrayAsync();
        Check(beforeOther.SequenceEqual(afterOther),"Another sport changed.");
        Check((await new MatchIntegrationRepository(context).HistoryAsync(fixture.MatchId)).Count==2,"History included a nonparticipant.");
    }
    private async Task Barriers()
    {
        var closing=await Create("barrier");
        await Close(closing);
        await using(var context=Context()) Check(!(await Service(context).StartAsync(closing.MatchId,closing.Players,closing.Actor)).Success,"CLOSING start accepted.");
        // A fixture-only completed-empty season demonstrates CLOSED rejects new start/result.
        await using(var context=Context())
        {
            await using var transaction=await context.Database.BeginTransactionAsync();
            await RankSeasonWriteLock.AcquireAsync(context,closing.Group.SportId);
            var season=await context.RankSeasons.SingleAsync(s=>s.Id==closing.Group.SeasonId);
            season.TransitionTo(SportHub.API.Enums.RankSeasonStatus.CLOSED,DateTime.UtcNow);
            await context.SaveChangesAsync(); await transaction.CommitAsync();
        }
        await using(var context=Context())
        {
            Check(!(await Service(context).StartAsync(closing.MatchId,closing.Players,closing.Actor)).Success,"CLOSED start accepted.");
        }
        var active=await Create("closedres");
        await using(var context=Context()) Check((await Service(context).StartAsync(active.MatchId,active.Players,active.Actor)).Success,"Start failed.");
        await Close(active);
        await using(var context=Context())
        {
            var season=await context.RankSeasons.SingleAsync(s=>s.Id==active.Group.SeasonId);
            season.TransitionTo(SportHub.API.Enums.RankSeasonStatus.CLOSED,DateTime.UtcNow);
            await context.SaveChangesAsync();
            Check(!(await Service(context).RecordResultAsync(active.MatchId,1,0,null,active.Actor)).Success,"CLOSED Elo accepted.");
        }
        Check((await Ratings(active)).SequenceEqual(new[]{350,350,900}),"Rejected result changed Elo.");
        var unranked=await Create("unranked",false);
        await using(var context=Context())
        {
            Check((await Service(context).StartAsync(unranked.MatchId,unranked.Players,unranked.Actor)).Success,"Unranked start failed.");
            Check((await Service(context,new UnapprovedRankedMatchRatingPolicy()).RecordResultAsync(unranked.MatchId,1,0,null,unranked.Actor)).Success,"Unranked result required Elo policy.");
        }
        var unrankedMatch=await Read(unranked.MatchId);
        Check(unrankedMatch.SeasonId is null && unrankedMatch.ProcessedAt is null && (await Ratings(unranked)).SequenceEqual(new[]{350,350,900}),"Unranked match changed rank.");
    }
    private async Task ClosingAndFinalize()
    {
        var fixture=await Create("closing");
        await using(var context=Context()) Check((await Service(context).StartAsync(fixture.MatchId,fixture.Players,fixture.Actor)).Success,"Start failed.");
        await Close(fixture);
        Check(!await Gate(fixture),"Pending match passed gate.");
        await using(var context=Context())
        {
            var processed=await Service(context).RecordResultAsync(fixture.MatchId,1,0,null,fixture.Actor);
            Check(processed.Success,"Match started in ACTIVE could not finish in CLOSING.");
            var retry=await Service(context,new UnapprovedRankedMatchRatingPolicy()).RecordResultAsync(fixture.MatchId,1,0,null,fixture.Actor);
            Check(retry.Code=="AlreadyProcessed","Committed retry was reprocessed.");
            Check(!(await Service(context).RecordResultAsync(fixture.MatchId,0,1,null,fixture.Actor)).Success,"Changed score was accepted.");
        }
        Check((await Ratings(fixture)).SequenceEqual(new[]{366,334,900}),"Result retry changed Elo.");
        // Corrupt only this transaction's fixture history, then restore via rollback.
        await using(var context=Context())
        await using(var transaction=await context.Database.BeginTransactionAsync())
        {
            await RankSeasonWriteLock.AcquireAsync(context,fixture.Group.SportId);
            await context.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM match_participants WHERE match_id={fixture.MatchId} AND user_id={fixture.Players[0]}");
            var season=await context.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==fixture.Group.SeasonId);
            Check(!await new MatchEvidenceCompletionGate(context,new(context),Service(context)).IsCompleteAsync(new(season.Id,season.SportId,season.StartAt,season.EndAt,season.Version)),"Missing receipt passed the evidence gate.");
            await transaction.RollbackAsync();
        }
        Check(await Gate(fixture),"Complete fixture evidence did not pass gate.");
        await using(var context=Context())
        await using(var transaction=await context.Database.BeginTransactionAsync())
        {
            await RankSeasonWriteLock.AcquireAsync(context,fixture.Group.SportId);
            var user=fixture.Players[0];
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE UserSportRanks SET RankedMatches=RankedMatches+1 WHERE UserId={user} AND SportId={fixture.Group.SportId}");
            var season=await context.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==fixture.Group.SeasonId);
            Check(!await new MatchEvidenceCompletionGate(context,new(context),Service(context)).IsCompleteAsync(new(season.Id,season.SportId,season.StartAt,season.EndAt,season.Version)),
                "Unaccounted ranked statistics passed the evidence gate.");
            await transaction.RollbackAsync();
        }
        await using(var context=Context())
        await using(var transaction=await context.Database.BeginTransactionAsync())
        {
            await RankSeasonWriteLock.AcquireAsync(context,fixture.Group.SportId);
            var repo=new MatchIntegrationRepository(context);
            await repo.ExecuteAsync("INSERT INTO matches(tournament_id,round_id,match_number,rating_processed_at) VALUES(@t,@r,99,UTC_TIMESTAMP(6))",
                ("@t",fixture.TournamentId),("@r",fixture.RoundId));
            await using(var id=repo.Command("SELECT LAST_INSERT_ID()")) fixtures.Add("matches",Convert.ToInt32(await id.ExecuteScalarAsync()));
            fixtures.Save(folder);
            var season=await context.RankSeasons.AsNoTracking().SingleAsync(s=>s.Id==fixture.Group.SeasonId);
            Check(!await new MatchEvidenceCompletionGate(context,repo,Service(context)).IsCompleteAsync(new(season.Id,season.SportId,season.StartAt,season.EndAt,season.Version)),
                "A processed marker without season/history was ignored.");
            await transaction.RollbackAsync();
        }
        await using(var context=Context())
        {
            var repo=new MatchIntegrationRepository(context);
            var service=Service(context);
            var finalize=new RankSeasonFinalizeService(context,new MatchEvidenceCompletionGate(context,repo,service),TimeProvider.System);
            Check((await finalize.FinalizeAsync(fixture.Group.SeasonId)).Outcome==SeasonFinalizeOutcome.Finalized,"Evidence-gated finalize failed.");
            Check((await finalize.FinalizeAsync(fixture.Group.SeasonId)).Outcome==SeasonFinalizeOutcome.AlreadyFinalized,"Finalize reset twice.");
        }
        Check((await Ratings(fixture)).SequenceEqual(new[]{183,167,450}),"Finalize did not preserve integrated match result exactly once.");
    }
    private async Task ConcurrentResult()
    {
        var fixture=await Create("concurrent");
        await using(var context=Context()) Check((await Service(context).StartAsync(fixture.MatchId,fixture.Players,fixture.Actor)).Success,"Start failed.");
        var policy=new FixtureRatingPolicy(fixtures){Entered=new(TaskCreationOptions.RunContinuationsAsynchronously),Release=new(TaskCreationOptions.RunContinuationsAsynchronously)};
        await using var firstContext=Context(); await using var secondContext=Context();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var first=Service(firstContext,policy).RecordResultAsync(fixture.MatchId,1,0,null,fixture.Actor,timeout.Token);
        await policy.Entered.Task.WaitAsync(timeout.Token);
        var second=Service(secondContext).RecordResultAsync(fixture.MatchId,1,0,null,fixture.Actor,timeout.Token);
        policy.Release.SetResult();
        var results=await Task.WhenAll(first,second);
        Check(results.All(r=>r.Success) && results.Count(r=>r.Code=="Processed")==1 && results.Count(r=>r.Code=="AlreadyProcessed")==1,"Concurrent double processing.");
        Check((await Ratings(fixture)).SequenceEqual(new[]{366,334,900}),"Concurrent Elo doubled.");
    }
    private async Task Rollback()
    {
        var fixture=await Create("rollback");
        int nextId;
        await using(var context=Context())
        await using(var transaction=await context.Database.BeginTransactionAsync())
        {
            var repo=new MatchIntegrationRepository(context);
            await repo.ExecuteAsync("INSERT INTO matches(tournament_id,round_id,match_number) VALUES(@t,@r,2)",("@t",fixture.TournamentId),("@r",fixture.RoundId));
            await using(var id=repo.Command("SELECT LAST_INSERT_ID()")) nextId=Convert.ToInt32(await id.ExecuteScalarAsync());
            fixtures.Add("matches",nextId);fixtures.Save(folder);
            await repo.ExecuteAsync("UPDATE matches SET next_match_id=@next,next_match_slot='TEAM1' WHERE id=@id",("@next",nextId),("@id",fixture.MatchId));
            await transaction.CommitAsync();
        }
        await using(var context=Context()) Check((await Service(context).StartAsync(fixture.MatchId,fixture.Players,fixture.Actor)).Success,"Start failed.");
        await using(var context=Context())
        {
            var failing=new FailAfterResult(context);
            try {await Service(context,repository:failing).RecordResultAsync(fixture.MatchId,1,0,null,fixture.Actor);throw new Exception("Fault did not fire.");}
            catch(InjectedMatchFault){}
            Check(!context.ChangeTracker.Entries().Any(),"Failed Elo remained tracked.");
        }
        var match=await Read(fixture.MatchId);
        Check((await Read(nextId)).Team1 is null,"Bracket advance survived rollback.");
        await using(var context=Context())
        {
            Check(match.Status=="IN_PROGRESS" && match.ProcessedAt is null && match.RecordedAt is null &&
                (await new MatchIntegrationRepository(context).HistoryAsync(match.Id)).All(p=>p.Result=="PENDING" && p.Before is null),"Match/history partially committed.");
            Check((await Ratings(fixture)).SequenceEqual(new[]{350,350,900}),"Elo did not roll back.");
            Check((await Service(context).RecordResultAsync(match.Id,1,0,null,fixture.Actor)).Success,"Retry after rollback failed.");
        }
        Check((await Read(nextId)).Team1==fixture.Team1,"Bracket winner was not advanced on successful retry.");
    }
    private async Task RankBarrier()
    {
        var fixture=await Create("ranklock");
        await using(var context=Context())
        {
            Check((await Service(context).StartAsync(fixture.MatchId,fixture.Players,fixture.Actor)).Success,"Start failed.");
            Check((await Service(context).RecordResultAsync(fixture.MatchId,1,0,null,fixture.Actor)).Success,"Result failed.");
        }
        await Close(fixture);
        await using var owner=Context();
        var gate=new HeldEvidenceGate(new MatchEvidenceCompletionGate(owner,new(owner),Service(owner)));
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var finalize=new RankSeasonFinalizeService(owner,gate,TimeProvider.System).FinalizeAsync(fixture.Group.SeasonId,timeout.Token);
        await gate.Entered.Task.WaitAsync(timeout.Token);
        await using var writer=Context();
        var service=new UserSportRankService(new UserSportRankRepository(writer));
        var manual=service.ApplyEloChangeAsync(fixture.Actor,fixture.Group.SportId,32);
        await using(var otherSport=Context())
            await new UserSportRankRepository(otherSport).WithSeasonBarrierAsync(fixture.Group.OtherSportId,false,()=>Task.CompletedTask).WaitAsync(timeout.Token);
        Check(!finalize.IsCompleted,"Finalize did not retain its Sport lock.");
        gate.Release.SetResult();
        Check((await finalize).Outcome==SeasonFinalizeOutcome.Finalized,"Finalize failed during writer race.");
        try {await manual;throw new Exception("Manual Elo bypassed lock/season provenance.");} catch(ConflictException){}
        try {await service.CreateUserSportRankAsync(fixture.Actor,fixture.Group.SportId);throw new Exception("Rank registration bypassed CLOSING.");} catch(ConflictException){}
        Check((await Ratings(fixture)).SequenceEqual(new[]{183,167,450}),"Writer crossed finalize and changed the next season baseline.");
    }
    private async Task LegacyAndRuntimePolicy()
    {
        var fixture=await Create("runtime");
        await using(var context=Context())
        {
            Check((await Service(context).StartAsync(fixture.MatchId,fixture.Players,fixture.Actor)).Success,"Start failed.");
            var result=await new TournamentBracketStore(context,Service(context,new UnapprovedRankedMatchRatingPolicy())).RecordResultAsync(fixture.MatchId,1,0,null,fixture.Actor);
            Check(!result.Success && result.ErrorMessage=="RankedRatingPolicyUnapproved","Runtime reported ranked success without Elo policy.");
            Check((await new TournamentBracketStore(context).GetBracketAsync(fixture.TournamentId)).Count==1,"Bracket read regression.");
            Check((await Service(context).RecordResultAsync(fixture.MatchId,1,1,fixture.Team1,fixture.Actor)).Code=="TieBreakRequired","Draw advanced without separate tie-break audit.");
        }
        Check((await Read(fixture.MatchId)).Status=="IN_PROGRESS" && (await Ratings(fixture)).SequenceEqual(new[]{350,350,900}),"Blocked runtime wrote a partial result.");
        await Close(fixture);
        Check(!await Gate(fixture),"Unprocessed runtime match passed gate.");
        var legacy=await Create("legacy");
        await using(var context=Context())
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE matches SET status='IN_PROGRESS',actual_start_at=UTC_TIMESTAMP(6) WHERE id={legacy.MatchId}");
            Check(!(await Service(context).RecordResultAsync(legacy.MatchId,1,0,null,legacy.Actor)).Success,"Legacy result was attached to a season automatically.");
        }
        await Close(legacy);
        Check(!await Gate(legacy),"Legacy provenance was ignored by gate.");
        var wrong=await Create("wrongsport");
        await using(var context=Context())
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE matches SET status='IN_PROGRESS',actual_start_at=UTC_TIMESTAMP(6),rank_season_id={wrong.Group.OtherSeasonId},rank_season_version=2,started_by={wrong.Actor},start_roster_count=2 WHERE id={wrong.MatchId}");
            Check((await Service(context).RecordResultAsync(wrong.MatchId,1,0,null,wrong.Actor)).Code=="InvalidOrClosedSeason","Wrong Sport season was accepted.");
            await new RankSeasonRepository(context).TransitionAsync(wrong.Group.OtherSeasonId,SportHub.API.Enums.RankSeasonStatus.CLOSING,DateTime.UtcNow);
        }
        var other=wrong with {Group=wrong.Group with{SportId=wrong.Group.OtherSportId,SeasonId=wrong.Group.OtherSeasonId}};
        Check(!await Gate(other),"Wrong Sport match passed the gate.");
    }
}

internal sealed class InjectedMatchFault:Exception;
internal sealed class HeldEvidenceGate(ISeasonMatchCompletionGate inner):ISeasonMatchCompletionGate
{
    public TaskCompletionSource Entered {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
    public async Task<bool> IsCompleteAsync(SeasonMatchCompletionRequest season,CancellationToken token=default)
    {
        var ready=await inner.IsCompleteAsync(season,token);
        Entered.TrySetResult();
        await Release.Task.WaitAsync(token);
        return ready;
    }
}
internal sealed class FailAfterResult(AppDbContext context):MatchIntegrationRepository(context)
{
    public override async Task ExecuteAsync(string sql,params (string Name,object? Value)[] parameters)
    {
        await base.ExecuteAsync(sql,parameters);
        if(sql.Contains("SET tournament_team1_id=")) throw new InjectedMatchFault();
    }
}
