using SportHub.API.Domain.Ranking;
using SportHub.API.Enums;

namespace SportHub.API.Entities;

public sealed class RankSeasonLifecycleAudit
{
    private RankSeasonLifecycleAudit() { }
    public RankSeasonLifecycleAudit(
        RankSeason season,
        RankSeasonStatus? previous,
        int previousVersion,
        string source,
        int? actor,
        DateTime now)
    {
        RankSeasonRules.RequireUtc(now, nameof(now));
        var create = previous is null
            && season.Status == RankSeasonStatus.UPCOMING
            && previousVersion == 0
            && season.Version == 1;
        var advance = previous == RankSeasonStatus.UPCOMING
            && season.Status == RankSeasonStatus.ACTIVE
            || previous == RankSeasonStatus.ACTIVE
            && season.Status == RankSeasonStatus.CLOSING;
        if (season.Id <= 0 || (!create && (!advance || season.Version != previousVersion + 1L)) ||
            !(source == "MANUAL" && actor is > 0 || source == "SCHEDULER" && actor is null && !create))
        {
            throw new ArgumentException("Invalid lifecycle audit identity/transition/source.");
        }
        SeasonId = season.Id;
        SportId = season.SportId;
        PreviousStatus = previous?.ToString();
        NewStatus = season.Status.ToString();
        PreviousVersion = previousVersion;
        NewVersion = season.Version;
        Source = source;
        ActorUserId = actor;
        OccurredAt = now;
    }
    public int Id { get; private set; }
    public int SeasonId { get; private set; }
    public int SportId { get; private set; }
    public string? PreviousStatus { get; private set; }
    public string NewStatus { get; private set; } = "";
    public int PreviousVersion { get; private set; }
    public int NewVersion { get; private set; }
    public string Source { get; private set; } = "";
    public int? ActorUserId { get; private set; }
    public DateTime OccurredAt { get; private set; }
}
