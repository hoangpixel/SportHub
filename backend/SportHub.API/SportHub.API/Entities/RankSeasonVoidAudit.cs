using SportHub.API.Domain.Ranking;

namespace SportHub.API.Entities;

public sealed class RankSeasonVoidAudit
{
    public const string ApprovedPolicy = "EMPTY_SEASON_VOID_V1";
    private RankSeasonVoidAudit() { }
    public RankSeasonVoidAudit(
        RankSeason season,
        int actor,
        string classification,
        string reason,
        DateTime now,
        string fingerprint)
    {
        RankSeasonRules.RequireUtc(now, nameof(now));
        if (actor <= 0 || !season.CanVoidAt(now) ||
            season.Status == Enums.RankSeasonStatus.UPCOMING && classification != "B"
            ||
            classification is not ("A" or "B" or "C")
            || string.IsNullOrWhiteSpace(reason)
            || reason.Trim().Length > 500
            ||
            fingerprint.Length != 64
            || fingerprint.Any(c => !Uri.IsHexDigit(c)))
        {
            throw new ArgumentException("Invalid VOID decision.");
        }
        SeasonId = season.Id;
        SportId = season.SportId;
        ActorUserId = actor;
        PreviousVersion = season.Version;
        PreviousStatus = season.Status.ToString();
        EmptyClassification = classification;
        Reason = reason.Trim();
        VoidedAt = CreatedAt = now;
        EvidenceFingerprint = fingerprint;
    }
    public int Id { get; private set; }
    public int SeasonId { get; private set; }
    public int SportId { get; private set; }
    public int ActorUserId { get; private set; }
    public string PreviousStatus { get; private set; } = "CLOSING";
    public int PreviousVersion { get; private set; }
    public string PolicyId { get; private set; } = ApprovedPolicy;
    public string EmptyClassification { get; private set; } = "";
    public string Reason { get; private set; } = "";
    public DateTime VoidedAt { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public string EvidenceFingerprint { get; private set; } = "";
    public bool Matches(RankSeason s) =>
        s.Status == Enums.RankSeasonStatus.VOIDED
        && s.Id == SeasonId
        && s.SportId == SportId
        &&
        s.Version == PreviousVersion + 1L
        && s.VoidedAt == VoidedAt
        && s.ClosedAt is null
        && VoidedAt >= s.EndAt
        &&
        (PreviousStatus == "CLOSING" && s.EnrollmentActivatedAt is not null
            ||
         PreviousStatus == "UPCOMING"
             && s.EnrollmentActivatedAt is null
             && PreviousVersion == 1
             && EmptyClassification == "B")
        &&
        s.ResultSequence == 0
        && PolicyId == ApprovedPolicy
        &&
        EmptyClassification is "A" or "B" or "C"
        && CreatedAt == VoidedAt
        && !string.IsNullOrWhiteSpace(Reason)
        && Reason.Length <= 500
        &&
        EvidenceFingerprint.Length == 64
        && EvidenceFingerprint.All(Uri.IsHexDigit);
}
