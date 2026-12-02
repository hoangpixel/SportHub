using System.Text.Json;
using System.Reflection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using SportHub.API.Entities;
using SportHub.API.Enums;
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

    // Exercise the same creation core as startup, using EF InMemory only. Native MySQL
    // transaction/locking and process-crash recovery remain runtime acceptance concerns.
    private static Task CreateSportsAndRanks(AppDbContext db, FreshAccountsJournal journal, CancellationToken token = default) =>
        (Task)typeof(FreshDevelopmentAccountsInitializer).GetMethod("InitializeSportsAndRanksAsync", BindingFlags.NonPublic | BindingFlags.Static)!
            .Invoke(null, [db, journal, token])!;

    private static async Task<(AppDbContext Db, FreshAccountsJournal Journal)> FreshPopulation()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var roles = new[] { "USER", "ADMIN", "OWNER", "STAFF" }.Select(name => new Role { Name = name }).ToArray();
        db.Roles.AddRange(roles);
        await db.SaveChangesAsync();
        var users = DevelopmentSeeder.BuildMissingDemoAccounts([], roles.ToDictionary(r => r.Name, r => r.Id),
            _ => Password, new PasswordHasher<User>(), DateTime.UtcNow);
        db.Users.AddRange(users);
        await db.SaveChangesAsync();
        var journal = Complete(); journal.State = "IN_PROGRESS"; journal.InventoryVersion = 1;
        journal.Accounts = users.Select(u => new DemoAccountIdentity(u.Username, u.Id, true,
            u.Profile!.Id, u.UserRoles.Single().Id, u.UserRoles.Single().RoleId)).ToList();
        return (db, journal);
    }

    [Fact]
    public async Task FreshBootstrapUsesOfficialSportDefaultsAndSharedRanksForExactPopulation()
    {
        var (db, journal) = await FreshPopulation(); await using var owned = db;
        await CreateSportsAndRanks(db, journal);
        Assert.Equal(23, await db.Users.CountAsync());
        Assert.Equal(23, await db.UserProfiles.CountAsync());
        Assert.Equal(23, await db.UserRoles.CountAsync());
        var sports = await db.Sports.OrderBy(s => s.Id).ToArrayAsync();
        Assert.Equal(new[] { "Football", "Basketball", "Volleyball", "Badminton", "Tennis", "Pickleball" }, sports.Select(s => s.Name));
        Assert.All(sports, s => { Assert.Equal("ACTIVE", s.Status); Assert.Equal(60, s.DefaultMatchDurationMinutes); });
        var ranks = await db.UserSportRanks.ToArrayAsync();
        Assert.Equal(126, ranks.Length);
        Assert.Equal(126, ranks.Select(r => (r.UserId, r.SportId)).Distinct().Count());
        Assert.All(ranks, r => {
            Assert.Equal(0, r.RatingPoints); Assert.Equal(RankTier.IRON, r.RankTier);
            Assert.Equal((0, 0, 0, 0), (r.RankedMatches, r.Wins, r.Losses, r.Draws));
        });
        var users = await db.Users.Include(u => u.UserRoles).ThenInclude(r => r.Role).ToArrayAsync();
        foreach (var user in users)
        {
            var role = user.UserRoles.Single().Role.Name;
            Assert.Equal(role is "USER" or "OWNER" ? 6 : 0, ranks.Count(r => r.UserId == user.Id));
            Assert.Equal(PasswordVerificationResult.Success, new PasswordHasher<User>().VerifyHashedPassword(user, user.PasswordHash!, Password));
        }
        Assert.Empty(await db.RankSeasons.ToArrayAsync()); Assert.Empty(await db.UserSeasonEnrollments.ToArrayAsync());
        Assert.Empty(await db.Teams.ToArrayAsync());
        journal.State = "COMPLETE"; journal.ValidateComplete(journal.Database, journal.Port);
    }

    [Fact]
    public async Task CompleteSportRankVerificationIsReadOnlyAndNeverResetsGameplayOrJournal()
    {
        var (db, journal) = await FreshPopulation(); await using var owned = db;
        await CreateSportsAndRanks(db, journal); journal.State = "COMPLETE";
        var rank = await db.UserSportRanks.FirstAsync();
        rank.RatingPoints = -17; rank.RankTier = RankTier.IRON; rank.RankedMatches = 1; rank.Losses = 1;
        rank.UpdatedAt = DateTime.UtcNow.AddMinutes(1); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var beforeRanks = JsonSerializer.Serialize(await db.UserSportRanks.AsNoTracking().OrderBy(r => r.Id).ToArrayAsync());
        var beforeJournal = JsonSerializer.Serialize(journal);
        for (var restart = 0; restart < 2; restart++)
        {
            var users = await db.Users.AsNoTracking().Select(u => new { u.Id, u.Username }).ToArrayAsync();
            FreshDevelopmentAccountsInitializer.VerifyCompleted(journal, journal.Database, journal.Port,
                journal.Principal, journal.ServerUuid, users.Select(u => (u.Id, u.Username)));
            var sports = await db.Sports.AsNoTracking().Select(s => new DemoSportIdentity(s.Id, s.Name)).ToArrayAsync();
            var ranks = await db.UserSportRanks.AsNoTracking().Select(r => new DemoRankIdentity(r.Id, r.UserId, r.SportId)).ToArrayAsync();
            FreshDevelopmentAccountsInitializer.VerifyCompletedInventory(journal, sports, ranks);
        }
        Assert.False(db.ChangeTracker.HasChanges());
        Assert.Equal(beforeJournal, JsonSerializer.Serialize(journal));
        Assert.Equal(beforeRanks, JsonSerializer.Serialize(await db.UserSportRanks.AsNoTracking().OrderBy(r => r.Id).ToArrayAsync()));
        Assert.Equal(6, await db.Sports.CountAsync()); Assert.Equal(126, await db.UserSportRanks.CountAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateSportsAndRanks(db, journal));
    }

    [Fact]
    public async Task ExtendedJournalRejectsMissingDuplicateOrReassignedSportsAndRanks()
    {
        var (db, journal) = await FreshPopulation(); await using var owned = db;
        await CreateSportsAndRanks(db, journal); journal.State = "COMPLETE";
        foreach (var tamper in new Action<FreshAccountsJournal>[] {
            j => j.InventoryVersion = 0, j => j.InventoryVersion = 99,
            j => j.Sports.RemoveAt(0), j => j.Sports[0] = j.Sports[1],
            j => j.Sports[0] = j.Sports[0] with { Name = "Unreviewed sport" },
            j => j.Ranks.RemoveAt(0), j => j.Ranks[0] = j.Ranks[1],
            j => j.Ranks[0] = j.Ranks[0] with { Id = 0 },
            j => j.Ranks[0] = j.Ranks[0] with { SportId = 9999 },
            j => j.Ranks[0] = j.Ranks[0] with { UserId = j.Accounts.Single(a => a.Username == "admin01").Id }
        }) {
            var copy = JsonSerializer.Deserialize<FreshAccountsJournal>(JsonSerializer.Serialize(journal))!;
            tamper(copy); Assert.Throws<InvalidOperationException>(() => copy.ValidateComplete(copy.Database, copy.Port));
        }
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.VerifyCompletedInventory(journal, journal.Sports.Skip(1), journal.Ranks));
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.VerifyCompletedInventory(journal, journal.Sports, journal.Ranks.Skip(1)));
        var changed = journal.Ranks.Select((r, i) => i == 0 ? r with { UserId = 9999 } : r);
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.VerifyCompletedInventory(journal, journal.Sports, changed));
        var legacy = Complete(); var before = JsonSerializer.Serialize(legacy);
        FreshDevelopmentAccountsInitializer.VerifyCompletedInventory(legacy, [], []);
        Assert.Equal(before, JsonSerializer.Serialize(legacy));
    }

    [Fact]
    public async Task ExtendedInventoryRoundTripsExactIdsAndUnknownJournalCannotAuthorizeReplay()
    {
        var (db, journal) = await FreshPopulation(); await using var owned = db;
        await CreateSportsAndRanks(db, journal);
        var directory = Path.Combine(Path.GetTempPath(), "sporthub-synthetic-inventory-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory); journal.FilePath = Path.Combine(directory, "registry.json");
        try
        {
            journal.Save(); // Durable intent with exact IDs still does not authorize a restart.
            Assert.Throws<InvalidOperationException>(() => FreshAccountsJournal.Load(journal.FilePath, journal.Database, journal.Port));
            journal.State = "UNKNOWN_REQUIRES_OWNER_RECONCILIATION"; journal.FailedAt = "COMMIT"; journal.Save();
            Assert.Throws<InvalidOperationException>(() => FreshAccountsJournal.Load(journal.FilePath, journal.Database, journal.Port));
            // Separate simulated successful outcome, never automatic recovery of UNKNOWN.
            journal.FilePath = Path.Combine(directory, "successful-registry.json");
            journal.State = "COMPLETE"; journal.FailedAt = null; journal.Save();
            var loaded = FreshAccountsJournal.Load(journal.FilePath, journal.Database, journal.Port)!;
            Assert.Equal(journal.Accounts, loaded.Accounts);
            Assert.Equal(journal.Sports, loaded.Sports); Assert.Equal(journal.Ranks, loaded.Ranks);
            FreshDevelopmentAccountsInitializer.VerifyCompletedInventory(loaded, journal.Sports, journal.Ranks);
        }
        finally
        {
            File.Delete(Path.Combine(directory, "registry.json"));
            File.Delete(Path.Combine(directory, "successful-registry.json"));
            Directory.Delete(directory);
        }
    }

    [Theory]
    [InlineData("SPORTS")][InlineData("usersportranks")][InlineData("Users")]
    public void TriggerGuardCoversEveryNewWriteTableWithoutRelaxingInventory(string table)
    {
        var safe = Enumerable.Repeat("matches", 23).ToArray();
        FreshDevelopmentAccountsInitializer.RequireTriggers(safe);
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTriggers(safe.Skip(1)));
        safe[0] = table;
        Assert.Throws<InvalidOperationException>(() => FreshDevelopmentAccountsInitializer.RequireTriggers(safe));
    }

    [Theory]
    [InlineData("sport")][InlineData("season")][InlineData("cancel")]
    public async Task CreationRefusesUnexpectedStateOrCancellationWithoutCreatingRanks(string reason)
    {
        var (db, journal) = await FreshPopulation(); await using var owned = db;
        if (reason == "sport") db.Sports.Add(new Sport { Name = "Existing" });
        if (reason == "season") db.RankSeasons.Add(new RankSeason(999, 1, "Existing", DateTime.UtcNow, DateTime.UtcNow.AddDays(1), DateTime.UtcNow));
        await db.SaveChangesAsync();
        var token = reason == "cancel" ? new CancellationToken(true) : default;
        await Assert.ThrowsAnyAsync<Exception>(() => CreateSportsAndRanks(db, journal, token));
        Assert.Empty(await db.UserSportRanks.ToArrayAsync()); Assert.Empty(journal.Ranks); Assert.Empty(journal.Sports);
        Assert.Equal("IN_PROGRESS", journal.State); // Never a false COMPLETE after a failed creation.
    }

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "Synthetic";
        public string ContentRootPath { get; set; } = "unused";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
