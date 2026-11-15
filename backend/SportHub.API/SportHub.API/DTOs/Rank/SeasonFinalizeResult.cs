namespace SportHub.API.DTOs.Rank;

public enum SeasonFinalizeOutcome
{
    Finalized,
    AlreadyFinalized,
    NotFound,
    InvalidState,
    MatchCompletionBlocked,
    IntegrityConflict
}

public sealed record SeasonFinalizeResult(
    int SeasonId,
    int? SportId,
    SeasonFinalizeOutcome Outcome,
    int SnapshotCount = 0,
    DateTime? ClosedAt = null);
