using System.Text;

namespace SportHub.API.Domain.Ranking;

public static class RankSeasonDiagnosticMarkdown
{
    public static string Render(RankSeasonDiagnosticReport report, ReconciliationDryRun plan)
    {
        var b = new StringBuilder();
        b.AppendLine("# Rank Seasons — read-only diagnostics and readiness").AppendLine();
        b.AppendLine($"Captured UTC: {report.CapturedAtUtc:O}. Target: {report.TargetDatabase}. Consistency: {report.ReadConsistency}.").AppendLine();
        b.AppendLine($"Scope: {(report.EntireDatabaseScope ? "entire database" : "selected Sports only")}. Data assessment: **{report.DataReadiness}**.").AppendLine();
        b.AppendLine($"Production finalize: **NO**. Empty-season policy: **{(report.EmptySeasonPolicyApproved ? "APPROVED EMPTY_SEASON_VOID_V1" : "NOT APPROVED")}**. Clone restore rehearsal: **NOT EXECUTED by this inspection**.").AppendLine();
        b.AppendLine($"Evidence fingerprint: `{report.EvidenceFingerprint}`. Dry-run fingerprint: `{plan.PlanFingerprint}`.").AppendLine();
        b.AppendLine("An empty local database does not establish the readiness of another installation. Carry-forward captured correctly at activation is accepted evidence.").AppendLine();
        b.AppendLine("| Sport ID | Installation profile | Data readiness | Seasons | Matches |").AppendLine("| --- | --- | --- | ---: | ---: |");
        foreach (var sport in report.Sports)
        {
            b.AppendLine($"| {sport.Id} | {sport.InstallationProfile} | {sport.DataReadiness} | {sport.Seasons.Count} | {sport.Matches.Count} |");
        }
        b.AppendLine();
        foreach (var sport in report.Sports)
        {
            b.AppendLine($"## Sport {sport.Id}").AppendLine();
            foreach (var f in sport.Findings)
            {
                b.AppendLine($"- {f.Code}: {f.Detail}");
            }
            foreach (var season in sport.Seasons)
            {
                b.AppendLine().AppendLine($"### Season {season.Id} — {season.Status}").AppendLine();
                b.AppendLine($"Activity: {season.Activity}. Evidence consistent: {season.EvidenceConsistent}. Candidate gate eligible: {season.CandidateGateEligible}.").AppendLine();
                b.AppendLine($"Enrollments: {season.EnrollmentCount}; bound Matches: {season.BoundMatchCount}; unbound WALKOVER observations in period: {season.ObservedUnboundWalkovers}. Observations do not assign a WALKOVER to a Season.").AppendLine();
                foreach (var f in season.Findings)
                {
                    b.AppendLine($"- {f.Code}: {f.Detail}");
                }
                foreach (var rank in season.Ranks.Where(r => r.Findings.Any(f => f.Code != DiagnosticCode.CLEAN)))
                {
                    foreach (var f in rank.Findings)
                    {
                        b.AppendLine($"- Rank {rank.Id}, user ID {rank.UserId}: {f.Code} — {f.Detail}");
                    }
                }
            }
            foreach (var rank in sport.UnenrolledRanks)
            {
                foreach (var f in rank.Findings)
                {
                    b.AppendLine($"- Live rank {rank.Id}: {f.Code} — {f.Detail}");
                }
            }
            foreach (var m in sport.Matches.Where(m => m.Findings.Any(f => f.BlocksEvidence)))
            {
                foreach (var f in m.Findings.Where(f => f.BlocksEvidence))
                {
                    b.AppendLine($"- Match {m.Id}: {f.Code} — {f.Detail}");
                }
            }
            b.AppendLine();
        }
        b.AppendLine("## Administrative comparison — no decision applied").AppendLine();
        b.AppendLine("| Proposal | Elo effect | Required contract |").AppendLine("| --- | --- | --- |");
        b.AppendLine("| Void/cancel without reset | Retain all rating and counters | New audited lifecycle/void contract, publication and explicit policy approval; no silent ACTIVE/CLOSING -> CLOSED |");
        b.AppendLine("| Close with published 50% reset | Snapshot then floor(50%) and tier recomputation | Explicit approved empty-season exception, participant scope and communication; no invented Match evidence |").AppendLine();
        b.AppendLine(report.EmptySeasonPolicyApproved ? "Approved choice: Void/cancel without reset (EMPTY_SEASON_VOID_V1), via authorized Admin API after locked validation. The published 50% reset is not an empty-season action. Pending and FORFEIT-only activity cannot be VOIDED." : "Neither option is selected. Pending ranked activity is not empty. Valid FORFEIT-only evidence is started ranked activity.").AppendLine();
        b.AppendLine("## Dry-run and operational blockers").AppendLine();
        b.AppendLine($"Mode: {plan.Mode}; approval: {plan.ApprovalStatus}; database mutation authorized: {plan.DatabaseMutationAuthorized}. No apply capability is provided.").AppendLine();
        foreach (var blocker in report.OperationalBlockers)
        {
            b.AppendLine("- " + blocker);
        }
        b.AppendLine().AppendLine($"Proposals: {plan.Proposals.Count}. Exact IDs, classifications and evidence requirements are recorded in the JSON dry-run plan.");
        return b.ToString();
    }
}
