using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.RankSeasons.Phase2.Verify;

var runDirectory = Path.Combine(Directory.GetCurrentDirectory(), ".local-database", "rank-seasons-phase2",
    DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "_" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(runDirectory);
var evidence = new VerificationEvidence();
string? connectionString = null;
FixtureRegistry? registry = null;
string? registryPath = null;
var inspectOnly = args.SequenceEqual(new[] { "--inspect" });
var recover = args.Length == 2 && args[0] == "--recover";
try
{
    if (!inspectOnly && !recover && !args.SequenceEqual(new[] { "--verify" }))
        throw new InvalidOperationException("Use --inspect, --verify or --recover <registry.json>.");
    await using var configured = new AppDbContextFactory().CreateDbContext([]);
    connectionString = configured.Database.GetConnectionString()!;
    // Guard the effective destination BEFORE opening any database connection.
    evidence.Before = await DatabaseInspection.ReadAsync(connectionString);
    if (recover)
    {
        registryPath = Path.GetFullPath(args[1]);
        registry = FixtureRegistry.Read(registryPath);
        Console.WriteLine("Recovering only recorded fixture IDs from: " + registryPath);
    }
    else if (!inspectOnly)
    {
        registry = new();
        registryPath = Path.Combine(runDirectory, "registry.json");
        registry.Save(registryPath);
        Console.WriteLine("Fixture prefix: " + registry.Prefix + "; registry: " + registryPath);
        foreach (var (name, test) in new FinalizeSuite(connectionString, registry, registryPath).Cases())
        {
            try
            {
                await test();
                evidence.Cases.Add(new(name, true, null));
                Console.WriteLine("PASS " + name);
            }
            catch (Exception exception)
            {
                var failure = SafeFailure(exception);
                evidence.Cases.Add(new(name, false, failure));
                Console.Error.WriteLine("FAIL " + name + ": " + failure);
            }
        }
    }
}
catch (Exception exception) { evidence.Failures.Add(SafeFailure(exception)); }
finally
{
    if (registry is not null && connectionString is not null && registryPath is not null)
    {
        evidence.RegistryPath = registryPath;
        try
        {
            await registry.CleanupAsync(connectionString, registryPath);
            evidence.FixturesCleaned = true;
        }
        catch (Exception exception)
        {
            evidence.Failures.Add("Cleanup blocked: " + SafeFailure(exception) + "; retained IDs: " + registryPath);
        }
    }
    if (evidence.Before is not null && connectionString is not null)
    {
        try
        {
            evidence.After = await DatabaseInspection.ReadAsync(connectionString);
            if (!recover && !evidence.Before.RowCounts.OrderBy(p => p.Key).SequenceEqual(evidence.After.RowCounts.OrderBy(p => p.Key)))
                evidence.Failures.Add("Row counts differ from pre-test inventory.");
            if (!evidence.Before.Migrations.SequenceEqual(evidence.After.Migrations)) evidence.Failures.Add("Migration history changed.");
        }
        catch (Exception exception) { evidence.Failures.Add("Post-inspection: " + SafeFailure(exception)); }
    }
    evidence.MysqlTested = !inspectOnly && !recover && evidence.Cases.Count == 7 && evidence.Cases.All(c => c.Passed) &&
        evidence.FixturesCleaned && evidence.Failures.Count == 0;
    var resultPath = Path.Combine(runDirectory, "results.json");
    File.WriteAllText(resultPath, JsonSerializer.Serialize(evidence, FixtureRegistry.Json));
    foreach (var failure in evidence.Failures) Console.Error.WriteLine("FAIL " + failure);
    Console.WriteLine($"RESULT Passed={evidence.Cases.Count(c => c.Passed)} Failed={evidence.Cases.Count(c => !c.Passed) + evidence.Failures.Count}");
    Console.WriteLine($"MYSQL_TESTED: {(evidence.MysqlTested ? "YES" : "NO")}; FIXTURES_CLEANED: {(evidence.FixturesCleaned ? "YES" : "N/A")}; PRODUCTION_FINALIZE_ENABLED: NO");
    Console.WriteLine("Evidence: " + resultPath);
}
return evidence.Failures.Count == 0 && evidence.Cases.All(c => c.Passed) ? 0 : 1;

static string SafeFailure(Exception exception) => exception switch
{
    MySqlException mysql => $"MySqlException number={mysql.Number}",
    DbUpdateException { InnerException: MySqlException mysql } => $"DbUpdateException/MySQL number={mysql.Number}",
    _ => exception.GetType().Name + ": " + exception.Message
};

internal sealed record CaseEvidence(string Name, bool Passed, string? Failure);
internal sealed class VerificationEvidence
{
    public DatabaseInspection? Before { get; set; }
    public DatabaseInspection? After { get; set; }
    public List<CaseEvidence> Cases { get; } = [];
    public List<string> Failures { get; } = [];
    public string? RegistryPath { get; set; }
    public bool FixturesCleaned { get; set; }
    public bool MysqlTested { get; set; }
    public bool ProductionFinalizeEnabled => false;
}
