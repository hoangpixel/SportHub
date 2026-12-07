using SportHub.API.Domain.Ranking;

namespace SportHub.API.Entities;

public sealed class RankSeasonFinalizationAudit
{
    public const string Policy = "RANK_SEASON_FINALIZATION_V1";
    private RankSeasonFinalizationAudit() { }
    public RankSeasonFinalizationAudit(
        int seasonId,
        int sportId,
        int? actor,
        int previousVersion,
        string evidence,
        string snapshots,
        int count,
        DateTime finalizedAt)
    {
        RankSeasonRules.RequireUtc(finalizedAt, nameof(finalizedAt));
        if (seasonId <= 0
            || sportId <= 0
            || actor is <= 0
            || previousVersion <= 0
            || previousVersion == int.MaxValue
            || count <= 0
            || !ValidHash(evidence)
            || !ValidHash(snapshots))
        {
            throw new ArgumentException("Invalid finalization decision.");
        }
        SeasonId = seasonId;
        SportId = sportId;
        ActorUserId = actor;
        PreviousVersion = previousVersion;
        NewVersion = checked(previousVersion + 1);
        Source = actor.HasValue ? "MANUAL" : "SCHEDULER";
        EvidenceFingerprint = evidence.ToUpperInvariant();
        SnapshotFingerprint = snapshots.ToUpperInvariant();
        SnapshotCount = count;
        FinalizedAt = finalizedAt;
    }
    public static bool ValidHash(string? value) => value?.Length == 64 && value.All(Uri.IsHexDigit);
    public int Id { get; private set; }
    public int SeasonId { get; private set; }
    public int SportId { get; private set; }
    public int? ActorUserId { get; private set; }
    public string Source { get; private set; } = "MANUAL";
    public int PreviousVersion { get; private set; }
    public int NewVersion { get; private set; }
    public string PolicyId { get; private set; } = Policy;
    public string Outcome { get; private set; } = "FINALIZED";
    public string EvidenceFingerprint { get; private set; } = "";
    public string SnapshotFingerprint { get; private set; } = "";
    public int SnapshotCount { get; private set; }
    public DateTime FinalizedAt { get; private set; }
}
