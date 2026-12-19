using SportHub.API.Domain.Ranking;
using SportHub.API.Enums;

namespace SportHub.API.Entities;

public sealed class UserSeasonRankResult
{
    private UserSeasonRankResult() { }

    public UserSeasonRankResult(int seasonId, int userId, int finalRating, RankTier finalTier,
        int finalPosition, int rankedMatches, int wins, int losses, int draws, DateTime archivedAt)
    {
        if (seasonId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seasonId));
        }
        if (userId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(userId));
        }
        if (finalPosition <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(finalPosition));
        }
        if (rankedMatches < 0 || wins < 0 || losses < 0 || draws < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(rankedMatches), "Match counters cannot be negative.");
        }
        if (!Enum.IsDefined(finalTier))
        {
            throw new ArgumentOutOfRangeException(nameof(finalTier));
        }
        RankSeasonRules.RequireUtc(archivedAt, nameof(archivedAt));
        SeasonId = seasonId;
        UserId = userId;
        FinalRating = finalRating;
        FinalTier = finalTier;
        FinalPosition = finalPosition;
        RankedMatches = rankedMatches;
        Wins = wins;
        Losses = losses;
        Draws = draws;
        NextSeasonInitialRating = SeasonRatingCalculator.Calculate(finalRating);
        ArchivedAt = archivedAt;
    }

    public int Id { get; private set; }
    public int SeasonId { get; private set; }
    public int UserId { get; private set; }
    public int FinalRating { get; private set; }
    public RankTier FinalTier { get; private set; }
    public int FinalPosition { get; private set; }
    public int RankedMatches { get; private set; }
    public int Wins { get; private set; }
    public int Losses { get; private set; }
    public int Draws { get; private set; }
    public int NextSeasonInitialRating { get; private set; }
    public DateTime ArchivedAt { get; private set; }
    public RankSeason? Season { get; private set; }
    public User? User { get; private set; }
}
