using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SportHub.RankSeasons.Phase11.Verify;

// Database-free policy. IDs are never inferred from a baseline difference or a name prefix.
public sealed record FixtureKey(string Table,string Id,string Schema=E2EFixtureOwnership.Database);
public sealed record FixtureRow(FixtureKey Key,IReadOnlyDictionary<string,string?> Values,IReadOnlyList<FixtureKey> Parents)
{
    public static string Hash(IEnumerable<KeyValuePair<string,string?>> values)=>Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(values.OrderBy(p=>p.Key,StringComparer.Ordinal).ToArray()))));
    public string ContentHash=>Hash(Values);
}
public sealed record FixtureProof(FixtureKey Key,string Operation,string IdentityHash,string[] IdentityColumns,FixtureKey[] RequiredOwnedParents);
public sealed record FixtureBaseline(IReadOnlyDictionary<FixtureKey,string> Contents)
{
    public static FixtureBaseline Capture(IEnumerable<FixtureRow> rows)=>new(rows.ToDictionary(r=>r.Key,r=>r.ContentHash));
    public bool Preserved(IEnumerable<FixtureRow> rows)
    {
        var current=rows.ToDictionary(r=>r.Key,r=>r.ContentHash);
        return Contents.All(p=>current.TryGetValue(p.Key,out var hash)&&hash==p.Value);
    }
}
public sealed record FixtureCleanupPlan(IReadOnlyList<FixtureKey> DeleteOrder,IReadOnlyList<FixtureKey> ForeignRows);
public sealed record FixtureCleanupResult(bool BaselineIdsPreserved,bool BaselineContentPreserved,bool OwnedFixturesAbsent,
    bool ForeignRowsPreserved,bool DatabaseRestoredToBaseline,bool Committed);
public interface IFixtureCleanupTransaction:IAsyncDisposable
{
    bool RequiresDurablePhaseJournal=>false;
    Task<IReadOnlyList<FixtureRow>> ReadLockedAsync();
    Task DeleteExactAsync(FixtureKey key);
    Task CommitAsync();
    Task RollbackAsync();
}

public sealed class E2EFixtureOwnership
{
    public const string Database="sporthub_rs_e2e_phase143b";
    private readonly Dictionary<FixtureKey,FixtureProof> proofs=[];
    public IReadOnlyCollection<FixtureProof> Proofs=>proofs.Values;
    public bool Owns(FixtureKey key)=>proofs.ContainsKey(key);
    public void Restore(IEnumerable<FixtureProof> receipts)
    {
        if(proofs.Count!=0)throw new InvalidOperationException("Restore requires an empty ownership set.");
        foreach(var receipt in receipts)
            if(receipt.Key.Schema!=Database||string.IsNullOrWhiteSpace(receipt.Operation)||receipt.IdentityColumns.Length==0||
               !System.Text.RegularExpressions.Regex.IsMatch(receipt.IdentityHash,"^[A-F0-9]{64}$")||!proofs.TryAdd(receipt.Key,receipt))
                throw new InvalidOperationException("Invalid/duplicate ownership receipt.");
        if(proofs.Values.Any(p=>p.RequiredOwnedParents.Any(k=>!proofs.ContainsKey(k))))throw new InvalidOperationException("Incomplete receipt parents.");
    }
    public void Register(FixtureRow row,string operation,IEnumerable<string> identityColumns,params FixtureKey[] ownedParents)
    {
        if(row.Key.Schema!=Database||ownedParents.Any(k=>k.Schema!=Database)||string.IsNullOrWhiteSpace(operation))throw new InvalidOperationException("A qualified isolated creation operation is required.");
        var columns=identityColumns.Order(StringComparer.Ordinal).ToArray();
        if(columns.Length==0||columns.Any(c=>!row.Values.ContainsKey(c))||ownedParents.Any(p=>!Owns(p)||!row.Parents.Contains(p)))
            throw new InvalidOperationException("Creation identity/parent provenance is incomplete.");
        var proof=new FixtureProof(row.Key,operation,FixtureRow.Hash(columns.Select(c=>new KeyValuePair<string,string?>(c,row.Values[c]))),columns,ownedParents);
        if(proofs.TryGetValue(row.Key,out var prior))
        {
            if(prior.IdentityHash!=proof.IdentityHash||!prior.RequiredOwnedParents.SequenceEqual(proof.RequiredOwnedParents))
                throw new InvalidOperationException("Conflicting creation provenance; do not claim this ID.");
            return;
        }
        proofs.Add(row.Key,proof);
    }
    public FixtureCleanupPlan Plan(string database,FixtureBaseline baseline,IReadOnlyList<FixtureRow> current)
    {
        if(database!=Database)throw new InvalidOperationException("Protected or unapproved cleanup target.");
        if(current.Any(r=>r.Key.Schema!=database||r.Parents.Any(p=>p.Schema!=database))||baseline.Contents.Keys.Any(k=>k.Schema!=database))throw new InvalidOperationException("Cross-schema cleanup refused.");
        if(!baseline.Preserved(current))throw new InvalidOperationException("Baseline content changed; no cleanup is authorized.");
        var rows=current.ToDictionary(r=>r.Key);
        foreach(var proof in proofs.Values)
        {
            if(baseline.Contents.ContainsKey(proof.Key))throw new InvalidOperationException("Baseline records cannot be owned fixtures.");
            if(!rows.TryGetValue(proof.Key,out var row))continue; // already removed in a prior cleanup attempt
            if(proof.IdentityColumns.Any(c=>!row.Values.ContainsKey(c))||proof.IdentityHash!=FixtureRow.Hash(proof.IdentityColumns.Select(c=>new KeyValuePair<string,string?>(c,row.Values[c])))||
                proof.RequiredOwnedParents.Any(p=>!proofs.ContainsKey(p)||!row.Parents.Contains(p)||!rows.ContainsKey(p)))
                throw new InvalidOperationException("Owned record identity or parent evidence changed.");
        }
        var owned=rows.Keys.Where(Owns).ToHashSet();
        var foreign=current.Where(r=>!baseline.Contents.ContainsKey(r.Key)&&!Owns(r.Key)).ToArray();
        if(current.Any(r=>!Owns(r.Key)&&r.Parents.Any(owned.Contains)))
            throw new InvalidOperationException("An unowned row references a cleanup target; retain registry for review.");
        var ordered=new List<FixtureKey>();
        while(owned.Count>0)
        {
            var leaves=owned.Where(k=>!current.Any(r=>owned.Contains(r.Key)&&r.Parents.Contains(k))).OrderBy(k=>k.Table,StringComparer.Ordinal).ThenBy(k=>k.Id,StringComparer.Ordinal).ToArray();
            if(leaves.Length==0)throw new InvalidOperationException("Cyclic fixture dependencies require reviewed recovery.");
            foreach(var key in leaves){ordered.Add(key);owned.Remove(key);}
        }
        return new(ordered,foreign.Select(r=>r.Key).ToArray());
    }
    public async Task<FixtureCleanupResult> CleanupAsync(string database,FixtureBaseline baseline,IFixtureCleanupTransaction transaction,HarnessTransactionState? state=null)
    {
        return await (state??new HarnessTransactionState()).RunAsync<FixtureCleanupResult>(transaction,async()=>
        {
            var before=await transaction.ReadLockedAsync();var plan=Plan(database,baseline,before);
            var preserved=before.Where(r=>!Owns(r.Key)).ToDictionary(r=>r.Key,r=>r.ContentHash);
            foreach(var key in plan.DeleteOrder)await transaction.DeleteExactAsync(key);
            var after=await transaction.ReadLockedAsync();var hashes=after.ToDictionary(r=>r.Key,r=>r.ContentHash);
            var ids=baseline.Contents.Keys.All(hashes.ContainsKey);var content=baseline.Preserved(after);
            var absent=after.All(r=>!Owns(r.Key));var foreign=preserved.All(p=>hashes.GetValueOrDefault(p.Key)==p.Value);
            if(!ids||!content||!absent||!foreign)throw new InvalidOperationException("Cleanup verification failed; rolling back.");
            return new(ids,content,absent,foreign,after.Count==baseline.Contents.Count,true);
        });
    }
}
