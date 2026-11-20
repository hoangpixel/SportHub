using SportHub.RankSeasons.Phase11.Verify;
using Xunit;

namespace SportHub.API.Tests;

public sealed class E2EFixtureOwnershipTests
{
    private static FixtureRow Row(string id,string value="original",params FixtureKey[] parents)=>new(new("rows",id),new Dictionary<string,string?>{{"id",id},{"creation","acknowledged-"+id},{"value",value}},parents);
    private static FixtureBaseline Baseline(params FixtureRow[] rows)=>FixtureBaseline.Capture(rows);
    private static void Own(E2EFixtureOwnership owner,FixtureRow row,params FixtureKey[] parents)=>owner.Register(row,"API/service returned ID",["id","creation"],parents);
    private sealed class Store(IEnumerable<FixtureRow> rows,int? failAt=null):IFixtureCleanupTransaction
    {
        private readonly List<FixtureRow> initial=rows.ToList();
        public List<FixtureRow> Rows {get;private set;}=rows.ToList();
        public List<FixtureKey> Deleted {get;}=[];
        public bool Committed {get;private set;}
        public bool RolledBack {get;private set;}
        public Task<IReadOnlyList<FixtureRow>> ReadLockedAsync()=>Task.FromResult<IReadOnlyList<FixtureRow>>(Rows.ToArray());
        public Task DeleteExactAsync(FixtureKey key){Deleted.Add(key);Rows.RemoveAll(r=>r.Key==key);if(Deleted.Count==failAt)throw new IOException("Offline injected interruption");return Task.CompletedTask;}
        public Task CommitAsync(){Committed=true;return Task.CompletedTask;}
        public Task RollbackAsync(){Rows=initial.ToList();RolledBack=true;return Task.CompletedTask;}
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    [Fact] public async Task OnlyAcknowledgedFixturesAreDeletedChildFirst()
    {
        var original=Row("1");var parent=Row("3");var child=Row("4","generated",parent.Key);var owner=new E2EFixtureOwnership();Own(owner,parent);Own(owner,child,parent.Key);
        await using var store=new Store([original,parent,child]);var result=await owner.CleanupAsync(E2EFixtureOwnership.Database,Baseline(original),store);
        Assert.Equal(new[]{child.Key,parent.Key},store.Deleted);Assert.True(result.BaselineContentPreserved);Assert.True(result.DatabaseRestoredToBaseline);Assert.True(store.Committed);
    }
    [Fact] public async Task ForeignIdCounterexamplePreservesNinetyNineEvenWithSamePrefix()
    {
        var a=Row("1");var b=Row("2");var own=Row("3","same-prefix");var foreign=Row("99","same-prefix");var owner=new E2EFixtureOwnership();Own(owner,own);
        await using var store=new Store([a,b,own,foreign]);var result=await owner.CleanupAsync(E2EFixtureOwnership.Database,Baseline(a,b),store);
        Assert.Equal(new[]{own.Key},store.Deleted);Assert.Contains(foreign,store.Rows);Assert.True(result.ForeignRowsPreserved);Assert.True(result.BaselineContentPreserved);Assert.False(result.DatabaseRestoredToBaseline);
    }
    [Fact] public async Task ChangedBaselineValueWithSameIdBlocksBeforeAnyDelete()
    {
        var original=Row("1");var own=Row("3");var owner=new E2EFixtureOwnership();Own(owner,own);
        await using var store=new Store([Row("1","changed"),own]);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>owner.CleanupAsync(E2EFixtureOwnership.Database,Baseline(original),store));
        Assert.Empty(store.Deleted);Assert.False(store.Committed);Assert.True(store.RolledBack);
    }
    [Fact] public async Task ForeignReferenceToOwnedParentBlocksAllDeletion()
    {
        var parent=Row("3");var foreign=Row("99","foreign",parent.Key);var owner=new E2EFixtureOwnership();Own(owner,parent);
        await using var store=new Store([parent,foreign]);await Assert.ThrowsAsync<InvalidOperationException>(()=>owner.CleanupAsync(E2EFixtureOwnership.Database,Baseline(),store));Assert.Empty(store.Deleted);
    }
    [Fact] public void MissingOrInconsistentProvenanceCannotRegisterGeneratedChild()
    {
        var parent=Row("3");var child=Row("4");var owner=new E2EFixtureOwnership();
        Assert.Throws<InvalidOperationException>(()=>owner.Register(child,"",["id"]));
        Assert.Throws<InvalidOperationException>(()=>owner.Register(child,"service receipt",["id"],parent.Key));
        Own(owner,parent);Assert.Throws<InvalidOperationException>(()=>Own(owner,child,parent.Key));
        Assert.Throws<InvalidOperationException>(()=>owner.Register(child,"service receipt",["missing-column"]));
    }
    [Fact] public void ReusedOrTamperedCreationIdentityIsRejected()
    {
        var own=Row("3");var owner=new E2EFixtureOwnership();Own(owner,own);
        var tampered=own with {Values=new Dictionary<string,string?>{{"id","3"},{"creation","foreign-reused-id"}}};
        Assert.Throws<InvalidOperationException>(()=>owner.Plan(E2EFixtureOwnership.Database,Baseline(),[tampered]));
    }
    [Fact] public async Task PartialFailureRollsBackAndTheSameManifestCanBeRetried()
    {
        var parent=Row("3");var child=Row("4","child",parent.Key);var owner=new E2EFixtureOwnership();Own(owner,parent);Own(owner,child,parent.Key);
        await using var failed=new Store([parent,child],1);await Assert.ThrowsAsync<IOException>(()=>owner.CleanupAsync(E2EFixtureOwnership.Database,Baseline(),failed));
        Assert.True(failed.RolledBack);Assert.Equal(2,failed.Rows.Count);Assert.False(failed.Committed);
        await using var retry=new Store(failed.Rows);Assert.True((await owner.CleanupAsync(E2EFixtureOwnership.Database,Baseline(),retry)).OwnedFixturesAbsent);
    }
    [Fact] public async Task RepeatedCleanupLeavesUnrelatedRecordsUntouched()
    {
        var own=Row("3");var foreign=Row("99");var owner=new E2EFixtureOwnership();Own(owner,own);
        await using var first=new Store([own,foreign]);await owner.CleanupAsync(E2EFixtureOwnership.Database,Baseline(),first);
        await using var second=new Store(first.Rows);var result=await owner.CleanupAsync(E2EFixtureOwnership.Database,Baseline(),second);
        Assert.Empty(second.Deleted);Assert.Contains(foreign,second.Rows);Assert.True(result.ForeignRowsPreserved);Assert.False(result.DatabaseRestoredToBaseline);
    }
    [Theory][InlineData("sporthub")][InlineData("sporthub_rs_e2e")][InlineData("other")]
    public void ProtectedTargetsNeverProduceDeletionPlans(string target)=>Assert.Throws<InvalidOperationException>(()=>new E2EFixtureOwnership().Plan(target,Baseline(),[]));
    [Fact] public void BaselineFingerprintIsDeterministicAndIncludesAllValues()
    {
        var row=Row("1");var reordered=row with{Values=row.Values.Reverse().ToDictionary(p=>p.Key,p=>p.Value)};
        Assert.Equal(row.ContentHash,reordered.ContentHash);Assert.True(Baseline(row).Preserved([reordered]));Assert.False(Baseline(row).Preserved([Row("1","different")]));
    }
    [Fact] public void BaselineRowCannotBeClaimedAsFixture()
    {var row=Row("1");var owner=new E2EFixtureOwnership();Own(owner,row);Assert.Throws<InvalidOperationException>(()=>owner.Plan(E2EFixtureOwnership.Database,Baseline(row),[row]));}
}
