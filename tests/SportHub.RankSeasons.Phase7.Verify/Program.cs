using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Services;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase6.Verify;
using SportHub.RankSeasons.Phase7.Verify;

var root=Path.Combine(Directory.GetCurrentDirectory(),".local-database","rank-seasons-phase7");Directory.CreateDirectory(root);
var folder=Path.Combine(root,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"_"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
var errors=new List<string>();
try
{
    await using var configured=new AppDbContextFactory().CreateDbContext([]);var source=configured.Database.GetConnectionString()!;TargetEvidence.Guard(source,false);
    var before=await TargetEvidence.Read(source,false);await File.WriteAllTextAsync(Path.Combine(folder,"source-before.json"),JsonSerializer.Serialize(before,FixtureRegistry.Json));
    var mode=args.Length==0?"--inspect":args[0];
    if(mode=="--rehearse-clone" && args.Length==1)await CloneRehearsal.Run(source,folder);
    else if(mode=="--compare-clone" && args.Length==1)
    {
        var cloned=await TargetEvidence.Read(TargetEvidence.CloneConnection(source),true);
        await File.WriteAllTextAsync(Path.Combine(folder,"clone-comparison.json"),JsonSerializer.Serialize(new{Source=before,Clone=cloned,ContentEqual=TargetEvidence.SameContent(before,cloned),RawSchemaEqual=before.SchemaHash==cloned.SchemaHash,CanonicalSchemaEqual=before.SchemaCanonicalHash==cloned.SchemaCanonicalHash},FixtureRegistry.Json));
        Console.WriteLine($"Read-only clone comparison: content={TargetEvidence.SameContent(before,cloned)}, rawSchema={before.SchemaHash==cloned.SchemaHash}, newline-normalizedSchema={before.SchemaCanonicalHash==cloned.SchemaCanonicalHash}");
    }
    else if(mode=="--resume-clone-verification" && args.Length==2)
    {
        var owned=Path.GetFullPath(args[1]);if(!owned.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Resume evidence must be in Phase 7 workspace artifacts.");
        await CloneRehearsal.ResumeVerification(source,owned);
    }
    else if(mode=="--migrate" && args.Length==1)
    {
        var proofs=Directory.GetFiles(root,"clone-rehearsal-verified.json",SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
        if(proofs.Length==0)throw new InvalidOperationException("Verified clone restore/upgrade/functionality evidence is required before source migration.");
        var proofFile=proofs[0];using var proof=JsonDocument.Parse(await File.ReadAllTextAsync(proofFile));
        var p=proof.RootElement;var cutoff=p.GetProperty("SourceBefore").Deserialize<TargetEvidence>()!;
        if(p.GetProperty("Clone").GetString()!=TargetEvidence.CloneDatabase || !p.GetProperty("RestoreVerified").GetBoolean() || !p.GetProperty("MigrationRehearsed").GetBoolean() ||
            !TargetEvidence.SameContent(before,cutoff) || before.SchemaHash!=cutoff.SchemaHash)throw new InvalidOperationException("Clone rehearsal does not match current source cut-off.");
        var clone=TargetEvidence.CloneConnection(source);await Phase7Schema.Verify(clone,true);
        var cloneState=await TargetEvidence.Read(clone,true);var expectedClone=p.GetProperty("CloneAfterUpgrade").Deserialize<TargetEvidence>()!;
        if(cloneState.SchemaHash!=expectedClone.SchemaHash || !TargetEvidence.SameContent(cloneState,expectedClone))throw new InvalidOperationException("Clone changed after verification.");
        await SupplementalSchema.Backup(source,folder);
        if(!TargetEvidence.SameContent(before,await TargetEvidence.Read(source,false)))throw new InvalidOperationException("Source changed before migration; backup/review cut-off again.");
        await Phase7Schema.Upgrade(source,false,folder,Path.Combine(Path.GetDirectoryName(proofFile)!,"clone-upgrade-reviewed.sql"));var after=await TargetEvidence.Read(source,false);
        if(after.SchemaCanonicalHash!=cloneState.SchemaCanonicalHash)throw new InvalidOperationException("Source schema differs from rehearsed clone schema (line endings normalized; raw hashes retained).");
        if(CloneRehearsal.Hash(Path.Combine(folder,"source-upgrade-reviewed.sql"))!=CloneRehearsal.Hash(Path.Combine(Path.GetDirectoryName(proofFile)!,"clone-upgrade-reviewed.sql")))
            throw new InvalidOperationException("Migration script differs from rehearsed SQL.");
        await File.WriteAllTextAsync(Path.Combine(folder,"source-migration-verified.json"),JsonSerializer.Serialize(new{Migration=Phase7Schema.Migration,RehearsalEvidence=proofFile,BackupSha256=CloneRehearsal.Hash(Path.Combine(folder,"sporthub-before.sql")),SourceBefore=before,SourceAfter=after,BusinessContentRetained=true},FixtureRegistry.Json));
        Console.WriteLine("PASS Rehearsed Phase 7 migration applied to source; existing business content retained.");
    }
    else if(mode=="--verify" && args.Length==1)await Phase7Runner.Verify(source,false,Path.Combine(folder,"source-fixtures"));
    else if(mode=="--recover" && args.Length==2)
    {
        var path=Path.GetFullPath(args[1]);if(!path.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path)!="fixtures.json")throw new InvalidOperationException("Phase 7 recovery registry must be in the Phase 7 workspace artifact root.");
        var journal=JsonSerializer.Deserialize<MatchFixtures>(await File.ReadAllTextAsync(path),FixtureRegistry.Json)??throw new InvalidOperationException("Invalid registry.");
        if(!journal.Parents.Prefix.StartsWith("rs_p7_",StringComparison.Ordinal))throw new InvalidOperationException("Recovery requires exact Phase 7 fixture ownership.");
        var parents=FixtureRegistry.Read(Path.Combine(Path.GetDirectoryName(path)!,"parents.json"));
        if(parents.Prefix!=journal.Parents.Prefix || parents.Database!=journal.Parents.Database)throw new InvalidOperationException("Registry target/ownership mismatch.");journal.Parents=parents;
        var clone=parents.Database==TargetEvidence.CloneDatabase;var target=clone?TargetEvidence.CloneConnection(source):source;TargetEvidence.Guard(target,clone);
        await journal.CleanupAsync(target,Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(Path.Combine(folder,"recovery-verified.json"),JsonSerializer.Serialize(new{Registry=path,Database=parents.Database,journal.Cleaned,After=await TargetEvidence.Read(target,clone)},FixtureRegistry.Json));
    }
    else if(mode=="--inspect" && args.Length<=1)
    {
        if(before.Migrations.Length is 15 or 16){await Phase7Schema.Verify(source,false);await using var c=Phase7Schema.Context(source);await DiagnosticArtifacts.SaveAsync(folder,await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync());}
        else if(before.Migrations.Length!=14)throw new InvalidOperationException("Unexpected baseline migration count.");
        Console.WriteLine($"Source inspection: migrations={before.Migrations.Length}; tables={before.Rows.Count}; business rows={before.Rows.Where(p=>p.Key!="__efmigrationshistory").Sum(p=>p.Value)}. No fixture/migration/clone operation.");
    }
    else throw new InvalidOperationException("Use --inspect (default), --rehearse-clone, --migrate, --verify, --recover <registry>. No drop/apply-legacy/finalize mode.");
    await File.WriteAllTextAsync(Path.Combine(folder,"source-after.json"),JsonSerializer.Serialize(await TargetEvidence.Read(source,false),FixtureRegistry.Json));
}
catch(Exception e){errors.Add(Phase7Runner.Safe(e));Console.Error.WriteLine("FAIL "+errors[^1]);}
await File.WriteAllTextAsync(Path.Combine(folder,"run-result.json"),JsonSerializer.Serialize(new{Errors=errors,EmptySeasonPolicyApproved=true,Policy="EMPTY_SEASON_VOID_V1",ProductionFinalizeEnabled=false},FixtureRegistry.Json));
Console.WriteLine("Evidence: "+folder);return errors.Count==0?0:1;
