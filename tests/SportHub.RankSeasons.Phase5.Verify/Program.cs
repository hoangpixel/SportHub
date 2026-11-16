using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.RankSeasons.Phase2.Verify;
using SportHub.RankSeasons.Phase3.Verify;
using SportHub.RankSeasons.Phase4.Verify;
using SportHub.RankSeasons.Phase5.Verify;

var folder=Path.Combine(Directory.GetCurrentDirectory(),".local-database","rank-seasons-phase5",DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"_"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(folder);
var fixtureFolder=folder;
var failures=new List<string>();
var cases=new List<object>();
MatchFixtures? fixtures=null;
DatabaseInspection? before=null,after=null;
string? connection=null;
var passed=0;
var verify=args.SequenceEqual(new[]{"--verify"});
var migrate=args.SequenceEqual(new[]{"--migrate"});
var inspect=args.SequenceEqual(new[]{"--inspect"});
var recover=args.Length==2 && args[0]=="--recover";
try
{
    if(!verify && !migrate && !inspect && !recover) throw new InvalidOperationException("Use --inspect, --migrate, --verify or --recover <fixtures.json>.");
    await using var configuration=new AppDbContextFactory().CreateDbContext([]);
    connection=configuration.Database.GetConnectionString()!;
    before=await DatabaseInspection.ReadAsync(connection,allowPendingEnrollment:true);
    await File.WriteAllTextAsync(Path.Combine(folder,"before.json"),JsonSerializer.Serialize(before,FixtureRegistry.Json));
    await Phase5Schema.ApplyOrVerifyAsync(connection,before,migrate,folder);
    if(migrate) before=await DatabaseInspection.ReadAsync(connection);
    if(recover)
    {
        var recoveryPath=Path.GetFullPath(args[1]);
        var allowedRoot=Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(),".local-database","rank-seasons-phase5"))+Path.DirectorySeparatorChar;
        if(!recoveryPath.StartsWith(allowedRoot,StringComparison.OrdinalIgnoreCase) || Path.GetFileName(recoveryPath)!="fixtures.json")
            throw new InvalidOperationException("Recovery only accepts a Phase 5 workspace fixture registry.");
        fixtureFolder=Path.GetDirectoryName(recoveryPath)!;
        fixtures=JsonSerializer.Deserialize<MatchFixtures>(await File.ReadAllTextAsync(recoveryPath),FixtureRegistry.Json)??throw new InvalidOperationException("Invalid registry.");
        var parents=FixtureRegistry.Read(Path.Combine(fixtureFolder,"parents.json"));
        if(parents.Prefix!=fixtures.Parents.Prefix) throw new InvalidOperationException("Recovery prefixes differ.");
        fixtures.Parents=parents;
    }
    if(verify)
    {
        fixtures=new(){Parents=new(){Prefix="rs_p5_"+Guid.NewGuid().ToString("N")}}; fixtures.Save(folder);
        var suite=new Phase5Suite(connection,folder,fixtures);
        foreach(var (name,test) in suite.Cases())
        {
            var assertions=suite.Assertions;
            try {await test();passed++;cases.Add(new{Name=name,Passed=true,Assertions=suite.Assertions-assertions});Console.WriteLine("PASS "+name+"; assertions="+(suite.Assertions-assertions));}
            catch(Exception exception) {var message=Safe(exception);failures.Add(name+": "+message);cases.Add(new{Name=name,Passed=false,Failure=message});Console.Error.WriteLine("FAIL "+name+": "+message);}
        }
    }
}
catch(Exception exception){failures.Add(Safe(exception));}
finally
{
    if(fixtures is not null && connection is not null)
    {
        if(verify)
        {
            try { await Phase5Evidence.SaveAsync(connection,fixtures,folder); }
            catch(Exception exception){failures.Add("Evidence export: "+Safe(exception));}
        }
        try {await fixtures.CleanupAsync(connection,fixtureFolder);}
        catch(Exception exception){failures.Add("Cleanup blocked: "+Safe(exception)+"; registry="+Path.Combine(fixtureFolder,"fixtures.json"));}
    }
    if(connection is not null && before is not null)
    {
        try
        {
            after=await DatabaseInspection.ReadAsync(connection,allowPendingEnrollment:true);
            if(!migrate && !before.Migrations.SequenceEqual(after.Migrations)) failures.Add("EF history changed unexpectedly.");
            if(verify && !before.RowCounts.OrderBy(p=>p.Key).SequenceEqual(after.RowCounts.OrderBy(p=>p.Key))) failures.Add("Before/after inventory mismatch.");
        }
        catch(Exception exception){failures.Add("Final inspection: "+Safe(exception));}
    }
    foreach(var failure in failures)Console.Error.WriteLine("FAIL "+failure);
    var success=verify && passed==17 && failures.Count==0 && fixtures?.Cleaned==true;
    var evidence=new{Cases=cases,Passed=passed,Failures=failures,Before=before,After=after,FixturePrefix=fixtures?.Parents.Prefix,
        FixturesCleaned=fixtures?.Cleaned==true,MysqlTested=success,RankedPolicy="TEAM_ELO_AVG_FULL_DELTA_V1",ProductionFinalizeEnabled=false};
    await File.WriteAllTextAsync(Path.Combine(folder,"results.json"),JsonSerializer.Serialize(evidence,FixtureRegistry.Json));
    Console.WriteLine($"RESULT Passed={passed} Failed={failures.Count}; MYSQL_TESTED={(success?"YES":"NO")}; FIXTURES_CLEANED={fixtures?.Cleaned}; PRODUCTION_FINALIZE_ENABLED=NO");
    Console.WriteLine("Evidence: "+folder);
}
return failures.Count==0?0:1;

static string Safe(Exception exception)=>exception switch
{
    MySqlException mysql=>$"MySQL error {mysql.Number}: {mysql.Message}",
    DbUpdateException{InnerException:MySqlException mysql}=>$"DbUpdateException MySQL error {mysql.Number}",
    _=>exception.GetType().Name+": "+exception.Message
};
