using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Repositories;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;

namespace SportHub.RankSeasons.Phase5.Verify;

internal static class Phase5Evidence
{
    public static async Task SaveAsync(string cs,MatchFixtures journal,string folder)
    {
        await using var c=FixtureRegistry.Context(cs);
        var users=journal.Parents.Users.Keys.ToArray();var seasons=journal.Parents.Seasons.Keys.ToArray();var ranks=journal.Parents.Ranks.Select(r=>r.Id).ToArray();
        var enrollment=await c.UserSeasonEnrollments.AsNoTracking().Where(e=>seasons.Contains(e.SeasonId) && users.Contains(e.UserId))
            .Select(e=>new{e.Id,e.SeasonId,e.SportId,e.UserId,e.UserSportRankId,e.ActivationVersion,e.InitialRating,
                InitialTier=e.InitialRankTier.ToString(),e.BaselineRankedMatches,e.BaselineWins,e.BaselineLosses,e.BaselineDraws,
                Source=e.EnrollmentSource.ToString(),e.EnrolledAt,e.CreatedAt}).ToArrayAsync();
        var live=await c.UserSportRanks.AsNoTracking().Where(r=>ranks.Contains(r.Id)).Select(r=>new{r.Id,r.UserId,r.SportId,r.RatingPoints,Tier=r.RankTier.ToString(),r.RankedMatches,r.Wins,r.Losses,r.Draws}).ToArrayAsync();
        var archived=await c.UserSeasonRankResults.AsNoTracking().Where(r=>seasons.Contains(r.SeasonId) && users.Contains(r.UserId))
            .Select(r=>new{r.Id,r.SeasonId,r.UserId,r.FinalRating,r.FinalPosition,r.RankedMatches,r.Wins,r.Losses,r.Draws,r.NextSeasonInitialRating,r.ArchivedAt}).ToArrayAsync();
        var states=await c.RankSeasons.AsNoTracking().Where(s=>seasons.Contains(s.Id)).Select(s=>new{s.Id,s.SportId,Status=s.Status.ToString(),s.Version,s.EnrollmentActivatedAt,s.ResultSequence,s.ClosedAt}).ToArrayAsync();
        var matches=new List<object>();var store=new MatchIntegrationRepository(c);
        foreach(var id in journal.Rows.GetValueOrDefault("matches")??[])
            matches.Add(new{Match=await store.FindAsync(id,false),Participants=await store.HistoryAsync(id)});
        await File.WriteAllTextAsync(Path.Combine(folder,"enrollment-receipt-evidence.json"),JsonSerializer.Serialize(new{journal.Parents.Prefix,Seasons=states,Enrollments=enrollment,Ranks=live,Snapshots=archived,Matches=matches},FixtureRegistry.Json));
    }
}
