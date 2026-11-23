using System.Text.Json;
using SportHub.RankSeasons.Phase11.Verify;
using Xunit;

namespace SportHub.API.Tests;

public sealed class HarnessSafetyHardeningTests:IDisposable
{
    private readonly string root=Path.Combine(Path.GetTempPath(),"sporthub-journal-tests-"+Guid.NewGuid().ToString("N"));
    private static string Hash=>new('A',64);
    private HarnessJournal Journal=>new(Path.Combine(root,"journal-v3"));
    private static HarnessJournalState Empty()=>new(3,new("localhost",3306,E2EFixtureOwnership.Database),Guid.NewGuid().ToString("N"),Hash,[],[],[],[],[]);
    private static FixtureRow Row(string id,params FixtureKey[] parents)=>new(new("rows",id),new Dictionary<string,string?>{{"id",id},{"creation","ack-"+id}},parents);
    private static FixtureProof Proof(FixtureRow row)=>new(row.Key,"API_ACK",FixtureRow.Hash(row.Values),["creation","id"],[]);
    public void Dispose(){if(Directory.Exists(root))Directory.Delete(root,true);}

    [Fact] public void CrashBeforeRenamePreservesPriorGenerationAndBlocksRecovery()
    {
        var state=Empty();Journal.Append(state);var first=File.ReadAllBytes(Path.Combine(root,"journal-v3","000000000001.json"));
        Assert.Throws<IOException>(()=>Journal.Append(state,_=>throw new IOException("synthetic write interruption")));
        Assert.Equal(first,File.ReadAllBytes(Path.Combine(root,"journal-v3","000000000001.json")));
        Assert.Single(Directory.GetFiles(Path.Combine(root,"journal-v3"),"*.pending"));
        Assert.Throws<InvalidDataException>(()=>Journal.Read());
    }
    [Fact] public void CrashAfterAtomicRenameLeavesCompletePendingIntentNotAnOwnedCreation()
    {
        var op=new HarnessOperation(Guid.NewGuid().ToString("N"),"HTTP_POST","teams",Hash,"PENDING");var state=Empty() with{Operations=[op]};
        Assert.Throws<IOException>(()=>Journal.Append(state,_=>throw new IOException("synthetic")));
        // Fault above happens before rename; demonstrate separate after-rename interruption in a fresh directory.
        var j=new HarnessJournal(Path.Combine(root,"second"));
        Assert.Throws<IOException>(()=>j.Append(state,stage=>{if(stage=="AFTER_RENAME")throw new IOException("synthetic");}));
        var recovered=j.Read()!;Assert.True(recovered.RecoveryBlocked);Assert.Empty(recovered.Proofs);Assert.Single(recovered.Operations);
    }
    [Theory][InlineData("{truncated")][InlineData("{}")][InlineData("null")]
    public void CorruptedOrTruncatedRegistryCannotRecoverOrRewrite(string text)
    {
        Journal.Append(Empty());var p=Path.Combine(root,"journal-v3","000000000001.json");File.WriteAllText(p,text);
        Assert.Throws<InvalidDataException>(()=>Journal.Read());Assert.Equal(text,File.ReadAllText(p));Assert.Single(Directory.GetFiles(Path.GetDirectoryName(p)!,"*.json"));
    }
    [Fact] public void ModifiedPayloadChecksumBlocksRecovery()
    {
        Journal.Append(Empty());var p=Path.Combine(root,"journal-v3","000000000001.json");var e=JsonSerializer.Deserialize<HarnessJournal.Envelope>(File.ReadAllText(p))!;
        File.WriteAllText(p,JsonSerializer.Serialize(e with{Payload=e.Payload+" "}));Assert.Throws<InvalidDataException>(()=>Journal.Read());
    }
    [Fact] public void MissingReceiptAfterHypotheticalDatabaseCommitStaysUnresolved()
    {
        var state=Empty() with{Operations=[new(Guid.NewGuid().ToString("N"),"CONTROLLED_INSERT","users",Hash,"PENDING")]};
        Journal.Append(state);var loaded=HarnessJournal.LoadRecovery(root);Assert.True(loaded.RecoveryBlocked);Assert.Empty(loaded.Proofs);
        Assert.Throws<InvalidDataException>(()=>Journal.Append(loaded with{Operations=[loaded.Operations[0] with{State="CONFIRMED"}]}));
        Assert.Single(Directory.GetFiles(Path.Combine(root,"journal-v3"),"*.json"));
    }
    [Fact] public void IncompletePendingNaturalKeyProofIsRejectedBeforePublication()
    {
        Assert.Throws<InvalidDataException>(()=>Journal.Append(Empty() with{PendingChildren=[new("rows",[],"generated",[])]}));Assert.False(Directory.Exists(Path.Combine(root,"journal-v3")));
    }
    [Fact] public void CompletePendingChildEvidenceRoundTripsWithoutAdoptingAChild()
    {
        var row=Row("1");var state=Empty() with{Proofs=[Proof(row)],PendingChildren=[new("children",new(){{"parentid","1"},{"userid","2"}},"START_ACK",[row.Key],["parentid","userid"])]};
        Journal.Append(state);var loaded=Journal.Read()!;Assert.Equal("2",loaded.PendingChildren[0].Fields["userid"]);Assert.True(loaded.RecoveryBlocked);Assert.Single(loaded.Proofs);
    }
    [Fact] public void DuplicateOrRewrittenOwnershipClaimsAreNotPublished()
    {
        var proof=Proof(Row("1"));Assert.Throws<InvalidDataException>(()=>Journal.Append(Empty() with{Proofs=[proof,proof]}));
        var state=Empty() with{Proofs=[proof]};Journal.Append(state);
        Assert.Throws<InvalidDataException>(()=>Journal.Append(state with{Proofs=[proof with{Operation="tampered"}]}));
        Assert.Equal("API_ACK",Journal.Read()!.Proofs[0].Operation);
    }
    [Fact] public void RegistryTargetOrVersionMismatchIsRefusedWithoutArtifacts()
    {
        Assert.Throws<InvalidDataException>(()=>Journal.Append(Empty() with{Target=new("localhost",3306,"sporthub")}));
        Assert.Throws<InvalidDataException>(()=>Journal.Append(Empty() with{Version=2}));Assert.False(Directory.Exists(Path.Combine(root,"journal-v3")));
    }
    [Fact] public void MissingAndLegacyRegistryNeverUpgradeOwnership()
    {
        Assert.Throws<InvalidDataException>(()=>HarnessJournal.LoadRecovery(root));Directory.CreateDirectory(root);
        var file=Path.Combine(root,"scenario-registry.json");const string text="{\"Database\":\"sporthub_rs_e2e_phase143b\",\"Prefix\":\"rs_test\",\"Rows\":{\"users\":[99]}}";File.WriteAllText(file,text);
        var error=Assert.Throws<InvalidDataException>(()=>HarnessJournal.LoadRecovery(root));Assert.Contains("LEGACY_REVIEW_REQUIRED",error.Message);Assert.Equal(text,File.ReadAllText(file));Assert.False(Directory.Exists(Path.Combine(root,"journal-v3")));
        Journal.Append(Empty());Assert.Throws<InvalidDataException>(()=>HarnessJournal.LoadRecovery(root));Assert.Equal(text,File.ReadAllText(file));
    }
    private sealed class Tx(bool loseCommit=false,bool rollbackFails=false,bool durableRequired=false):IFixtureCleanupTransaction
    {
        public bool RequiresDurablePhaseJournal=>durableRequired;
        public Action? OnCommit;
        public List<FixtureRow> Rows {get;}=[Row("1")];public int Deletes,Commits,Rollbacks;public bool CommitApplied;
        public Task<IReadOnlyList<FixtureRow>> ReadLockedAsync()=>Task.FromResult<IReadOnlyList<FixtureRow>>(Rows.ToArray());
        public Task DeleteExactAsync(FixtureKey key){Deletes++;Rows.RemoveAll(r=>r.Key==key);return Task.CompletedTask;}
        public Task CommitAsync(){OnCommit?.Invoke();Commits++;CommitApplied=true;if(loseCommit)throw new IOException("synthetic lost acknowledgement");return Task.CompletedTask;}
        public Task RollbackAsync(){Rollbacks++;if(rollbackFails)throw new IOException("synthetic rollback failure");return Task.CompletedTask;}
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    [Fact] public async Task CommitAppliedButAcknowledgementLostRemainsUnknownWithoutRollbackOrRetry()
    {
        var phases=new List<HarnessTransactionPhase>();var state=new HarnessTransactionState(p=>{phases.Add(p);return Task.CompletedTask;});await using var tx=new Tx(true);
        tx.OnCommit=()=>{Assert.Equal(HarnessTransactionPhase.COMMIT_PENDING,state.Phase);Assert.Equal(HarnessTransactionPhase.COMMIT_PENDING,phases[^1]);};
        await Assert.ThrowsAsync<IOException>(()=>state.RunAsync(tx,async()=>{await tx.DeleteExactAsync(Row("1").Key);return true;}));
        Assert.True(tx.CommitApplied);Assert.Equal(0,tx.Rollbacks);Assert.Equal(HarnessTransactionPhase.UNKNOWN,state.Phase);
        Assert.Equal(HarnessTransactionPhase.COMMIT_PENDING,phases[^2]);Assert.Equal(HarnessTransactionPhase.UNKNOWN,phases[^1]);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>state.RunAsync(tx,()=>Task.FromResult(true)));Assert.Equal(1,tx.Deletes);Assert.Equal(1,tx.Commits);
    }
    [Fact] public async Task RollbackFailurePreservesOriginalExceptionAndUnknownState()
    {
        var state=new HarnessTransactionState();await using var tx=new Tx(rollbackFails:true);var original=new InvalidDataException("synthetic original failure");
        var actual=await Assert.ThrowsAsync<InvalidDataException>(()=>state.RunAsync<bool>(tx,()=>throw original));
        Assert.Same(original,actual);Assert.True(actual.Data.Contains("RollbackFailure"));Assert.Equal(HarnessTransactionPhase.UNKNOWN,state.Phase);Assert.Equal(0,tx.Commits);
    }
    [Fact] public async Task CommitIsNotIssuedWhenPendingPhaseCannotBePersisted()
    {
        var state=new HarnessTransactionState(p=>p==HarnessTransactionPhase.COMMIT_PENDING?throw new IOException("synthetic journal failure"):Task.CompletedTask);await using var tx=new Tx();
        await Assert.ThrowsAsync<IOException>(()=>state.RunAsync(tx,()=>Task.FromResult(true)));Assert.Equal(0,tx.Commits);Assert.Equal(1,tx.Rollbacks);Assert.Equal(HarnessTransactionPhase.ROLLED_BACK_CONFIRMED,state.Phase);
    }
    [Fact] public async Task DurableUnknownCannotBecomeCommittedOrRetryOnRecovery()
    {
        var row=Row("1");var attempt=new HarnessAttempt(Guid.NewGuid().ToString("N"),"REVOKE_GRANT",[row.Key],HarnessTransactionPhase.UNKNOWN);
        var state=Empty() with{Proofs=[Proof(row)],Attempts=[attempt]};Journal.Append(state);
        Assert.True(Journal.Read()!.RecoveryBlocked);Assert.Throws<InvalidDataException>(()=>Journal.Append(state with{Attempts=[attempt with{Phase=HarnessTransactionPhase.COMMITTED_CONFIRMED}]}));
        await using var tx=new Tx();await Assert.ThrowsAsync<InvalidOperationException>(()=>new HarnessTransactionState(phase:Journal.Read()!.Attempts[0].Phase).RunAsync(tx,()=>Task.FromResult(true)));Assert.Equal(0,tx.Deletes);Assert.Equal(0,tx.Commits);
    }
    [Fact] public async Task ReadOnlyReconciliationRequiresPinnedApprovalAndNeverResolvesUnknown()
    {
        var row=Row("1");var state=Empty() with{Proofs=[Proof(row)],Attempts=[new(Guid.NewGuid().ToString("N"),"CLEANUP",[row.Key],HarnessTransactionPhase.UNKNOWN)]};Journal.Append(state);var reads=0;
        Task<IReadOnlyList<FixtureRow>> Read(){reads++;return Task.FromResult<IReadOnlyList<FixtureRow>>([]);}
        await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>HarnessReconciliation.ObserveAsync(Journal,null,Read));Assert.Equal(0,reads);
        var approval=new ReadOnlyReconciliationApproval("synthetic-owner-review",state.RunId,Journal.Tip(),state.Target);
        var observation=await HarnessReconciliation.ObserveAsync(Journal,approval,Read);Assert.Equal(0,observation.OwnedRowsPresent);Assert.Equal(1,reads);Assert.Equal(HarnessTransactionPhase.UNKNOWN,Journal.Read()!.Attempts[0].Phase);
    }
    [Fact] public async Task PinnedTipRejectsTailDeletionWithoutOpeningDatabase()
    {
        var state=Empty();Journal.Append(state);Journal.Append(state);var approval=new ReadOnlyReconciliationApproval("synthetic-review",state.RunId,Journal.Tip(),state.Target);
        File.Delete(Path.Combine(root,"journal-v3","000000000002.json"));var reads=0;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(()=>HarnessReconciliation.ObserveAsync(Journal,approval,()=>{reads++;return Task.FromResult<IReadOnlyList<FixtureRow>>([]);}));Assert.Equal(0,reads);
    }
    [Fact] public async Task ConfirmedCommitRequiresDurableAcknowledgementNotJustDatabaseReturn()
    {
        var state=new HarnessTransactionState(p=>p==HarnessTransactionPhase.COMMITTED_CONFIRMED?throw new IOException("synthetic disk failure"):Task.CompletedTask);await using var tx=new Tx();
        await Assert.ThrowsAsync<IOException>(()=>state.RunAsync(tx,()=>Task.FromResult(true)));Assert.True(tx.CommitApplied);Assert.Equal(0,tx.Rollbacks);Assert.Equal(HarnessTransactionPhase.UNKNOWN,state.Phase);
    }
    [Fact] public void PendingChildCannotBeDroppedToEnableCleanup()
    {
        var parent=Row("1");var state=Empty() with{Proofs=[Proof(parent)],PendingChildren=[new("child",new(){{"parentid","1"}},"GENERATED_ACK",[parent.Key])]};Journal.Append(state);
        Assert.Throws<InvalidDataException>(()=>Journal.Append(state with{PendingChildren=[]}));Assert.True(Journal.Read()!.RecoveryBlocked);
    }
    [Fact] public async Task DurableAdapterRefusesAnEphemeralTransactionStateBeforeMutation()
    {
        await using var tx=new Tx(durableRequired:true);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>new HarnessTransactionState().RunAsync(tx,async()=>{await tx.DeleteExactAsync(Row("1").Key);return true;}));
        Assert.Equal(0,tx.Deletes);Assert.Equal(0,tx.Commits);Assert.Single(tx.Rows);
    }
    [Fact] public async Task FailureCauseIsDurableAsTypesWithoutRawExceptionText()
    {
        var row=Row("1");var current=Empty() with{Proofs=[Proof(row)],Attempts=[new(Guid.NewGuid().ToString("N"),"REVOKE_GRANT",[row.Key],HarnessTransactionPhase.NOT_STARTED)]};Journal.Append(current);
        var state=new HarnessTransactionState(p=>{current=current with{Attempts=[current.Attempts[0] with{Phase=p}]};Journal.Append(current);return Task.CompletedTask;},recordFailure:(error,rollback)=>
        {current=current with{Attempts=[current.Attempts[0] with{ErrorType=error,RollbackErrorType=rollback}]};Journal.Append(current);return Task.CompletedTask;});
        await using var tx=new Tx(rollbackFails:true);var original=new InvalidDataException("synthetic-sensitive-error-detail");
        Assert.Same(original,await Assert.ThrowsAsync<InvalidDataException>(()=>state.RunAsync<bool>(tx,()=>throw original)));
        var recovered=Journal.Read()!;Assert.Equal(HarnessTransactionPhase.UNKNOWN,recovered.Attempts[0].Phase);Assert.Equal(typeof(InvalidDataException).FullName,recovered.Attempts[0].ErrorType);
        Assert.All(Directory.GetFiles(Path.Combine(root,"journal-v3"),"*.json"),file=>Assert.DoesNotContain("synthetic-sensitive-error-detail",File.ReadAllText(file)));
    }
    [Fact] public void LegacyIdListWithV3LabelAndValidChecksumStillCannotRecover()
    {
        Directory.CreateDirectory(Path.Combine(root,"journal-v3"));const string payload="{\"Version\":3,\"Database\":\"sporthub_rs_e2e_phase143b\",\"Rows\":{\"users\":[99]}}";
        var digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{Sequence=1L,PreviousHash="GENESIS",Payload=payload}))));
        File.WriteAllText(Path.Combine(root,"journal-v3","000000000001.json"),JsonSerializer.Serialize(new HarnessJournal.Envelope(3,1,"GENESIS",payload,digest)));
        Assert.Throws<InvalidDataException>(()=>HarnessJournal.LoadRecovery(root));Assert.Single(Directory.GetFiles(Path.Combine(root,"journal-v3"),"*.json"));
    }
    [Fact] public void ApprovedBaselineSealDetectsSameIdUpdateAndIgnoresRecordOrder()
    {
        var one=Row("1");var two=Row("2");BaselineRecord R(FixtureRow r)=>new(r.Key,r.ContentHash);
        var seal=HarnessJournalState.BaselineSeal([R(one),R(two)]);Assert.Equal(seal,HarnessJournalState.BaselineSeal([R(two),R(one)]));
        var changed=one with{Values=new Dictionary<string,string?>{{"id","1"},{"creation","changed-after-stage-a"}}};
        Assert.NotEqual(seal,HarnessJournalState.BaselineSeal([R(changed),R(two)]));Assert.NotEqual(seal,HarnessJournalState.BaselineSeal([R(one)]));
    }
    [Theory][InlineData("sporthub")][InlineData("sporthub_rs_e2e")][InlineData("arbitrary")]
    public void ApprovalCannotAuthorizeAProtectedWriteTarget(string target)
    {Assert.Throws<InvalidDataException>(()=>new HarnessTarget("localhost",3306,target).Validate());}
    [Theory][InlineData("--inspect")][InlineData("--recover")][InlineData("--phase15-run")][InlineData("--e2e143b-plan")][InlineData("--prepare-schema")][InlineData("--unrecognized")]
    public async Task CliDeniesDatabaseModesBeforeAnyConnectionFactory(string mode)
    {
        var offline=0;var connections=0;
        await Assert.ThrowsAnyAsync<Exception>(()=>HarnessDispatch.DispatchAsync([mode],_=>{offline++;return Task.CompletedTask;},_=>{connections++;return Task.CompletedTask;}));
        Assert.Equal(0,offline);Assert.Equal(0,connections);
    }
    [Fact] public async Task OfflineDispatchDoesNotInstantiateDatabaseDependencies()
    {var offline=0;await HarnessDispatch.DispatchAsync(["--offline-plan"],_=>{offline++;return Task.CompletedTask;},_=>throw new Exception("Must never connect"));Assert.Equal(1,offline);}
}
