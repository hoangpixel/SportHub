using Microsoft.EntityFrameworkCore;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;

namespace SportHub.RankSeasons.Phase8.Verify;

// Phase 9 extends the existing exact-ID/source-only harness. No separate registry or clone path.
internal static class Phase9ReadChecks
{
    public static async Task Run(string cs, string folder, MatchFixtures journal, Phase8Suite suite)
    {
        var g = await journal.Parents.CreateAsync("p9_read65", Enumerable.Repeat(600,65).ToArray(), cs,
            Path.Combine(folder,"parents.json"), extraUsers:1, initialStatus:RankSeasonStatus.ACTIVE);
        await using(var c=suite.Context())
        {
            var reader=new SeasonRankingReader(c);
            var board=await reader.CurrentAsync(g.SportId,4,20,default);
            suite.Check(board.Total==65 && board.Items.Count==5 && board.Items[0].Position==61 && board.Items[0].UserId==g.UserIds[60],"Current pagination/tie order differs.");
            suite.Check(board.Items.All(r=>r.RankedMatches==7 && r.Wins==4 && r.Losses==2 && r.Draws==1 && r.NextSeasonInitialRating is null),"Current counters not season-only.");
            var list=await reader.SeasonsAsync(g.SportId,1,1,default);
            suite.Check(list.Total==1 && list.Items.Single().SportId==g.SportId,"Public Season selection wrong Sport.");
            var mine=await reader.MineAsync(g.UserIds[0],g.SportId,1,10,default);
            suite.Check(mine.Items.Single().Current?.UserId==g.UserIds[0] && mine.Items.Single().Final is null,"Own current history identity/result wrong.");
            suite.Check((await reader.MineAsync(g.UserIds[^1],null,1,10,default)).Total==0,"Own history leaked another user's snapshots.");
        }
        var end=(await suite.Season(g.SeasonId)).EndAt;
        await using(var c=suite.Context())
        {
            await using var tx=await c.Database.BeginTransactionAsync();var s=await c.RankSeasons.SingleAsync(s=>s.Id==g.SeasonId);
            s.TransitionTo(RankSeasonStatus.CLOSING,end);await c.SaveChangesAsync();await tx.CommitAsync();
        }
        await using(var c=suite.Context())
        {
            var board=await new SeasonRankingReader(c).LeaderboardAsync(g.SeasonId,1,20,default);
            suite.Check(board.DataStatus=="PROVISIONAL_CLOSING" && board.Items.All(r=>r.NextSeasonInitialRating is null),"CLOSING exposed final results.");
        }
        // The permissive gate lives only in this verification executable and checks exact fixture ownership.
        await using(var c=suite.Context())
            suite.Check((await new RankSeasonFinalizeService(c,new FixtureMatchCompletionGate(journal.Parents,c),new TestClock(end))
                .FinalizeAsync(g.SeasonId)).Outcome==SportHub.API.DTOs.Rank.SeasonFinalizeOutcome.Finalized,"Fixture-only snapshot setup failed.");
        await using(var c=suite.Context())
        {
            var reader=new SeasonRankingReader(c);var board=await reader.LeaderboardAsync(g.SeasonId,4,20,default);
            suite.Check(board.DataStatus=="FINAL" && board.Total==65 && board.Items.First().Position==61 && board.Items.First().RatingPoints==600 && board.Items.First().NextSeasonInitialRating==300,"Immutable history lost position or page beyond 50.");
            suite.Check((await reader.CurrentAsync(g.SportId,1,20,default)).DataStatus=="NO_CURRENT_SEASON","CLOSED selected as current.");
            var mine=(await reader.MineAsync(g.UserIds[60],g.SportId,1,10,default)).Items.Single();
            suite.Check(mine.Final?.Position==61 && mine.Final.RatingPoints==600 && mine.Current is null && mine.Season.ClosedAt==end,"Profile final snapshot mismatch.");
        }
        var carry=await suite.Group("p9_carry");
        var now=SeasonEnrollmentService.UtcNow(TimeProvider.System);
        await using(var c=suite.Context())
        {
            await using var tx=await c.Database.BeginTransactionAsync();var rank=await c.UserSportRanks.SingleAsync(r=>r.SportId==carry.SportId);
            rank.RankedMatches=20;rank.Wins=10;rank.Losses=8;rank.Draws=2;await c.SaveChangesAsync();
            c.UserSeasonEnrollments.Add(new(carry.SeasonId,2,rank,SeasonEnrollmentSource.LEGACY_CARRY_FORWARD,now));await c.SaveChangesAsync();
            var s=await c.RankSeasons.SingleAsync(s=>s.Id==carry.SeasonId);s.ActivateWithEnrollments(now);await c.SaveChangesAsync();
            rank.RankedMatches+=4;rank.Wins+=2;rank.Losses++;rank.Draws++;await c.SaveChangesAsync();await tx.CommitAsync();
        }
        await using(var c=suite.Context())
        {
            var board=await new SeasonRankingReader(c).CurrentAsync(carry.SportId,1,20,default);var row=board.Items.Single();
            suite.Check((row.RankedMatches,row.Wins,row.Losses,row.Draws)==(4,2,1,1),"Nonzero carry baseline was not subtracted.");
        }
        await using(var c=suite.Context())await c.UserSportRanks.Where(r=>r.SportId==carry.SportId).ExecuteUpdateAsync(s=>s.SetProperty(r=>r.Wins,0));
        await using(var c=suite.Context())
        {
            var board=await new SeasonRankingReader(c).CurrentAsync(carry.SportId,1,20,default);
            suite.Check(board.DataStatus=="BASELINE_OR_PROVENANCE_UNAVAILABLE" && board.Items.Count==0,"Invalid counters became achievements.");
        }
        var legacy=await suite.Group("p9_legacy");
        await using(var c=suite.Context())await c.Database.ExecuteSqlInterpolatedAsync($"UPDATE RankSeasons SET Status='ACTIVE',Version=2 WHERE Id={legacy.SeasonId}");
        await using(var c=suite.Context())
        {
            var reader=new SeasonRankingReader(c);var board=await reader.CurrentAsync(legacy.SportId,1,20,default);
            suite.Check(board.DataStatus=="MISSING_ACTIVATION_PROOF" && board.Items.Count==0,"Legacy missing proof exposed Season counters.");
            suite.Check((await reader.CurrentAsync(legacy.OtherSportId,1,20,default)).DataStatus=="NO_CURRENT_SEASON","UPCOMING selected as current.");
            suite.Check((await reader.LeaderboardAsync(legacy.OtherSeasonId,1,20,default)).DataStatus=="SCHEDULED","UPCOMING fabricated achievement.");
        }
        var empty=await suite.Group("p9_void");await suite.Advance(empty,RankSeasonStatus.ACTIVE,TimeProvider.System);
        var clock=new TestClock((await suite.Season(empty.SeasonId)).EndAt);await suite.Advance(empty,RankSeasonStatus.CLOSING,clock);
        await using(var c=suite.Context())
        {
            var diagnostic=System.Text.Json.JsonSerializer.SerializeToElement(await new RankSeasonAdminReader(c,clock).ReadinessAsync(empty.SeasonId,null,1,1,default));
            suite.Check(diagnostic.GetProperty("EmptyVoidReviewEligible").GetBoolean(),"Empty Season review hint confused finalization blocker with VOID blocker.");
        }
        await using(var c=suite.Context())suite.Check((await new RankSeasonVoidService(c,clock).VoidAsync(empty.SeasonId,empty.UserIds[0],"Phase 9 owned read fixture")).Success,"VOID fixture setup.");
        await using(var c=suite.Context())
        {
            var reader=new SeasonRankingReader(c);var board=await reader.LeaderboardAsync(empty.SeasonId,1,20,default);
            suite.Check(board.DataStatus=="VOIDED_NO_ACHIEVEMENT" && board.Items.Count==0,"VOIDED exposed CLOSED snapshot.");
            var mine=(await reader.MineAsync(empty.UserIds[0],empty.SportId,1,10,default)).Items.Single();
            suite.Check(mine.Final is null && mine.Current is null && mine.DataStatus=="VOIDED_NO_ACHIEVEMENT","VOID profile fabricated final/reset rating.");
        }
    }
}
