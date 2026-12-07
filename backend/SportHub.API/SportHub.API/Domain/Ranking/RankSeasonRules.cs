using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Domain.Ranking;

public static class RankSeasonRules
{
    public static void RequireUtc(DateTime value, string parameter)
    {
        if (value.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Season timestamps must be UTC.", parameter);
        }
    }

    public static bool IsOccupying(RankSeasonStatus status) =>
        status is RankSeasonStatus.ACTIVE or RankSeasonStatus.CLOSING;

    // Half-open intervals [StartAt, EndAt) allow adjacent seasons.
    public static bool Overlaps(DateTime start, DateTime end, DateTime otherStart, DateTime otherEnd) =>
        start < otherEnd && otherStart < end;

    public static void ValidateNewSeason(RankSeason candidate, IEnumerable<RankSeason> existing)
    {
        foreach (var season in existing.Where(s => s.SportId == candidate.SportId))
        {
            if (season.SeasonNumber == candidate.SeasonNumber)
            {
                throw new InvalidOperationException("Season number already exists for this sport.");
            }
            if (Overlaps(candidate.StartAt, candidate.EndAt, season.StartAt, season.EndAt))
            {
                throw new InvalidOperationException("Season periods cannot overlap within a sport.");
            }
        }
    }

    public static void ValidateTransition(RankSeasonStatus current, RankSeasonStatus next)
    {
        if (!((current == RankSeasonStatus.UPCOMING && next is RankSeasonStatus.ACTIVE or RankSeasonStatus.VOIDED)
            || (current == RankSeasonStatus.ACTIVE && next == RankSeasonStatus.CLOSING)
            || (current == RankSeasonStatus.CLOSING && next is RankSeasonStatus.CLOSED or RankSeasonStatus.VOIDED)))
        {
            throw new InvalidOperationException($"Invalid season transition: {current} -> {next}.");
        }
    }
}
