namespace SportHub.RankSeasons.Phase11.Verify;

public enum HarnessCommandScope { OFFLINE,READ_ONLY_DATABASE,WRITE_CAPABLE_DATABASE }
public sealed record HarnessCommand(string Mode,HarnessCommandScope Scope,string[] Targets);
public sealed record HarnessRunApproval(string StageAReviewId,string StageBOwnerApprovalId,DateTime ExpiresAtUtc,string[] ReadOnlyProtectedDatabases,ReviewedSchemaPolicy SchemaPolicy,string BaselineSeal)
{
    public void Validate()
    {
        if(string.IsNullOrWhiteSpace(StageAReviewId)||string.IsNullOrWhiteSpace(StageBOwnerApprovalId)||ExpiresAtUtc.Kind!=DateTimeKind.Utc||ExpiresAtUtc<=DateTime.UtcNow||
            ReadOnlyProtectedDatabases is null||!ReadOnlyProtectedDatabases.Order().SequenceEqual(new[]{"sporthub","sporthub_rs_e2e"})||SchemaPolicy is null||
            string.IsNullOrWhiteSpace(SchemaPolicy.ReviewId)||!HarnessJournalState.Hex(SchemaPolicy.SchemaHash)||!HarnessJournalState.Hex(BaselineSeal))
            throw new UnauthorizedAccessException("Explicit unexpired Stage A/B and protected read-only review capability required.");
    }
}
public static class HarnessDispatch
{
    public static HarnessCommand Classify(string[] args)
    {
        var mode=args.FirstOrDefault()??"--help";
        return mode switch
        {
            "--help" or "--offline-plan" when args.Length<=1=>new(mode,HarnessCommandScope.OFFLINE,[]),
            "--registry-review" when args.Length==2=>new(mode,HarnessCommandScope.OFFLINE,[]),
            "--inspect" or "--backup-only" or "--e2e-plan" or "--e2e143b-plan" or "--e2e143b-inspect"=>new(mode,HarnessCommandScope.READ_ONLY_DATABASE,["sporthub","sporthub_rs_e2e",E2EFixtureOwnership.Database]),
            "--prepare-schema" or "--verify" or "--benchmark-phase12" or "--verify-phase13" or "--recover"=>new(mode,HarnessCommandScope.WRITE_CAPABLE_DATABASE,["sporthub"]),
            "--e2e143b-create" or "--e2e143b-run" or "--e2e143b-harden" or "--phase15-run"=>new(mode,HarnessCommandScope.WRITE_CAPABLE_DATABASE,["sporthub","sporthub_rs_e2e",E2EFixtureOwnership.Database]),
            _=>throw new InvalidOperationException("Unknown/invalid harness command; no database access authorized.")
        };
    }
    // This source/offline release deliberately has no live authorization issuer or environment bypass.
    // Stage A/B need distinct reviewed capabilities/entry points; old source-write/clone routes stay denied.
    public static async Task DispatchAsync(string[] args,Func<HarnessCommand,Task> offline,Func<HarnessCommand,Task> database)
    {
        var command=Classify(args);
        if(command.Scope!=HarnessCommandScope.OFFLINE)throw new UnauthorizedAccessException("Database command disabled: separate reviewed Stage A/B authorization and entry point required.");
        await offline(command);
        // database is intentionally never invoked. Fakes verify zero calls even for apparently read-only modes.
    }
}
