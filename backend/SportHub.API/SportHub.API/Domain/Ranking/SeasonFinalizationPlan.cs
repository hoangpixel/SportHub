using SportHub.API.Entities;

namespace SportHub.API.Domain.Ranking;

/// <summary>Captures all original values before any reset; contains no persistence or Match assumptions.</summary>
public sealed class SeasonFinalizationPlan
{
    private readonly IReadOnlyList<UserSportRank> ranks;
    private readonly DateTime archivedAt;
    private readonly bool preserveCounters;
    public IReadOnlyList<UserSeasonRankResult> Snapshots { get; }

    private SeasonFinalizationPlan(IReadOnlyList<UserSportRank> ranks,
        IReadOnlyList<UserSeasonRankResult> snapshots, DateTime archivedAt, bool preserveCounters = false)
    {
        this.ranks = ranks;
        Snapshots = snapshots;
        this.archivedAt = archivedAt;
        this.preserveCounters = preserveCounters;
    }

    public static SeasonFinalizationPlan Create(int seasonId, int sportId,
        IEnumerable<UserSportRank> source, DateTime archivedAt)
    {
        RankSeasonRules.RequireUtc(archivedAt, nameof(archivedAt));
        if (seasonId <= 0 || sportId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seasonId));
        }
        var ranks = source.OrderByDescending(r => r.RatingPoints).ThenBy(r => r.UserId).ToArray();
        if (ranks.Any(r => r.SportId != sportId) || ranks
            .Select(r => r.UserId)
            .Distinct()
            .Count() != ranks.Length)
        {
            throw new ArgumentException("Ranks must belong to this Sport with one row per user.", nameof(source));
        }
        var snapshots = ranks.Select((rank, index) => new UserSeasonRankResult(
            seasonId, rank.UserId, rank.RatingPoints, rank.RankTier, index + 1,
            rank.RankedMatches, rank.Wins, rank.Losses, rank.Draws, archivedAt)).ToArray();
        return new(ranks, snapshots, archivedAt);
    }

    public static SeasonFinalizationPlan Create(RankSeason season, IEnumerable<UserSportRank> source,
        IReadOnlyList<UserSeasonEnrollment> enrollments, DateTime archivedAt)
    {
        RankSeasonRules.RequireUtc(archivedAt, nameof(archivedAt));
        var ranks = source.OrderByDescending(r => r.RatingPoints).ThenBy(r => r.UserId).ToArray();
        if (enrollments.Count != ranks.Length || ranks
            .Select(r => r.UserId)
            .Distinct()
            .Count() != ranks.Length ||
            ranks.Any(r => enrollments.Count(e => e.Matches(season, r)) != 1))
        {
            throw new ArgumentException("Every finalized rank requires one valid Season enrollment.");
        }
        var snapshots = ranks.Select((r, index) =>
        {
            var e = enrollments.Single(e => e.UserId == r.UserId);
            return new UserSeasonRankResult(season.Id, r.UserId, r.RatingPoints, r.RankTier, index + 1,
                checked(r.RankedMatches - e.BaselineRankedMatches), checked(r.Wins - e.BaselineWins),
                checked(r.Losses - e.BaselineLosses), checked(r.Draws - e.BaselineDraws), archivedAt);
        }).ToArray();
        // Rank counters retain cumulative totals. Immutable snapshots expose season-only statistics.
        return new(ranks, snapshots, archivedAt, preserveCounters: true);
    }

    public void ApplyResets()
    {
        for (var index = 0; index < ranks.Count; index++)
        {
            var rank = ranks[index];
            rank.RatingPoints = Snapshots[index].NextSeasonInitialRating;
            rank.RankTier = RankTierCalculator.Calculate(rank.RatingPoints);
            if (!preserveCounters)
            {
                rank.RankedMatches = rank.Wins = rank.Losses = rank.Draws = 0;
            }
            rank.UpdatedAt = archivedAt;
        }
    }
}
