using SportHub.RankSeasons.Phase11.Verify;

// Classify/deny BEFORE configuration, EF factory, target inspection or any connection creation.
try
{
    await HarnessDispatch.DispatchAsync(args,command=>
    {
        if(command.Mode=="--registry-review")
        {
            var state=HarnessJournal.LoadRecovery(args[1]);
            Console.WriteLine(state.RecoveryBlocked?"UNRESOLVED_REVIEW_REQUIRED":"OFFLINE_VALIDATION_ONLY: live reconciliation and separate authorization still required");
        }
        else Console.WriteLine("OFFLINE ONLY: --help, --offline-plan, --registry-review <run directory>. All database modes denied. Stage A read-only preflight and Stage B writes require separate reviewed authorization; see harness safety report.");
        return Task.CompletedTask;
    },_=>throw new InvalidOperationException("Database dispatch is not enabled."));
    return 0;
}
catch(Exception e)
{
    // Never dump arbitrary exception messages/connection strings/registry content.
    Console.Error.WriteLine("BLOCKED "+e.GetType().Name+": authorization or offline evidence validation failed; preserve artifacts.");return 1;
}
