using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SportHub.API.Domain.Ranking;
using SportHub.RankSeasons.Phase2.Verify;

namespace SportHub.RankSeasons.Phase6.Verify;

internal static class DiagnosticArtifacts
{
    public static async Task SaveAsync(string folder,RankSeasonDiagnosticReport report)
    {
        Directory.CreateDirectory(folder);var plan=ReconciliationDryRun.Create(report);
        await File.WriteAllTextAsync(Path.Combine(folder,"diagnostics.json"),JsonSerializer.Serialize(report,FixtureRegistry.Json));
        await File.WriteAllTextAsync(Path.Combine(folder,"dry-run.json"),JsonSerializer.Serialize(plan,FixtureRegistry.Json));
        await File.WriteAllTextAsync(Path.Combine(folder,"readiness.md"),RankSeasonDiagnosticMarkdown.Render(report,plan));
        await File.WriteAllTextAsync(Path.Combine(folder,"approval-required.json"),JsonSerializer.Serialize(new{
            Status="NOT_APPROVED",report.EvidenceFingerprint,plan.PlanFingerprint,Target=report.TargetDatabase,
            ApprovedCloneDatabase=(string?)null,ApprovedCloneAccessScope=(string?)null,EmptySeasonPolicy=report.EmptySeasonPolicyApproved?SportHub.API.Entities.RankSeasonVoidAudit.ApprovedPolicy:null,
            Reviewer=(string?)null,ApprovalEvidence=(string?)null,ApplyEnabled=false},FixtureRegistry.Json));
        var hashes=new Dictionary<string,string>();
        foreach(var name in new[]{"diagnostics.json","dry-run.json","readiness.md","approval-required.json"})
            hashes[name]=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(folder,name))));
        await File.WriteAllTextAsync(Path.Combine(folder,"audit-manifest.json"),JsonSerializer.Serialize(new{
            Version=1,report.CapturedAtUtc,report.TargetDatabase,report.ReadConsistency,report.EntireDatabaseScope,report.EvidenceFingerprint,
            ArtifactSha256=hashes,DatabaseMutationAuthorized=false,CloneRestoreExecuted=false},FixtureRegistry.Json));
    }
}
