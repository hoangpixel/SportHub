namespace SportHub.RankSeasons.Phase11.Verify;

public sealed record ReadOnlyReconciliationApproval(string OwnerReviewId,string RunId,string ExpectedJournalTip,HarnessTarget Target);
public sealed record ReconciliationObservation(bool BaselineIdsPreserved,bool BaselineContentPreserved,int OwnedRowsPresent,int UnownedRowsPresent,string Outcome);
public static class HarnessReconciliation
{
    // No connection factory is called before complete journal/approval checks. No mutation API is accepted.
    // Approval is an explicit caller capability; this offline release has no CLI issuer for it.
    public static async Task<ReconciliationObservation> ObserveAsync(HarnessJournal journal,ReadOnlyReconciliationApproval? approval,Func<Task<IReadOnlyList<FixtureRow>>> readOnly)
    {
        var state=journal.Read()!;
        if(approval is null||string.IsNullOrWhiteSpace(approval.OwnerReviewId)||approval.RunId!=state.RunId||approval.Target!=state.Target||approval.ExpectedJournalTip!=journal.Tip())throw new UnauthorizedAccessException("Owner-reviewed pinned journal identity required before read-only reconciliation.");
        var rows=await readOnly();
        if(rows.Any(r=>r.Key.Schema!=state.Target.Schema))throw new InvalidDataException("Reconciliation target mismatch.");
        var baseline=new FixtureBaseline(state.Baseline.ToDictionary(b=>b.Key,b=>b.Hash));var ownership=new E2EFixtureOwnership();ownership.Restore(state.Proofs);
        // No UNKNOWN/PENDING state is promoted, even when the database looks like a committed cleanup.
        return new(baseline.Contents.Keys.All(k=>rows.Any(r=>r.Key==k)),baseline.Preserved(rows),rows.Count(r=>ownership.Owns(r.Key)),rows.Count(r=>!ownership.Owns(r.Key)&&!baseline.Contents.ContainsKey(r.Key)),"READ_ONLY_OBSERVATION_REVIEW_REQUIRED");
    }
}
