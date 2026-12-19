using System.Text.Json.Serialization;

namespace SportHub.API.Domain.Ranking;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DiagnosticCode
{
    CLEAN, LEGACY_BASELINE_OBSERVED, MISSING_ACTIVATION_PROOF, MISSING_ENROLLMENT,
    MISSING_SEASON_PROVENANCE, MISSING_RESULT_SEQUENCE, RECEIPT_CHAIN_MISMATCH,
    COUNTER_BASELINE_MISMATCH, WRONG_SPORT_OR_ROSTER, EMPTY_SEASON, UNKNOWN_OR_UNVERIFIABLE,
    PENDING_MATCH, NOT_YET_ACTIVATED, SNAPSHOT_MISMATCH, VOIDED_WITHOUT_RESET, VOID_AUDIT_MISMATCH
}
public sealed record DiagnosticFinding(DiagnosticCode Code, string Detail, bool BlocksEvidence = true);

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SeasonActivity
{
    A_ENROLLED_NO_STARTED_MATCH, B_NO_ENROLLMENT_NO_STARTED_MATCH, C_WALKOVERS_ONLY_OBSERVED,
    D_PENDING_OR_UNBOUND_ACTIVITY, E_FORFEIT_ONLY_WITH_STARTED_MATCH, RANKED_ACTIVITY
}
public static class EmptySeasonSafety
{
    public static SeasonActivity Classify(
        int enrollments,
        int boundMatches,
        int pendingMatches,
        int observedWalkovers,
        int completedForfeits)
    {
        if (new[]
        {
            enrollments,
            boundMatches,
            pendingMatches,
            observedWalkovers,
            completedForfeits
        }.Any(n => n < 0) || completedForfeits > boundMatches)
        {
            throw new ArgumentException("Activity counts must be consistent and nonnegative.");
        }
        if (pendingMatches > 0)
        {
            return SeasonActivity.D_PENDING_OR_UNBOUND_ACTIVITY;
        }
        if (boundMatches > 0)
        {
            return completedForfeits == boundMatches ? SeasonActivity.E_FORFEIT_ONLY_WITH_STARTED_MATCH : SeasonActivity.RANKED_ACTIVITY;
        }
        if (observedWalkovers > 0)
        {
            return SeasonActivity.C_WALKOVERS_ONLY_OBSERVED;
        }
        return enrollments > 0 ? SeasonActivity.A_ENROLLED_NO_STARTED_MATCH : SeasonActivity.B_NO_ENROLLMENT_NO_STARTED_MATCH;
    }
    public static bool RequiresAdministrativePolicy(SeasonActivity activity) =>
        activity is
        SeasonActivity.A_ENROLLED_NO_STARTED_MATCH or SeasonActivity.B_NO_ENROLLMENT_NO_STARTED_MATCH or SeasonActivity.C_WALKOVERS_ONLY_OBSERVED;
}

public sealed record MatchDiagnostic(
    int Id,
    int TournamentId,
    int SportId,
    int? SeasonId,
    string Status,
    string? Kind,
    long? ResultSequence,
    DateTime? StartedAt,
    DateTime? RecordedAt,
    IReadOnlyList<DiagnosticFinding> Findings)
{
    public bool IsRanked { get; init; }
}
public sealed record RankDiagnostic(
    int Id,
    int UserId,
    int SportId,
    int? EnrollmentId,
    string? EnrollmentSource,
    int? InitialRating,
    int ObservedRating,
    int[]? BaselineCounters,
    int[] ObservedCounters,
    int ReceiptCount,
    IReadOnlyList<DiagnosticFinding> Findings)
{
    public string ObservationBasis { get; init; } = "LIVE_RANK";
}
public sealed record SeasonDiagnostic(
    int Id,
    int SportId,
    string Status,
    int Version,
    DateTime? ActivationProof,
    long ResultSequence,
    int EnrollmentCount,
    int BoundMatchCount,
    int ObservedUnboundWalkovers,
    SeasonActivity Activity,
    bool EvidenceConsistent,
    bool CandidateGateEligible,
    IReadOnlyList<DiagnosticFinding> Findings,
    IReadOnlyList<RankDiagnostic> Ranks);
public sealed record SportDiagnostic(int Id, string InstallationProfile, string DataReadiness,
    IReadOnlyList<DiagnosticFinding> Findings, IReadOnlyList<SeasonDiagnostic> Seasons,
    IReadOnlyList<RankDiagnostic> UnenrolledRanks, IReadOnlyList<MatchDiagnostic> Matches);
public sealed record RankSeasonDiagnosticReport(
    DateTime CapturedAtUtc,
    string TargetDatabase,
    string ReadConsistency,
    bool EntireDatabaseScope,
    string DataReadiness,
    string EvidenceFingerprint,
    bool EmptySeasonPolicyApproved,
    bool BackupRestoreRehearsalVerified,
    bool ProductionFinalizeEnabled,
    IReadOnlyList<string> OperationalBlockers,
    IReadOnlyList<SportDiagnostic> Sports);
