using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;

namespace SportHub.RankSeasons.Phase11.Verify;

public sealed record HarnessTarget(string Host,int Port,string Schema)
{
    public void Validate(){if(Host!="localhost"||Port!=3306||Schema!=E2EFixtureOwnership.Database)throw new InvalidDataException("Unapproved journal target.");}
}
public sealed record BaselineRecord(FixtureKey Key,string Hash);
public sealed record PendingChild(string Table,Dictionary<string,string?> Fields,string Operation,FixtureKey[] Parents,string[]? Identity=null);
public sealed record HarnessOperation(string Id,string Kind,string Path,string IntentHash,string State,string? ReceiptHash=null,string? Receipt=null);
public sealed record HarnessAttempt(string Id,string Kind,FixtureKey[] Keys,HarnessTransactionPhase Phase,string? ErrorType=null,string? RollbackErrorType=null);
public sealed record HarnessJournalState(int Version,HarnessTarget Target,string RunId,string SchemaHash,BaselineRecord[] Baseline,
    FixtureProof[] Proofs,PendingChild[] PendingChildren,HarnessOperation[] Operations,HarnessAttempt[] Attempts)
{
    public int[] ScheduledSeasonIds {get;init;}=[];
    public void Validate()
    {
        if(Version!=3)throw new InvalidDataException("LEGACY_REVIEW_REQUIRED: complete version 3 proofs required.");
        if(Target is null||!Guid.TryParseExact(RunId,"N",out _)||!Hex(SchemaHash)||Baseline is null||Proofs is null||PendingChildren is null||Operations is null||Attempts is null)throw new InvalidDataException("Incomplete journal structure.");
        Target.Validate();bool Key(FixtureKey? k)=>k is not null&&k.Schema==Target.Schema&&!string.IsNullOrWhiteSpace(k.Table)&&!string.IsNullOrWhiteSpace(k.Id);
        if(Baseline.Any(b=>b is null||!Key(b.Key)||!Hex(b.Hash))||Baseline.Select(b=>b.Key).Distinct().Count()!=Baseline.Length||
           Proofs.Any(p=>p is null||!Key(p.Key)||p.RequiredOwnedParents is null||p.RequiredOwnedParents.Any(k=>!Key(k))||p.IdentityColumns is null||p.IdentityColumns.Length==0||p.IdentityColumns.Any(string.IsNullOrWhiteSpace)||string.IsNullOrWhiteSpace(p.Operation)||!Hex(p.IdentityHash))||
           Proofs.Select(p=>p.Key).Distinct().Count()!=Proofs.Length||Proofs.Any(p=>Baseline.Any(b=>b.Key==p.Key)))throw new InvalidDataException("Invalid/duplicate baseline or ownership evidence.");
        var owned=new E2EFixtureOwnership();owned.Restore(Proofs);
        if(ScheduledSeasonIds is null||ScheduledSeasonIds.Distinct().Count()!=ScheduledSeasonIds.Length||ScheduledSeasonIds.Any(id=>!Proofs.Any(p=>p.Key.Table.Equals("rankseasons",StringComparison.OrdinalIgnoreCase)&&p.Key.Id==JsonSerializer.Serialize(new[]{id.ToString(System.Globalization.CultureInfo.InvariantCulture)}))))throw new InvalidDataException("Unproven scheduler scope.");
        if(PendingChildren.Any(p=>p is null||p.Fields is null||p.Fields.Count==0||string.IsNullOrWhiteSpace(p.Table)||string.IsNullOrWhiteSpace(p.Operation)||p.Parents is null||p.Parents.Length==0||p.Parents.Any(k=>!Key(k)||!owned.Owns(k))||p.Identity?.Any(k=>!p.Fields.ContainsKey(k))==true))throw new InvalidDataException("Incomplete natural-key proof.");
        if(Operations.Any(o=>o is null||!Guid.TryParseExact(o.Id,"N",out _)||string.IsNullOrWhiteSpace(o.Kind)||string.IsNullOrWhiteSpace(o.Path)||!Hex(o.IntentHash)||o.State is not ("PENDING" or "CONFIRMED")||o.State=="CONFIRMED"&&(!Hex(o.ReceiptHash)||o.Receipt is null||o.ReceiptHash!=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(o.Receipt)))))||Operations.Select(o=>o.Id).Distinct().Count()!=Operations.Length)throw new InvalidDataException("Incomplete operation receipt.");
        if(Attempts.Any(a=>a is null||!Guid.TryParseExact(a.Id,"N",out _)||string.IsNullOrWhiteSpace(a.Kind)||a.Keys is null||a.Keys.Any(k=>!owned.Owns(k))||!Enum.IsDefined(a.Phase))||Attempts.Select(a=>a.Id).Distinct().Count()!=Attempts.Length)throw new InvalidDataException("Invalid transaction manifest.");
        if(Attempts.Any(a=>new[]{a.ErrorType,a.RollbackErrorType}.Any(v=>v is not null&&!Regex.IsMatch(v,@"^[A-Za-z0-9_.+`]+$"))))throw new InvalidDataException("Only redacted error type metadata is allowed.");
    }
    public bool RecoveryBlocked=>Operations.Any(o=>o.State!="CONFIRMED")||PendingChildren.Length!=0||Attempts.Any(a=>a.Phase is not (HarnessTransactionPhase.COMMITTED_CONFIRMED or HarnessTransactionPhase.ROLLED_BACK_CONFIRMED));
    public void ValidateSuccessor(HarnessJournalState next)
    {
        if(Proofs.Any(p=>!next.Proofs.Any(n=>JsonSerializer.Serialize(n)==JsonSerializer.Serialize(p)))||Operations.Any(o=>!next.Operations.Any(n=>n.Id==o.Id&&n.Kind==o.Kind&&n.Path==o.Path&&n.IntentHash==o.IntentHash&&(o.State=="PENDING"||n==o))))throw new InvalidDataException("Receipt evidence cannot be removed or rewritten.");
        if(ScheduledSeasonIds.Except(next.ScheduledSeasonIds).Any()||PendingChildren.Any(p=>!next.PendingChildren.Any(n=>JsonSerializer.Serialize(n)==JsonSerializer.Serialize(p))&&
            !next.Proofs.Any(n=>!Proofs.Any(old=>old.Key==n.Key)&&n.Operation==p.Operation&&n.RequiredOwnedParents.SequenceEqual(p.Parents))))throw new InvalidDataException("Pending child/scheduler evidence cannot silently disappear.");
        foreach(var a in Attempts)
        {
            var n=next.Attempts.SingleOrDefault(n=>n.Id==a.Id);
            if(n is null||n.Kind!=a.Kind||!n.Keys.SequenceEqual(a.Keys)||!Allowed(a.Phase,n.Phase)||a.ErrorType is not null&&a.ErrorType!=n.ErrorType||a.RollbackErrorType is not null&&a.RollbackErrorType!=n.RollbackErrorType)throw new InvalidDataException("Invalid durable transaction transition.");
        }
        static bool Allowed(HarnessTransactionPhase a,HarnessTransactionPhase b)=>a==b||a switch
        {
            HarnessTransactionPhase.NOT_STARTED=>b is HarnessTransactionPhase.PREPARED or HarnessTransactionPhase.ROLLED_BACK_CONFIRMED or HarnessTransactionPhase.UNKNOWN,
            HarnessTransactionPhase.PREPARED=>b is HarnessTransactionPhase.IN_PROGRESS or HarnessTransactionPhase.ROLLED_BACK_CONFIRMED or HarnessTransactionPhase.UNKNOWN,
            HarnessTransactionPhase.IN_PROGRESS=>b is HarnessTransactionPhase.COMMIT_PENDING or HarnessTransactionPhase.ROLLED_BACK_CONFIRMED or HarnessTransactionPhase.UNKNOWN,
            HarnessTransactionPhase.COMMIT_PENDING=>b is HarnessTransactionPhase.COMMITTED_CONFIRMED or HarnessTransactionPhase.UNKNOWN,
            _=>false
        };
    }
    public static bool Hex(string? s)=>s is not null&&Regex.IsMatch(s,"^[A-F0-9]{64}$");
    public static string BaselineSeal(IEnumerable<BaselineRecord> records)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
        records.OrderBy(r=>r.Key.Schema,StringComparer.Ordinal).ThenBy(r=>r.Key.Table,StringComparer.Ordinal).ThenBy(r=>r.Key.Id,StringComparer.Ordinal).ToArray()))));
}

// Append-only immutable generations avoid a Windows replace/delete fallback and preserve the previous copy.
// Temp files are never promoted on recovery. Their presence is an interruption, not a valid receipt.
public sealed class HarnessJournal
{
    [DllImport("kernel32.dll",EntryPoint="MoveFileExW",CharSet=CharSet.Unicode,SetLastError=true)]
    [return:MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveWriteThrough(string existing,string destination,uint flags);
    [DllImport("libc",EntryPoint="open",SetLastError=true)] private static extern int OpenDirectory(string path,int flags);
    [DllImport("libc",EntryPoint="fsync",SetLastError=true)] private static extern int Sync(int descriptor);
    [DllImport("libc",EntryPoint="close")] private static extern int Close(int descriptor);
    private static void SyncDirectory(string path)
    {
        var fd=OpenDirectory(path,0x10000); // Linux O_RDONLY | O_DIRECTORY
        if(fd<0)throw new IOException("Directory durability unavailable.");
        try{if(Sync(fd)!=0)throw new IOException("Directory durability unavailable.");}finally{Close(fd);}
    }
    private static void EnsureDirectory(string path)
    {
        if(!OperatingSystem.IsWindows()&&!OperatingSystem.IsLinux())throw new PlatformNotSupportedException("No reviewed durable publication protocol for this platform.");
        var missing=new List<string>();var next=Path.GetFullPath(path);
        while(!Directory.Exists(next)){missing.Add(next);next=Path.GetDirectoryName(next)??throw new IOException("Missing journal volume.");}
        Directory.CreateDirectory(path);
        if(OperatingSystem.IsLinux())foreach(var created in missing.AsEnumerable().Reverse())SyncDirectory(Path.GetDirectoryName(created)!);
    }
    public sealed record Envelope(int Format,long Sequence,string PreviousHash,string Payload,string Hash);
    private readonly string directory;
    public HarnessJournal(string directory){this.directory=Path.GetFullPath(directory);}
    private static string Digest(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Seal(long seq,string prior,string payload)=>Digest(JsonSerializer.Serialize(new{Sequence=seq,PreviousHash=prior,Payload=payload}));
    public static void AtomicArtifact(string path,string contents,Action<string>? fault=null)
    {
        path=Path.GetFullPath(path);EnsureDirectory(Path.GetDirectoryName(path)!);
        // No overwrite of prior artifacts, even when a previous run was interrupted.
        var temp=path+"."+Guid.NewGuid().ToString("N")+".pending";
        using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough))
        {var bytes=Encoding.UTF8.GetBytes(contents);stream.Write(bytes);stream.Flush(true);}
        fault?.Invoke("AFTER_FLUSH_BEFORE_RENAME");
        if(OperatingSystem.IsWindows())
        {
            // MOVEFILE_WRITE_THROUGH; no REPLACE_EXISTING and no cross-volume COPY_ALLOWED.
            if(!MoveWriteThrough(temp,path,0x8))throw new IOException("Atomic write-through publication failed; preserve pending file.");
        }
        else{File.Move(temp,path,false);SyncDirectory(Path.GetDirectoryName(path)!);}
        fault?.Invoke("AFTER_RENAME");
    }
    public HarnessJournalState? Read(bool allowEmpty=false)
    {
        if(!Directory.Exists(directory)){if(allowEmpty)return null;throw new InvalidDataException("Missing journal; no recovery authorized.");}
        if(Directory.EnumerateFiles(directory,"*.pending").Any())throw new InvalidDataException("Interrupted write; preserve artifacts for review.");
        var files=Directory.EnumerateFiles(directory,"*.json").Order(StringComparer.Ordinal).ToArray();
        if(files.Length==0){if(allowEmpty)return null;throw new InvalidDataException("Missing journal generations.");}
        long sequence=0;string previous="GENESIS";HarnessJournalState? state=null;
        foreach(var file in files)
        {
            try
            {
                var e=JsonSerializer.Deserialize<Envelope>(File.ReadAllText(file))??throw new InvalidDataException();
                if(e.Format!=3||e.Sequence!=++sequence||Path.GetFileName(file)!=sequence.ToString("D12")+".json"||e.PreviousHash!=previous||e.Hash!=Seal(e.Sequence,e.PreviousHash,e.Payload))throw new InvalidDataException();
                var next=JsonSerializer.Deserialize<HarnessJournalState>(e.Payload)??throw new InvalidDataException();next.Validate();
                if(state is not null&&(state.RunId!=next.RunId||state.Target!=next.Target||state.SchemaHash!=next.SchemaHash||JsonSerializer.Serialize(state.Baseline)!=JsonSerializer.Serialize(next.Baseline)))throw new InvalidDataException();
                state?.ValidateSuccessor(next);
                state=next;previous=e.Hash;
            }
            catch(Exception e) when(e is JsonException or InvalidDataException or InvalidOperationException or ArgumentException or NullReferenceException){throw new InvalidDataException("Corrupted/incomplete journal; no recovery authorized.");}
        }
        return state;
    }
    public void Append(HarnessJournalState state,Action<string>? fault=null)
    {
        state.Validate();EnsureDirectory(directory);
        using var lease=new FileStream(Path.Combine(directory,"writer.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var prior=Read(true);
        if(prior is not null&&(prior.RunId!=state.RunId||prior.Target!=state.Target||prior.SchemaHash!=state.SchemaHash||JsonSerializer.Serialize(prior.Baseline)!=JsonSerializer.Serialize(state.Baseline)))throw new InvalidDataException("Journal identity/baseline cannot change.");
        prior?.ValidateSuccessor(state);
        var files=Directory.EnumerateFiles(directory,"*.json").Order(StringComparer.Ordinal).ToArray();var seq=files.LongLength+1;
        var last=files.Length==0?"GENESIS":JsonSerializer.Deserialize<Envelope>(File.ReadAllText(files[^1]))!.Hash;
        var payload=JsonSerializer.Serialize(state);var envelope=new Envelope(3,seq,last,payload,Seal(seq,last,payload));
        AtomicArtifact(Path.Combine(directory,seq.ToString("D12")+".json"),JsonSerializer.Serialize(envelope),fault);
    }
    public string Tip()
    {
        _=Read();var file=Directory.EnumerateFiles(directory,"*.json").Order(StringComparer.Ordinal).Last();
        return JsonSerializer.Deserialize<Envelope>(File.ReadAllText(file))!.Hash;
    }
    public static HarnessJournalState LoadRecovery(string directory)
    {
        var legacy=Path.Combine(directory,"scenario-registry.json");
        if(File.Exists(legacy))throw new InvalidDataException("LEGACY_REVIEW_REQUIRED: legacy artifacts cannot enter automatic recovery.");
        if(!Directory.Exists(Path.Combine(directory,"journal-v3")))
        {
            if(File.Exists(legacy))throw new InvalidDataException("LEGACY_REVIEW_REQUIRED: ID lists/v2 snapshots cannot become confirmed v3 proofs.");
            throw new InvalidDataException("Missing recovery journal.");
        }
        return new HarnessJournal(Path.Combine(directory,"journal-v3")).Read()!;
    }
}
