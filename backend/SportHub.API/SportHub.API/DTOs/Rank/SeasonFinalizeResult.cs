namespace SportHub.API.DTOs.Rank;

public enum SeasonFinalizeOutcome
{
    Finalized,
    AlreadyFinalized,
    NotFound,
    InvalidState,
    MatchCompletionBlocked,
    IntegrityConflict,
    Forbidden,
    StaleVersion,
    StaleEvidence,
    ProductionUnavailable,
    AuditConflict
}

public sealed record SeasonFinalizeResult(
    int SeasonId,
    int? SportId,
    SeasonFinalizeOutcome Outcome,
    int SnapshotCount = 0,
    DateTime? ClosedAt = null,
    int? AuditId = null,
    string? EvidenceFingerprint = null)
{
    public string? AuditSource { get; init; }
    public IReadOnlyList<string> Blockers { get; init; } = [];
}
