using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Services;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase5.Verify;
using SportHub.RankSeasons.Phase6.Verify;

var folder=Path.Combine(Directory.GetCurrentDirectory(),".local-database","rank-seasons-phase6",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"_"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);var fixtureFolder=folder;
var verify=args.SequenceEqual(new[]{"--verify"});
var inspect=args.Length==0 || args.SequenceEqual(new[]{"--diagnose"}) || args.SequenceEqual(new[]{"--dry-run"});
var backup=args.SequenceEqual(new[]{"--backup-source"});var recover=args.Length==2 && args[0]=="--recover";
var failures=new List<string>();var cases=new List<object>();MatchFixtures? fixtures=null;DatabaseInspection? before=null,after=null;string? cs=null,schemaBefore=null;var passed=0;
try
{
    if(!verify && !inspect && !backup && !recover)throw new InvalidOperationException("Use --diagnose (default), --dry-run, --backup-source, --verify or --recover <fixtures.json>. No apply/migrate/clone command exists.");
    await using var configured=new AppDbContextFactory().CreateDbContext([]);cs=configured.Database.GetConnectionString()!;
    before=await DatabaseInspection.ReadAsync(cs);
    await Phase5Schema.ApplyOrVerifyAsync(cs,before,false,folder);
    schemaBefore=await SchemaEvidence.FingerprintAsync(cs);
    await using(var c=FixtureRegistry.Context(cs))
        await DiagnosticArtifacts.SaveAsync(folder,await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync());
    if(backup)await SourceBackup.CaptureAsync(cs,before,folder);
    if(recover)
    {
        var path=Path.GetFullPath(args[1]);var root=Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(),".local-database","rank-seasons-phase6"))+Path.DirectorySeparatorChar;
        if(!path.StartsWith(root,StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path)!="fixtures.json")throw new InvalidOperationException("Recovery accepts only a Phase 6 workspace fixture registry.");
        fixtureFolder=Path.GetDirectoryName(path)!;fixtures=JsonSerializer.Deserialize<MatchFixtures>(await File.ReadAllTextAsync(path),FixtureRegistry.Json)??throw new InvalidOperationException("Invalid registry.");
        var parent=FixtureRegistry.Read(Path.Combine(fixtureFolder,"parents.json"));if(parent.Prefix!=fixtures.Parents.Prefix)throw new InvalidOperationException("Registry ownership differs.");fixtures.Parents=parent;
    }
    if(verify)
    {
        fixtures=new(){Parents=new(){Prefix="rs_p6_"+Guid.NewGuid().ToString("N")}};fixtures.Save(folder);
        var suite=new Phase6Suite(cs,folder,fixtures);
        foreach(var (name,test) in suite.Cases())
        {
            var count=suite.Assertions;
            try{await test();passed++;cases.Add(new{Name=name,Passed=true,Assertions=suite.Assertions-count});Console.WriteLine("PASS "+name+"; assertions="+(suite.Assertions-count));}
            catch(Exception e){var message=Safe(e);failures.Add(name+": "+message);cases.Add(new{Name=name,Passed=false,Failure=message});Console.Error.WriteLine("FAIL "+name+": "+message);}
        }
    }
}
catch(Exception e){failures.Add(Safe(e));}
finally
{
    if(fixtures is not null && cs is not null)
    {
        if(verify)
        {
            try{await using var c=FixtureRegistry.Context(cs);await DiagnosticArtifacts.SaveAsync(Path.Combine(folder,"fixture-inventory"),await new RankSeasonDiagnosticsService(c,TimeProvider.System).InspectAsync());}
            catch(Exception e){failures.Add("Fixture evidence: "+Safe(e));}
        }
        try{await fixtures.CleanupAsync(cs,fixtureFolder);}catch(Exception e){failures.Add("Cleanup blocked: "+Safe(e)+"; registry="+Path.Combine(fixtureFolder,"fixtures.json"));}
    }
    if(cs is not null && before is not null)
    {
        try
        {
            after=await DatabaseInspection.ReadAsync(cs);
            if(!before.Migrations.SequenceEqual(after.Migrations) || schemaBefore is not null && schemaBefore!=await SchemaEvidence.FingerprintAsync(cs))failures.Add("Schema/migration/trigger/index/FK fingerprint changed.");
            if(!recover && !before.RowCounts.OrderBy(p=>p.Key).SequenceEqual(after.RowCounts.OrderBy(p=>p.Key)))failures.Add("Database inventory changed.");
        }
        catch(Exception e){failures.Add("Final inspection: "+Safe(e));}
    }
    foreach(var failure in failures)Console.Error.WriteLine("FAIL "+failure);
    var success=verify && passed==16 && failures.Count==0 && fixtures?.Cleaned==true;
    await File.WriteAllTextAsync(Path.Combine(folder,"results.json"),JsonSerializer.Serialize(new{
        Cases=cases,Passed=passed,Failures=failures,Before=before,After=after,SchemaFingerprint=schemaBefore,
        FixturePrefix=fixtures?.Parents.Prefix,FixturesCleaned=fixtures?.Cleaned==true,MysqlTested=success,
        LegacyDiagnosticsVerified=success,EmptySeasonPolicyApproved=false,BackupRestoreRehearsalVerified=false,ProductionFinalizeEnabled=false},FixtureRegistry.Json));
    if(failures.Count>0 && !File.Exists(Path.Combine(folder,"readiness.md")))
        await File.WriteAllTextAsync(Path.Combine(folder,"readiness.md"),"# Readiness unavailable\n\nPreflight/inspection failed. Do not classify this installation as CLEAN. Production finalize remains disabled.\n");
    Console.WriteLine($"RESULT Passed={passed} Failed={failures.Count}; MYSQL_TESTED={(success?"YES":"NO")}; FIXTURES_CLEANED={fixtures?.Cleaned}; EMPTY_SEASON_POLICY_APPROVED=NO; BACKUP_RESTORE_REHEARSAL_VERIFIED=NO; PRODUCTION_FINALIZE_ENABLED=NO");
    Console.WriteLine("Evidence: "+folder);
}
return failures.Count==0?0:1;
static string Safe(Exception e)=>e switch{MySqlException m=>"MySQL error "+m.Number,DbUpdateException{InnerException:MySqlException m}=>"DbUpdateException MySQL error "+m.Number,_=>e.GetType().Name+": "+e.Message};
