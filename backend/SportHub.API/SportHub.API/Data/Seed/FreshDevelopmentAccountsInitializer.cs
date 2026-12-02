using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;
using SportHub.API.Entities;
using SportHub.API.DTOs.Sport;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using SportHub.API.Services;

namespace SportHub.API.Data.Seed;

// Separate admission/journal from both legacy commands. Fresh Development demo inventory only; no migrations.
public static class FreshDevelopmentAccountsInitializer
{
    public const string OptIn = "DemoAccounts:AutoSeedOnFreshDatabase";
    private static readonly string[] CatalogTables = ["Roles", "Permissions", "RolePermissions", "__EFMigrationsHistory"];
    private static readonly string[] SupplementalTables = ["tournaments", "tournament_rounds", "tournament_teams",
        "tournament_team_members", "matches", "match_participants", "tournament_roster_nominations", "vouchers", "bookings", "booking_details", "booking_match_occupancy",
        // AddOwnerContracts owns these raw-SQL tables; they are absent from the EF entity model.
        "platform_plans", "owner_platform_contracts", "platform_invoices", "platform_payments",
        "owner_staff_contracts", "staff_payroll_periods", "staff_salary_payments"];
    private static readonly string[] WriteTables = ["Users", "UserProfiles", "UserRoles", "Roles", "Permissions", "RolePermissions", "Sports", "UserSportRanks"];
    public static IReadOnlyList<string> DefaultSports { get; } = Array.AsReadOnly(new[]
        { "Football", "Basketball", "Volleyball", "Badminton", "Tennis", "Pickleball" });

    public static void RequireTriggers(IEnumerable<string> triggerTables)
    {
        var tables = triggerTables.ToArray();
        if (tables.Any(table => WriteTables.Contains(table, StringComparer.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Unreviewed triggers on bootstrap write tables.");
        if (tables.Length != 23)
            throw new InvalidOperationException("Trigger metadata visibility/inventory not proven; DBA review required.");
    }

    // Caller owns freshness admission, durable intent and the single bootstrap transaction.
    internal static async Task InitializeSportsAndRanksAsync(AppDbContext db, FreshAccountsJournal journal, CancellationToken token)
    {
        if (journal.State != "IN_PROGRESS" || journal.InventoryVersion != 1 || journal.Accounts.Count != 23
            || journal.Sports.Count != 0 || journal.Ranks.Count != 0
            || (db.Database.IsRelational() && db.Database.CurrentTransaction is null)
            || await db.Sports.AnyAsync(token) || await db.UserSportRanks.AnyAsync(token)
            || await db.RankSeasons.AnyAsync(token) || await db.UserSeasonEnrollments.AnyAsync(token))
            throw new InvalidOperationException("Fresh demo sport/rank inventory requires an empty, season-free target and its bootstrap transaction.");

        await RankInitializationService.AcquireEligibilityBarrierAsync(db, token);
        // Batch ranks once below through the existing service, rather than implicitly once per Sport.
        var sports = new SportService(new SportRepository(db, initializeRanks: false));
        foreach (var name in DefaultSports)
        {
            token.ThrowIfCancellationRequested();
            var sport = await sports.CreateAsync(new CreateSportRequest { Name = name });
            journal.Sports.Add(new(sport.Id, sport.Name));
        }
        var userIds = journal.Accounts.Select(a => a.Id).ToArray();
        var sportIds = journal.Sports.Select(s => s.Id).ToArray();
        var result = await new RankInitializationService(db, TimeProvider.System).InitializeLockedAsync(userIds, sportIds, token);
        var ranks = await db.UserSportRanks.AsNoTracking().ToListAsync(token);
        if (result.Created != 126 || result.AlreadyPresent != 0 || result.DeferredSportIds.Length != 0
            || ranks.Count != 126 || ranks.Any(r => r.RatingPoints != 0 || r.RankTier != RankTier.IRON
                || r.RankedMatches != 0 || r.Wins != 0 || r.Losses != 0 || r.Draws != 0)
            || await db.UserSeasonEnrollments.AnyAsync(token))
            throw new InvalidOperationException("Incomplete fresh demo sport/rank population.");
        journal.Ranks.AddRange(ranks.Select(r => new DemoRankIdentity(r.Id, r.UserId, r.SportId)));
        journal.ValidateInventory();
    }

    public static void VerifyCompletedInventory(FreshAccountsJournal prior,
        IEnumerable<DemoSportIdentity> sports, IEnumerable<DemoRankIdentity> ranks)
    {
        prior.ValidateInventory();
        if (prior.InventoryVersion == 0) return; // Historical accounts-only COMPLETE is never upgraded or reseeded.
        var savedSports = sports.ToHashSet();
        var savedRanks = ranks.ToHashSet();
        if (prior.Sports.Any(s => !savedSports.Contains(s)) || prior.Ranks.Any(r => !savedRanks.Contains(r)))
            throw new InvalidOperationException("Completed sport/rank identity drift; do not recreate or repair.");
        // Ratings/counters may evolve through gameplay. They must never be reset on restart.
    }

    public sealed record Target(string Database, uint Port, string Username,
        [property: System.Text.Json.Serialization.JsonIgnore] string Connection)
    {
        // Never include Connection in diagnostics, serialized journals, or ToString().
        public override string ToString() => "Approved local Development bootstrap target";
        public string JournalKey => Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes($"loopback:{Port}/{Database.ToLowerInvariant()}")));
    }

    public static bool ValidateStartup(IConfiguration config, IHostEnvironment environment, string[] args)
    {
        if (!Flag(config, OptIn)) return false;
        if (!environment.IsDevelopment() || args.Contains(DevelopmentDemoAccountsCommand.Flag)
            || args.Contains(DevelopmentDemo2026Command.Flag)
            || Flag(config, "DemoAccounts:Enabled") || Flag(config, "DemoSeed2026:Enabled")
            || Flag(config, "DemoSeed2026:AutoSeedOnStartup")
            || (config["RankSeasons:Finalization:Mode"] ?? "Disabled") != "Disabled"
            || Flag(config, "RankSeasons:LifecycleScheduler:Enabled"))
            throw new InvalidOperationException("Fresh demo auto-bootstrap requires Development, no other seed workflow, and Disabled season automation.");
        var password = config["DemoAccounts:SharedPassword"];
        if (string.IsNullOrWhiteSpace(password) || password.Length is < 8 or > 256)
            throw new InvalidOperationException("Configure a Development demo password of 8..256 characters; no default exists.");
        var target = RequireTarget(config.GetConnectionString("DefaultConnection"));
        if (target.Database.Equals(DevelopmentDemoAccountsCommand.Database, StringComparison.OrdinalIgnoreCase)
            && (!string.IsNullOrWhiteSpace(config["DemoAccounts:JournalDirectory"])
                || !string.IsNullOrWhiteSpace(config["DemoSeed2026:JournalDirectory"])))
            throw new InvalidOperationException("Legacy journal authority for this database requires owner review; do not adopt or bypass it.");
        return true;
    }

    private static bool Flag(IConfiguration config, string key)
    {
        try { return config.GetValue<bool>(key); }
        catch { throw new InvalidOperationException("Invalid auto-bootstrap boolean configuration."); }
    }

    public static Target RequireTarget(string? connection)
    {
        MySqlConnectionStringBuilder value;
        try { value = new MySqlConnectionStringBuilder(connection ?? ""); }
        catch { throw new InvalidOperationException("Invalid local Development database configuration."); }
        var database = value.Database;
        var blocked = new[] { "sporthub", "sporthub_manual_test", "sporthub_rs_e2e", "sporthub_rs_e2e_phase143b",
            "mysql", "sys", "information_schema", "performance_schema" };
        if (!Regex.IsMatch(database, "^[A-Za-z0-9_]{1,64}$", RegexOptions.CultureInvariant)
            || blocked.Contains(database, StringComparer.OrdinalIgnoreCase)
            || Regex.IsMatch(database, "prod|production|acceptance|nghiem_?thu|e2e|manual_test|staging|uat|(^|_)live($|_)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            || !new[] { "localhost", "127.0.0.1", "::1" }.Contains(value.Server, StringComparer.OrdinalIgnoreCase)
            || value.ConnectionProtocol != MySqlConnectionProtocol.Tcp || value.AllowLoadLocalInfile
            || value.Port is < 1 or > 65535
            || string.IsNullOrWhiteSpace(value.UserID) || string.IsNullOrWhiteSpace(value.Password)
            || new[] { "mysql.sys", "mysql.session", "mysql.infoschema" }.Contains(value.UserID, StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Auto-bootstrap requires a new local Development database; protected/production targets and system accounts are refused.");
        value.Pooling = false; // Dedicated connection: named locks cannot leak into a runtime pool.
        return new Target(database, value.Port, value.UserID, value.ConnectionString);
    }

    public static string[] ExpectedTables(AppDbContext db) => db.Model.GetEntityTypes().Select(e => e.GetTableName()).OfType<string>()
        .Concat(SupplementalTables).Append("__EFMigrationsHistory").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    public static void RequireSchema(IEnumerable<string> expected, IEnumerable<(string Name, string Kind, string Engine)> actual)
    {
        var rows = actual.ToArray();
        var names = expected.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (rows.Length != names.Count || rows.Select(r => r.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Length
            || rows.Any(r => !names.Contains(r.Name) || r.Kind != "BASE TABLE" || !r.Engine.Equals("InnoDB", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Unknown, missing, or unsupported schema; finish reviewed migrations before bootstrap.");
    }

    public static void RequireFresh(IEnumerable<string> expected, IReadOnlyDictionary<string, long> businessCounts)
    {
        var business = expected.Except(CatalogTables, StringComparer.OrdinalIgnoreCase).ToArray();
        if (businessCounts.Count != business.Length || business.Any(t => !businessCounts.TryGetValue(t, out var count) || count != 0))
            throw new InvalidOperationException("Database is not provably fresh; no existing business data may be adopted, repaired or deleted.");
    }

    public static void RequireMigrations(IEnumerable<string> compiled, IEnumerable<string> applied)
    {
        var expected = compiled.Order(StringComparer.Ordinal).ToArray();
        if (expected.Length == 0 || !expected.SequenceEqual(applied.Order(StringComparer.Ordinal)))
            throw new InvalidOperationException("Exact applied migration chain required; auto-bootstrap never runs migrations.");
    }

    public static void RequireTriggerVisibility(string database, string currentRoles, IEnumerable<string> grants)
    {
        var rows = grants.ToArray();
        // Metadata can hide triggers without TRIGGER privilege. Accept an explicit
        // whole-target or global grant (including local root); never infer visibility
        // from the username or through unresolved roles/partial revokes.
        if (!currentRoles.Equals("NONE", StringComparison.OrdinalIgnoreCase)
            || rows.Any(r => r.StartsWith("REVOKE ", StringComparison.OrdinalIgnoreCase))
            || !rows.Any(r =>
            {
                var scope = "(?:`?" + Regex.Escape(database) + "`?\\.\\*|\\*\\.\\*)";
                var match = Regex.Match(r, "^(?i:GRANT) (.+) (?i:ON) " + scope + " (?i:TO) ", RegexOptions.CultureInvariant);
                return match.Success && match.Groups[1].Value.Split(',').Select(p => p.Trim())
                    .Any(p => p.Equals("TRIGGER", StringComparison.OrdinalIgnoreCase) || p.Equals("ALL PRIVILEGES", StringComparison.OrdinalIgnoreCase));
            }))
            throw new InvalidOperationException("Full trigger visibility requires a direct whole-target or global TRIGGER grant without unresolved role/revoke semantics; DBA review required.");
    }

    public static void VerifyCompleted(FreshAccountsJournal prior, string database, uint port, string principal, string serverUuid,
        IEnumerable<(int Id, string Username)> saved)
    {
        prior.ValidateComplete(database, port);
        if (prior.Principal != principal || prior.ServerUuid != serverUuid)
            throw new InvalidOperationException("Journal target identity drift; owner reconciliation required.");
        var users = saved.ToArray();
        if (prior.Accounts.Any(a => !users.Any(u => u.Id == a.Id && string.Equals(u.Username, a.Username, StringComparison.OrdinalIgnoreCase))))
            throw new InvalidOperationException("Completed account identity drift; do not recreate or repair.");
    }

    public static async Task InitializeAsync(IConfiguration config, IHostEnvironment environment, CancellationToken token = default)
    {
        FreshAccountsJournal? journal = null;
        var stage = "VALIDATE_CONFIGURATION";
        try
        {
            if (!ValidateStartup(config, environment, [])) return;
            var target = RequireTarget(config.GetConnectionString("DefaultConnection"));
            stage = "JOURNAL_AUTHORITY";
            var directory = Path.Combine(environment.ContentRootPath, ".local-database", "fresh-demo-accounts", target.JournalKey);
            // New, deterministic per-endpoint directory. Existing/pending journals are never replaced to retry.
            var journalRoot = Path.Combine(environment.ContentRootPath, ".local-database");
            foreach (var folder in new[] { journalRoot, Path.Combine(journalRoot, "fresh-demo-accounts"), directory })
            {
                if (Directory.Exists(folder) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Journal authority must be a durable local directory, not a link.");
                Directory.CreateDirectory(folder);
            }
            foreach (var file in new[] { "authority.lock", "registry.json", "registry.json.pending" })
            {
                var candidate = Path.Combine(directory, file);
                if (File.Exists(candidate) && (File.GetAttributes(candidate) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidOperationException("Linked journal authority refused.");
            }
            using var authority = DemoSeedJournal.Acquire(directory);
            var path = Path.Combine(directory, "registry.json");
            var prior = FreshAccountsJournal.Load(path, target.Database, target.Port);
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(target.Connection).Options);
            stage = "OPEN_CONNECTION";
            await db.Database.OpenConnectionAsync(token);
            DbCommand Command(string sql)
            {
                var command = db.Database.GetDbConnection().CreateCommand();
                command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
                command.CommandText = sql;
                return command;
            }
            string database, principal, serverUuid, currentRoles;
            stage = "VERIFY_TARGET_IDENTITY";
            await using (var identity = Command("SELECT DATABASE(),CURRENT_USER(),@@port,@@server_uuid,CURRENT_ROLE()"))
            {
                await using var reader = await identity.ExecuteReaderAsync(token);
                if (!await reader.ReadAsync(token)) throw new InvalidOperationException("Missing target identity.");
                database = reader.GetString(0); principal = reader.GetString(1); serverUuid = reader.GetString(3); currentRoles = reader.GetString(4);
                if (!database.Equals(target.Database, StringComparison.Ordinal) || Convert.ToUInt32(reader.GetValue(2)) != target.Port
                    || principal.Split('@')[0] != target.Username || string.IsNullOrWhiteSpace(serverUuid))
                    throw new InvalidOperationException("Actual database/server/principal differs from configured Development target.");
            }
            // Same server-wide named lock as the existing commands, held on this non-pooled connection.
            stage = "ACQUIRE_DATABASE_LOCK";
            await using (var gate = Command("SELECT GET_LOCK('sporthub_manual_demo_2026',0)"))
                if (Convert.ToInt32(await gate.ExecuteScalarAsync(token)) != 1)
                    throw new InvalidOperationException("Another demo bootstrap owns the server lock.");
            stage = "VERIFY_MIGRATIONS";
            RequireMigrations(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync(token));
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, token);
            if (prior is not null)
            {
                stage = "VERIFY_COMPLETE_JOURNAL";
                var ids = prior.Accounts.Select(a => a.Id).ToArray();
                var saved = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).Select(u => new { u.Id, u.Username }).ToListAsync(token);
                VerifyCompleted(prior, database, target.Port, principal, serverUuid, saved.Select(u => (u.Id, u.Username)));
                if (prior.InventoryVersion == 1)
                {
                    var sportIds = prior.Sports.Select(s => s.Id).ToArray();
                    var rankIds = prior.Ranks.Select(r => r.Id).ToArray();
                    var savedSports = await db.Sports.AsNoTracking().Where(s => sportIds.Contains(s.Id))
                        .Select(s => new DemoSportIdentity(s.Id, s.Name)).ToListAsync(token);
                    var savedRanks = await db.UserSportRanks.AsNoTracking().Where(r => rankIds.Contains(r.Id))
                        .Select(r => new DemoRankIdentity(r.Id, r.UserId, r.SportId)).ToListAsync(token);
                    VerifyCompletedInventory(prior, savedSports, savedRanks);
                }
                // No builder, catalog repair, role/password/profile writes, or journal rewrite on COMPLETE.
                await tx.CommitAsync(token);
                return;
            }
            stage = "VERIFY_TRIGGER_VISIBILITY";
            var grants = new List<string>();
            await using (var grantQuery = Command("SHOW GRANTS FOR CURRENT_USER"))
            {
                await using var reader = await grantQuery.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token)) grants.Add(reader.GetString(0));
            }
            RequireTriggerVisibility(database, currentRoles, grants);
            stage = "VERIFY_SCHEMA";
            var expected = ExpectedTables(db);
            var tables = new List<(string Name, string Kind, string Engine)>();
            await using (var metadata = Command("SELECT TABLE_NAME,TABLE_TYPE,ENGINE FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()"))
            {
                await using var reader = await metadata.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token)) tables.Add((reader.GetString(0), reader.GetString(1), reader.IsDBNull(2) ? "" : reader.GetString(2)));
            }
            RequireSchema(expected, tables);
            // No triggers may introduce side effects on any table this initializer writes.
            // SHOW/metadata visibility is mandatory: missing TRIGGER privilege is fail-closed.
            await using (var triggers = Command("SELECT EVENT_OBJECT_TABLE FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE()"))
            {
                var triggerTables = new List<string>();
                await using var reader = await triggers.ExecuteReaderAsync(token);
                while (await reader.ReadAsync(token))
                    triggerTables.Add(reader.GetString(0));
                RequireTriggers(triggerTables);
            }
            stage = "VERIFY_EMPTY_BUSINESS_TABLES";
            var counts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var table in tables.Where(t => !CatalogTables.Contains(t.Name, StringComparer.OrdinalIgnoreCase)))
            {
                if (!Regex.IsMatch(table.Name, "^[A-Za-z0-9_]+$")) throw new InvalidOperationException("Unsupported table identity.");
                // SERIALIZABLE full-table reads retain range locks, including empty-table insert gaps.
                await using var count = Command($"SELECT COUNT(*) FROM `{table.Name}`");
                counts[table.Name] = Convert.ToInt64(await count.ExecuteScalarAsync(token));
            }
            RequireFresh(expected, counts);
            stage = "PERSIST_DURABLE_INTENT";
            journal = new FreshAccountsJournal { FilePath = path, Database = database, Port = target.Port,
                Principal = principal, ServerUuid = serverUuid, InventoryVersion = 1 };
            journal.Save(); // durable IN_PROGRESS before the first INSERT, including catalog writes
            stage = "SEED_CATALOG";
            var newRoles = await RoleSeeder.SeedAsync(db);
            await PermissionSeeder.SeedAsync(db, newRoles);
            var names = DefaultRolePermissions.Matrix.Keys.ToArray();
            var roles = await db.Roles.AsNoTracking().Where(r => names.Contains(r.Name)).ToDictionaryAsync(r => r.Name, r => r.Id, token);
            foreach (var role in roles.OrderBy(r => r.Value))
            {
                await using var roleLock = Command("SELECT Id FROM Roles WHERE Id=@id AND Name=@name FOR UPDATE");
                var id = roleLock.CreateParameter(); id.ParameterName = "@id"; id.Value = role.Value; roleLock.Parameters.Add(id);
                var name = roleLock.CreateParameter(); name.ParameterName = "@name"; name.Value = role.Key; roleLock.Parameters.Add(name);
                if (await roleLock.ExecuteScalarAsync(token) is null) throw new InvalidOperationException("Role identity changed.");
            }
            DevelopmentDemoAccountsCommand.RequireSafeDemoGrants(await db.RolePermissions.AsNoTracking()
                .Where(r => roles.Values.Contains(r.RoleId) && r.Role.Name != "ADMIN").Select(r => r.Permission.Name).ToListAsync(token));
            stage = "CREATE_ACCOUNTS";
            var created = DevelopmentSeeder.BuildMissingDemoAccounts([], roles, _ => config["DemoAccounts:SharedPassword"], new PasswordHasher<User>(), DateTime.UtcNow);
            if (created.Count != 23) throw new InvalidOperationException("Incomplete demo population.");
            db.Users.AddRange(created);
            await db.SaveChangesAsync(token);
            foreach (var user in created)
                journal.Accounts.Add(new(user.Username, user.Id, true, user.Profile!.Id, user.UserRoles.Single().Id, user.UserRoles.Single().RoleId));
            stage = "CREATE_SPORTS_AND_RANKS";
            await InitializeSportsAndRanksAsync(db, journal, token);
            stage = "PERSIST_EXACT_IDS";
            journal.Save(); // exact account/profile/link/Sport/Rank IDs durable before COMMIT
            stage = "COMMIT";
            await tx.CommitAsync(token);
            stage = "PERSIST_COMPLETE";
            journal.State = "COMPLETE";
            journal.ValidateComplete(database, target.Port);
            journal.Save();
        }
        catch
        {
            if (journal is not null)
            {
                journal.State = "UNKNOWN_REQUIRES_OWNER_RECONCILIATION";
                journal.FailedAt = stage;
                try { journal.Save(); } catch { /* Preserve prior registry/pending authority; never cleanup/retry. */ }
            }
            // Never expose provider exceptions or configuration values. Startup must stop even in Development.
            throw new InvalidOperationException($"Fresh demo bootstrap refused or outcome UNKNOWN at {stage}. No automatic retry/cleanup. Review local journal, target, schema and grants with owner/DBA.");
        }
    }
}

public sealed class FreshAccountsJournal
{
    public const string FormatId = "SPORTHUB_FRESH_DEMO_ACCOUNTS_V1";
    public string Format { get; set; } = FormatId;
    public string Database { get; set; } = "";
    public uint Port { get; set; }
    public string Principal { get; set; } = "";
    public string ServerUuid { get; set; } = "";
    public string State { get; set; } = "IN_PROGRESS";
    public string? FailedAt { get; set; }
    public List<DemoAccountIdentity> Accounts { get; set; } = [];
    // Missing on historical accounts-only journals. COMPLETE version 0 remains read-only.
    public int InventoryVersion { get; set; }
    public List<DemoSportIdentity> Sports { get; set; } = [];
    public List<DemoRankIdentity> Ranks { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public string FilePath { get; set; } = "";

    public void ValidateComplete(string database, uint port)
    {
        ValidateInventory();
        if (Format != FormatId || Database != database || Port != port || State != "COMPLETE"
            || FailedAt is not null
            || Port is < 1 or > 65535
            || string.IsNullOrWhiteSpace(Principal) || string.IsNullOrWhiteSpace(ServerUuid)
            || Accounts.Count != 23 || Accounts.Select(a => a.Id).Distinct().Count() != 23
            || Accounts.Select(a => a.ProfileId).Distinct().Count() != 23 || Accounts.Select(a => a.UserRoleId).Distinct().Count() != 23
            || !Accounts.Select(a => a.Username).Order().SequenceEqual(DevelopmentSeeder.AllAccounts.Select(a => a.Username).Order())
            || Accounts.Any(a => !a.Created || a.Id <= 0 || a.ProfileId is null or <= 0 || a.UserRoleId is null or <= 0 || a.RoleId is null or <= 0))
            throw new InvalidOperationException("Invalid/incomplete fresh-accounts journal; owner reconciliation required.");
    }

    public void ValidateInventory()
    {
        if (InventoryVersion == 0 && Sports.Count == 0 && Ranks.Count == 0) return;
        var eligibleIds = Accounts.Where(a => DevelopmentSeeder.AllAccounts
            .Any(def => def.Username == a.Username && def.Role is "USER" or "OWNER"))
            .Select(a => a.Id).ToHashSet();
        if (InventoryVersion != 1 || eligibleIds.Count != 21 || Sports.Count != 6
            || Sports.Any(s => s.Id <= 0) || Sports.Select(s => s.Id).Distinct().Count() != 6
            || !Sports.Select(s => s.Name).Order().SequenceEqual(FreshDevelopmentAccountsInitializer.DefaultSports.Order())
            || Ranks.Count != 126 || Ranks.Any(r => r.Id <= 0 || !eligibleIds.Contains(r.UserId)
                || !Sports.Any(s => s.Id == r.SportId))
            || Ranks.Select(r => r.Id).Distinct().Count() != 126
            || Ranks.Select(r => (r.UserId, r.SportId)).Distinct().Count() != 126)
            throw new InvalidOperationException("Invalid/incomplete fresh demo sport/rank journal; owner reconciliation required.");
    }

    public static FreshAccountsJournal? Load(string path, string database, uint port)
    {
        if (File.Exists(path + ".pending")) throw new InvalidOperationException("Pending journal; owner reconciliation required.");
        if (!File.Exists(path)) return null;
        var value = JsonSerializer.Deserialize<FreshAccountsJournal>(File.ReadAllText(path))
            ?? throw new InvalidOperationException("Invalid journal.");
        value.FilePath = path;
        value.ValidateComplete(database, port);
        return value;
    }

    public void Save()
    {
        var pending = FilePath + ".pending";
        using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            JsonSerializer.Serialize(file, this, new JsonSerializerOptions { WriteIndented = true });
            file.Flush(true);
        }
        File.Move(pending, FilePath, true);
    }
}

public sealed record DemoSportIdentity(int Id, string Name);
public sealed record DemoRankIdentity(int Id, int UserId, int SportId);
