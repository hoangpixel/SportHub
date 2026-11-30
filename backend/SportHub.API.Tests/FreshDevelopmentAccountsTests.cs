using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using Xunit;

namespace SportHub.API.Tests;

public sealed class FreshDevelopmentAccountsTests
{
    private const string Password = "synthetic-demo-password";
    private static IConfiguration Config(string database = "student_demo_2026", string? key = null, string? value = null)
    {
        var values = new Dictionary<string, string?>
        {
            [FreshDevelopmentAccountsInitializer.OptIn] = "true",
            ["DemoAccounts:SharedPassword"] = Password,
            ["ConnectionStrings:DefaultConnection"] = $"Server=localhost;Database={database};User ID=demo_account;Password=synthetic-db-only;"
        };
        if (key is not null) values[key] = value;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Theory]
    [InlineData("student_demo_2026")]
    [InlineData("different_group_database")]
    [InlineData("sporthub_development")]
    [InlineData("sporthub_dotnet")]
    public void FreshDevelopmentAdmissionAcceptsCustomNamesWithoutRelaxingOldCommands(string database)
    {
        var config = Config(database);
        Assert.True(FreshDevelopmentAccountsInitializer.ValidateStartup(config, new Env("Development"), []));
        var target = FreshDevelopmentAccountsInitializer.RequireTarget(config.GetConnectionString("DefaultConnection"));
        Assert.Equal(database, target.Database);
        Assert.False(new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(target.Connection).Pooling);
        Assert.DoesNotContain("synthetic-db-only", target.ToString());
        Assert.DoesNotContain("synthetic-db-only", JsonSerializer.Serialize(target));
        Assert.Throws<InvalidOperationException>(() => DevelopmentDemoAccountsCommand.Validate(config, new Env("Development"), [DevelopmentDemoAccountsCommand.Flag]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("false")]
    public void MissingOrFalseOptInDoesNotEvenRequireAConnection(string? optIn)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { [FreshDevelopmentAccountsInitializer.OptIn] = optIn }).Build();
        Assert.False(FreshDevelopmentAccountsInitializer.ValidateStartup(config, new Env("Development"), []));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void EnabledOutsideDevelopmentRefusesBeforeAnyIo(string environment) =>
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.ValidateStartup(Config(), new Env(environment), []));

    [Theory]
    [InlineData("sporthub")]
    [InlineData("SPORTHUB_MANUAL_TEST")]
    [InlineData("sporthub_rs_e2e")]
    [InlineData("sporthub_rs_e2e_phase143b")]
    [InlineData("sporthub_rs_e2e_copy")]
    [InlineData("lecturer_acceptance_2026")]
    [InlineData("app_production")]
    [InlineData("app_uat")]
    [InlineData("nghiem_thu")]
    [InlineData("mysql")]
    public void ProtectedOrRecognizableProductionDatabaseRefusedEvenIfAssumedEmpty(string database) =>
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.ValidateStartup(Config(database), new Env("Development"), []));

    [Theory]
    [InlineData("Server=remote.example;Database=student_demo;User ID=demo_account;Password=synthetic;")]
    [InlineData("Server=localhost;Database=student_demo;User ID=mysql.sys;Password=synthetic;")]
    [InlineData("Server=localhost;Database=student_demo;User ID=demo_account;Password=synthetic;AllowLoadLocalInfile=true;")]
    public void RemoteSystemAccountsAndUnsafeTransportOptionsRefused(string connection) =>
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTarget(connection));

    [Theory]
    [InlineData("root")]
    [InlineData("student_account")]
    public void LocalRootAndOtherAccountsUseTheSameDevelopmentAndProtectedTargetGuards(string username)
    {
        IConfiguration For(string database, string host = "localhost") => Config(database,
            "ConnectionStrings:DefaultConnection", $"Server={host};Database={database};User ID={username};Password=synthetic-only;");
        Assert.True(FreshDevelopmentAccountsInitializer.ValidateStartup(For("sporthub_dotnet"), new Env("Development"), []));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.ValidateStartup(For("sporthub_dotnet"), new Env("Production"), []));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.ValidateStartup(For("sporthub_dotnet", "remote.invalid"), new Env("Development"), []));
        foreach (var database in new[] { "sporthub", "sporthub_manual_test", "sporthub_rs_e2e", "sporthub_rs_e2e_phase143b" })
            Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.ValidateStartup(For(database), new Env("Development"), []));
    }

    [Theory]
    [InlineData("DemoAccounts:SharedPassword", "")]
    [InlineData("DemoAccounts:SharedPassword", "short")]
    [InlineData("DemoAccounts:Enabled", "true")]
    [InlineData("DemoSeed2026:Enabled", "true")]
    [InlineData("DemoSeed2026:AutoSeedOnStartup", "true")]
    [InlineData("RankSeasons:LifecycleScheduler:Enabled", "true")]
    [InlineData("RankSeasons:Finalization:Mode", "ControlledManualSandbox")]
    public void IncompleteOrConflictingConfigurationRefused(string key, string value) =>
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.ValidateStartup(Config(key:key, value:value), new Env("Development"), []));

    [Fact]
    public void LegacyCommandAndJournalAuthorityAreNotAdopted()
    {
        foreach (var flag in new[] { DevelopmentDemoAccountsCommand.Flag, DevelopmentDemo2026Command.Flag })
            Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.ValidateStartup(Config(), new Env("Development"), [flag]));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.ValidateStartup(
            Config("sporthub_development", "DemoAccounts:JournalDirectory", "synthetic-existing-authority"), new Env("Development"), []));
    }

    private static string[] Tables()
    {
        // Model metadata only, no configuration files, EnsureCreated, or database opening.
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=synthetic_metadata;User ID=unused;Pooling=false").Options);
        return FreshDevelopmentAccountsInitializer.ExpectedTables(db);
    }

    [Fact]
    public void FreshnessRequiresEveryBusinessTableIncludingSupplementalTablesToBeEmpty()
    {
        var tables = Tables(); Assert.Equal(58, tables.Length);
        Assert.DoesNotContain(tables, string.IsNullOrWhiteSpace);
        var counts = tables.Except(["Roles", "Permissions", "RolePermissions", "__EFMigrationsHistory"], StringComparer.OrdinalIgnoreCase)
            .ToDictionary(t => t, _ => 0L, StringComparer.OrdinalIgnoreCase);
        FreshDevelopmentAccountsInitializer.RequireFresh(tables, counts);
        foreach (var table in counts.Keys.ToArray())
        {
            counts[table] = 1;
            Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireFresh(tables, counts));
            counts[table] = 0;
        }
        counts.Remove("Users");
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireFresh(tables, counts));
    }

    [Fact]
    public void OwnerContractTablesExactlyMatchTheActualMigrationAndMustAllBePresent()
    {
        var created = new SportHub.API.Migrations.AddOwnerContracts().UpOperations
            .OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>()
            .SelectMany(o => System.Text.RegularExpressions.Regex.Matches(o.Sql, @"(?i)\bCREATE\s+TABLE\s+([A-Za-z0-9_]+)")
                .Cast<System.Text.RegularExpressions.Match>().Select(m => m.Groups[1].Value))
            .Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "owner_platform_contracts", "owner_staff_contracts", "platform_invoices",
            "platform_payments", "platform_plans", "staff_payroll_periods", "staff_salary_payments" }, created);
        var tables = Tables();
        foreach (var table in created)
        {
            Assert.Single(tables, name => string.Equals(name, table, StringComparison.Ordinal));
            var actual = tables.Where(name => name != table).Select(name => (name, "BASE TABLE", "InnoDB"));
            Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireSchema(tables, actual));
        }
        FreshDevelopmentAccountsInitializer.RequireSchema(tables, tables.Select(name => (name, "BASE TABLE", "InnoDB")));
    }

    [Theory]
    [InlineData("platform_plans")][InlineData("owner_platform_contracts")][InlineData("platform_invoices")]
    [InlineData("platform_payments")][InlineData("owner_staff_contracts")][InlineData("staff_payroll_periods")]
    [InlineData("staff_salary_payments")]
    public void OwnerContractTablesDoNotBypassEngineOrTableTypeGuards(string table)
    {
        var tables = Tables();
        foreach (var invalid in new[] { (Kind: "VIEW", Engine: ""), (Kind: "BASE TABLE", Engine: "MyISAM") })
            Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireSchema(tables,
                tables.Select(name => name == table ? (name, invalid.Kind, invalid.Engine) : (name, "BASE TABLE", "InnoDB"))));
    }

    [Fact]
    public void UnknownMissingViewsAndNonTransactionalTablesFailClosed()
    {
        var tables = Tables();
        var actual = tables.Select(t => (t, "BASE TABLE", "InnoDB")).ToArray();
        FreshDevelopmentAccountsInitializer.RequireSchema(tables, actual);
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireSchema(tables, actual.Skip(1)));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireSchema(tables, actual.Append(("unknown", "BASE TABLE", "InnoDB"))));
        actual[0] = (actual[0].t, "VIEW", "");
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireSchema(tables, actual));
        actual[0] = (actual[0].t, "BASE TABLE", "MyISAM");
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireSchema(tables, actual));
    }

    [Fact]
    public void OnlyExactCompletedMigrationInventoryIsAccepted()
    {
        FreshDevelopmentAccountsInitializer.RequireMigrations(["a", "b"], ["b", "a"]);
        foreach (var applied in new[] { Array.Empty<string>(), new[] { "a" }, new[] { "a", "b", "foreign" } })
            Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireMigrations(["a", "b"], applied));
    }

    [Fact]
    public void TriggerCountAloneDoesNotProveFullVisibility()
    {
        const string grant = "GRANT SELECT, INSERT, UPDATE, TRIGGER ON `student_demo_2026`.* TO `synthetic`@`localhost`";
        FreshDevelopmentAccountsInitializer.RequireTriggerVisibility("student_demo_2026", "NONE", [grant]);
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTriggerVisibility("student_demo_2026", "NONE", []));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTriggerVisibility("student_demo_2026", "NONE", [grant.Replace("`student_demo_2026`.*", "`other_database`.*")]));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTriggerVisibility("student_demo_2026", "NONE", [grant.Replace("`student_demo_2026`", "`STUDENT_DEMO_2026`")]));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTriggerVisibility("student_demo_2026", "NONE", [grant.Replace(".*", ".`Users`")]));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTriggerVisibility("student_demo_2026", "`delegated_role`@`%`", [grant]));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTriggerVisibility("student_demo_2026", "NONE", [grant, "REVOKE TRIGGER ON `student_demo_2026`.* FROM `synthetic`@`localhost`"]));
    }

    [Theory]
    [InlineData("ALL PRIVILEGES")]
    [InlineData("SELECT, TRIGGER")]
    public void GlobalTriggerVisibilityIsProvenByGrantsNotRootIdentity(string privileges)
    {
        var grant = $"GRANT {privileges} ON *.* TO `root`@`localhost` WITH GRANT OPTION";
        FreshDevelopmentAccountsInitializer.RequireTriggerVisibility("sporthub_dotnet", "NONE", [grant]);
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTriggerVisibility("sporthub_dotnet", "NONE",
            ["GRANT SELECT ON *.* TO `root`@`localhost`"]));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTriggerVisibility("sporthub_dotnet", "NONE",
            [grant, "REVOKE TRIGGER ON `sporthub_dotnet`.* FROM `root`@`localhost`"]));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTriggerVisibility("sporthub_dotnet", "`unresolved_role`@`%`", [grant]));
    }

    private static FreshAccountsJournal Complete() => new()
    {
        Database = "student_demo_2026", Port = 3306, Principal = "demo_account@localhost", ServerUuid = "synthetic-server", State = "COMPLETE",
        Accounts = DevelopmentSeeder.AllAccounts.Select((a, i) => new DemoAccountIdentity(a.Username, i + 1, true, i + 101, i + 201, 1)).ToList()
    };

    [Fact]
    public void CompleteVerificationIsExactIdReadOnlyAndAllowsLaterAdditionalUsers()
    {
        var journal = Complete();
        var saved = journal.Accounts.Select(a => (a.Id, a.Username)).Append((999, "later-user")).ToArray();
        var before = JsonSerializer.Serialize(journal);
        FreshDevelopmentAccountsInitializer.VerifyCompleted(journal, journal.Database, journal.Port, journal.Principal, journal.ServerUuid, saved);
        Assert.Equal(before, JsonSerializer.Serialize(journal));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.VerifyCompleted(journal, journal.Database, journal.Port, journal.Principal, journal.ServerUuid, saved.Skip(1)));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.VerifyCompleted(journal, journal.Database, journal.Port, journal.Principal, "different-server", saved));
    }

    [Theory]
    [InlineData("IN_PROGRESS")]
    [InlineData("UNKNOWN_REQUIRES_OWNER_RECONCILIATION")]
    [InlineData("FAILED")]
    public void NonCompleteJournalNeverAuthorizesRetry(string state)
    {
        var journal = Complete(); journal.State = state;
        Assert.Throws<InvalidOperationException>(() => journal.ValidateComplete(journal.Database, journal.Port));
    }

    [Fact]
    public void WrongTargetLegacyFormatAndIncompleteIdRegistryAreRejected()
    {
        foreach (var tamper in new Action<FreshAccountsJournal>[]
        {
            j => j.Format = DemoAccountsJournal.Version,
            j => j.Database = "different_database",
            j => j.Port = 3307,
            j => j.Principal = "",
            j => j.FailedAt = "COMMIT",
            j => j.Accounts.RemoveAt(0),
            j => j.Accounts[0] = j.Accounts[1],
            j => j.Accounts[0] = j.Accounts[0] with { Created = false }
        })
        {
            var journal = Complete(); tamper(journal);
            Assert.Throws<InvalidOperationException>(() => journal.ValidateComplete("student_demo_2026", 3306));
        }
    }

    [Fact]
    public void PendingJournalAndConcurrentAuthorityAreNeverBypassed()
    {
        var directory = Path.Combine(Path.GetTempPath(), "sporthub-synthetic-journal-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "registry.json");
        try
        {
            using (var authority = DemoSeedJournal.Acquire(directory))
                Assert.Throws<IOException>(() => DemoSeedJournal.Acquire(directory));
            var journal = Complete(); journal.FilePath = file; journal.Save();
            Assert.NotNull(FreshAccountsJournal.Load(file, journal.Database, journal.Port));
            File.WriteAllText(file + ".pending", "synthetic-incomplete");
            Assert.Throws<InvalidOperationException>(() => FreshAccountsJournal.Load(file, journal.Database, journal.Port));
            Assert.Throws<IOException>(() => journal.Save());
            Assert.Equal("synthetic-incomplete", File.ReadAllText(file + ".pending"));
        }
        finally
        {
            foreach (var name in new[] { "authority.lock", "registry.json", "registry.json.pending" }) File.Delete(Path.Combine(directory, name));
            Directory.Delete(directory);
        }
    }

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Synthetic";
        public string ContentRootPath { get; set; } = "unused";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
