using System.Security.Cryptography;
using System.Text;

namespace SportHub.API.Domain.Ranking;

public sealed record ReconciliationProposal(
    string TargetKind,
    int TargetId,
    int SportId,
    int? SeasonId,
    DiagnosticCode Code,
    string Action,
    string RequiredEvidence);
public sealed record ReconciliationDryRun(
    string Mode,
    string EvidenceFingerprint,
    string PlanFingerprint,
    bool DatabaseMutationAuthorized,
    string ApprovalStatus,
    IReadOnlyList<string> RequiredSteps,
    IReadOnlyList<ReconciliationProposal> Proposals)
{
    public static ReconciliationDryRun Create(RankSeasonDiagnosticReport report)
    {
        var proposals = new List<ReconciliationProposal>();
        void Add(string kind, int id, int sport, int? season, IEnumerable<DiagnosticFinding> findings)
        {
            foreach (var code in findings.Where(f => f.BlocksEvidence).Select(f => f.Code).Distinct())
            {
                var action = code switch
                {
                    DiagnosticCode.EMPTY_SEASON when report.EmptySeasonPolicyApproved => "REVIEW EMPTY_SEASON_VOID_V1; AUTHORIZED ADMIN API ONLY AFTER ENDAT AND FRESH LOCKED VALIDATION; NO AUTOMATIC APPLY",
                    DiagnosticCode.EMPTY_SEASON => "COMPARE_VOID_WITHOUT_RESET_AND_PUBLISHED_50_PERCENT_RESET; NO DEFAULT DECISION",
                    DiagnosticCode.PENDING_MATCH => "HOLD; RESOLVE THROUGH EXISTING AUTHORIZED MATCH WORKFLOW",
                    DiagnosticCode.NOT_YET_ACTIVATED => "REVIEW ACTIVATION PREREQUISITES; DO NOT INFER A BASELINE",
                    _ => "HOLD; REVIEW ORIGINAL PROVENANCE AND AN EXPLICIT RECONCILIATION PROPOSAL"
                };
                proposals.Add(new(
                    kind,
                    id,
                    sport,
                    season,
                    code,
                    action,
                    "Original immutable evidence, exact IDs, approved policy, verified backup/clone rehearsal and independent review before any separately authorized apply."));
            }
        }
        foreach (var sport in report.Sports)
        {
            Add("Sport", sport.Id, sport.Id, null, sport.Findings);
            foreach (var season in sport.Seasons)
            {
                Add("Season", season.Id, sport.Id, season.Id, season.Findings);
                foreach (var rank in season.Ranks)
                {
                    Add("Rank", rank.Id, sport.Id, season.Id, rank.Findings);
                }
            }
            foreach (var rank in sport.UnenrolledRanks)
            {
                Add("Rank", rank.Id, sport.Id, null, rank.Findings);
            }
            foreach (var match in sport.Matches)
            {
                Add("Match", match.Id, sport.Id, match.SeasonId, match.Findings);
            }
        }
        var distinct = proposals
            .Distinct()
            .OrderBy(p => p.SportId)
            .ThenBy(p => p.TargetKind, StringComparer.Ordinal)
            .ThenBy(p => p.TargetId)
            .ThenBy(p => p.Code)
            .ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(report.EvidenceFingerprint + "|" + System.Text.Json.JsonSerializer.Serialize(distinct))));
        return new(
            "READ_ONLY_DRY_RUN",
            report.EvidenceFingerprint,
            hash,
            false,
            "PROPOSED_NOT_APPROVED",
            ["Inventory", "Classification", "Proposed actions", "Read-only dry-run", "Independent review and explicit approval", "Authorized clone backup/restore rehearsal", "Separately authorized controlled apply", "Verification", "Retained audit trail"],
            distinct);
    }
}
