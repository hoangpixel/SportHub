namespace SportHub.RankSeasons.Phase11.Verify;

public enum HarnessTransactionPhase { NOT_STARTED,PREPARED,IN_PROGRESS,COMMIT_PENDING,COMMITTED_CONFIRMED,ROLLED_BACK_CONFIRMED,UNKNOWN }

// Persistence callback must durably acknowledge each phase before control proceeds.
public sealed class HarnessTransactionState(Func<HarnessTransactionPhase,Task>? persist=null,HarnessTransactionPhase phase=HarnessTransactionPhase.NOT_STARTED,Func<string,string?,Task>? recordFailure=null)
{
    public HarnessTransactionPhase Phase {get;private set;}=phase;
    private async Task Set(HarnessTransactionPhase next){await (persist?.Invoke(next)??Task.CompletedTask);Phase=next;}
    public async Task<T> RunAsync<T>(IFixtureCleanupTransaction tx,Func<Task<T>> operation)
    {
        if(Phase!=HarnessTransactionPhase.NOT_STARTED)throw new InvalidOperationException("Transaction cannot be retried; reconcile durable evidence under separate authorization.");
        if(tx.RequiresDurablePhaseJournal&&persist is null)throw new InvalidOperationException("A durable phase journal is required for database cleanup/revocation.");
        var commitIssued=false;
        try
        {
            await Set(HarnessTransactionPhase.PREPARED);await Set(HarnessTransactionPhase.IN_PROGRESS);
            var result=await operation();await Set(HarnessTransactionPhase.COMMIT_PENDING);
            commitIssued=true;await tx.CommitAsync();await Set(HarnessTransactionPhase.COMMITTED_CONFIRMED);return result;
        }
        catch(Exception original)
        {
            if(commitIssued)
            {
                // Never issue rollback after ambiguous COMMIT or claim rollback from a lost acknowledgement.
                Phase=HarnessTransactionPhase.UNKNOWN;
                try{await Set(HarnessTransactionPhase.UNKNOWN);}catch{original.Data["JournalFailure"]="UNKNOWN_NOT_DURABLY_ACKNOWLEDGED";}
            }
            else
            {
                try{await tx.RollbackAsync();await Set(HarnessTransactionPhase.ROLLED_BACK_CONFIRMED);}
                catch(Exception rollback){Phase=HarnessTransactionPhase.UNKNOWN;original.Data["RollbackFailure"]="ROLLBACK_OR_PHASE_PERSISTENCE_FAILED";original.Data["RollbackFailureType"]=rollback.GetType().FullName;
                    try{await Set(HarnessTransactionPhase.UNKNOWN);}catch{original.Data["JournalFailure"]="UNKNOWN_NOT_DURABLY_ACKNOWLEDGED";}}
            }
            try{if(recordFailure is not null)await recordFailure(original.GetType().FullName!,original.Data["RollbackFailureType"] as string);}catch{original.Data["ErrorJournalFailure"]="PRESERVE_EXISTING_MANIFEST";}
            throw; // Preserve original exception/stack, never serialize exception messages or connection strings.
        }
    }
}
