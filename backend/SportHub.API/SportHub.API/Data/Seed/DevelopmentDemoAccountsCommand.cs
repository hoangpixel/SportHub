using System.Data;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;
using SportHub.API.Entities;
using SportHub.API.Helpers;

namespace SportHub.API.Data.Seed;

// Separate from season/rank journal V2: no season writes, no HTTP host, no automatic startup.
public static class DevelopmentDemoAccountsCommand
{
    public const string Flag = "--seed-demo-accounts";
    public const string Section = "DemoAccounts";

    public static void Validate(IConfiguration config, IHostEnvironment environment, string[] args)
    {
        if (!environment.IsDevelopment() || args.Count(a => a == Flag) != 1 || args.Contains(DevelopmentDemo2026Command.Flag) ||
            !config.GetValue<bool>($"{Section}:Enabled"))
            throw new InvalidOperationException("Explicit Development accounts-only opt-in and command required.");
        DevelopmentDemo2026Command.RequireConnection(config.GetConnectionString("DefaultConnection"));
        if ((config["RankSeasons:Finalization:Mode"] ?? "Disabled") != "Disabled" ||
            config.GetValue<bool>("RankSeasons:LifecycleScheduler:Enabled") ||
            config.GetValue<bool>("DemoSeed2026:Enabled") || config.GetValue<bool>("DemoSeed2026:AutoSeedOnStartup"))
            throw new InvalidOperationException("Other seed opt-ins, finalization and scheduler must be Disabled.");
        var password = config[$"{Section}:SharedPassword"];
        if (string.IsNullOrWhiteSpace(password) || password.Length is < 8 or > 256)
            throw new InvalidOperationException("Configure a shared demo password of 8..256 characters; no fallback exists.");
        var directory = config[$"{Section}:JournalDirectory"];
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory) || directory.StartsWith("\\\\"))
            throw new InvalidOperationException("Prepare an absolute private durable accounts journal directory.");
    }

    public static void RequireSafeDemoGrants(IEnumerable<string> grants)
    {
        if (grants.Any(p => p is Permissions.ManageRankSeasons or Permissions.FinalizeRankSeasons))
            throw new InvalidOperationException("New non-admin demo accounts must not inherit season management/finalization grants; review role policy without rewriting it.");
    }

    public static DemoAccountsJournal? LoadPrior(string path, MySqlConnectionStringBuilder target)
    {
        if (File.Exists(path + ".pending")) throw new InvalidOperationException("Pending accounts journal requires owner reconciliation.");
        if (!File.Exists(path)) return null;
        var prior = JsonSerializer.Deserialize<DemoAccountsJournal>(File.ReadAllText(path))
            ?? throw new InvalidOperationException("Invalid accounts journal.");
        prior.ValidateComplete(target); // UNKNOWN, IN_PROGRESS, legacy and wrong target never replay.
        return prior;
    }

    public static async Task<int> RunAsync(IConfiguration config, IHostEnvironment environment, string[] args, CancellationToken token = default)
    {
        DemoAccountsJournal? journal = null;
        try
        {
            Validate(config, environment, args); // before journal I/O or connection
            var targetConfiguration = DevelopmentDemo2026Command.RequireConnection(config.GetConnectionString("DefaultConnection"));
            using var authority = DemoSeedJournal.Acquire(config[$"{Section}:JournalDirectory"]!);
            var path = Path.Combine(config[$"{Section}:JournalDirectory"]!, "registry.json");
            var prior = LoadPrior(path, targetConfiguration);
            var options = new DbContextOptionsBuilder<AppDbContext>().UseMySQL(config.GetConnectionString("DefaultConnection")!).Options;
            await using var db = new AppDbContext(options);
            await db.Database.OpenConnectionAsync(token);
            await using (var target = db.Database.GetDbConnection().CreateCommand())
            {
                target.CommandText = "SELECT DATABASE(),USER(),CURRENT_USER(),@@port";
                await using var reader = await target.ExecuteReaderAsync(token);
                if (!await reader.ReadAsync(token) || reader.GetString(0) != targetConfiguration.Database
                    || !DatabaseConfiguration.MatchesConfiguredUsername(reader.GetString(1), targetConfiguration.UserID)
                    || !DatabaseConfiguration.MatchesConfiguredUsername(reader.GetString(2), targetConfiguration.UserID)
                    || Convert.ToUInt32(reader.GetValue(3)) != targetConfiguration.Port)
                    throw new InvalidOperationException("Effective accounts database/principal differs from configured target.");
            }
            // Same connection-wide lock as the existing rank/season demo command.
            await using (var gate = db.Database.GetDbConnection().CreateCommand())
            {
                gate.CommandText = "SELECT GET_LOCK('sporthub_manual_demo_2026',0)";
                if (Convert.ToInt32(await gate.ExecuteScalarAsync(token)) != 1)
                    throw new InvalidOperationException("Another demo command owns the target.");
            }
            if (prior is not null)
            {
                // Reconcile COMPLETE using exact IDs, without password/role repair or any writes.
                var priorIds = prior.Accounts.Select(a => a.Id).ToArray();
                var saved = await db.Users.AsNoTracking().Where(u => priorIds.Contains(u.Id))
                    .Select(u => new { u.Id, u.Username }).ToListAsync(token);
                if (prior.Accounts.Any(a => !saved.Any(u => u.Id == a.Id && string.Equals(u.Username, a.Username, StringComparison.OrdinalIgnoreCase))))
                    throw new InvalidOperationException("Completed account identity drift; do not recreate.");
                Console.WriteLine("Demo accounts COMPLETE: 23 exact identities verified; no writes performed. Existing credentials/roles remain unchanged.");
                return 0;
            }
            if (await db.RankSeasons.AnyAsync(token) || await db.UserSportRanks.AnyAsync(token))
                throw new InvalidOperationException("Accounts bootstrap is for a fresh approved Development database without rank/season data.");

            journal = new DemoAccountsJournal
            {
                FilePath = path,
                Server = targetConfiguration.Server,
                Database = targetConfiguration.Database,
                Port = targetConfiguration.Port,
                Username = targetConfiguration.UserID
            };
            journal.Save(); // durable intent before any DB writes
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            var newRoleIds = await RoleSeeder.SeedAsync(db);
            await PermissionSeeder.SeedAsync(db, newRoleIds);
            var roleNames = DefaultRolePermissions.Matrix.Keys.ToArray();
            var roleIds = await db.Roles.AsNoTracking().Where(r => roleNames.Contains(r.Name))
                .ToDictionaryAsync(r => r.Name, r => r.Id, token);
            // Parent role locks also serialize FK-backed grant additions during account creation.
            // Never grant a reserved Season permission via a concurrent role-policy change.
            foreach (var role in roleIds.OrderBy(r => r.Value))
            {
                await using var roleLock = db.Database.GetDbConnection().CreateCommand();
                roleLock.Transaction = tx.GetDbTransaction();
                roleLock.CommandText = "SELECT Id FROM Roles WHERE Id=@id AND Name=@name FOR UPDATE";
                var id = roleLock.CreateParameter(); id.ParameterName = "@id"; id.Value = role.Value; roleLock.Parameters.Add(id);
                var name = roleLock.CreateParameter(); name.ParameterName = "@name"; name.Value = role.Key; roleLock.Parameters.Add(name);
                if (await roleLock.ExecuteScalarAsync(token) is null) throw new InvalidOperationException("Role identity changed; do not create accounts.");
            }
            var existing = await db.Users.AsNoTracking().ToListAsync(token);
            var created = DevelopmentSeeder.BuildMissingDemoAccounts(existing, roleIds,
                _ => config[$"{Section}:SharedPassword"], new PasswordHasher<User>(), DateTime.UtcNow);
            var assignedRoleIds = created.SelectMany(u => u.UserRoles.Select(r => r.RoleId)).Distinct().ToArray();
            RequireSafeDemoGrants(await db.RolePermissions.AsNoTracking().Where(r => assignedRoleIds.Contains(r.RoleId) && r.Role.Name != "ADMIN")
                .Select(r => r.Permission.Name).ToListAsync(token));
            db.Users.AddRange(created);
            await db.SaveChangesAsync(token);
            foreach (var spec in DevelopmentSeeder.AllAccounts)
            {
                var user = created.SingleOrDefault(u => u.Username == spec.Username)
                    ?? existing.Single(u => string.Equals(u.Username, spec.Username, StringComparison.OrdinalIgnoreCase));
                var isNew = created.Contains(user);
                journal.Accounts.Add(new(spec.Username, user.Id, isNew, isNew ? user.Profile!.Id : null,
                    isNew ? user.UserRoles.Single().Id : null, isNew ? user.UserRoles.Single().RoleId : null));
            }
            journal.Save(); // exact generated IDs durable BEFORE commit; ambiguous outcomes never auto-retry
            await tx.CommitAsync(token);
            journal.State = "COMPLETE";
            journal.ValidateComplete(targetConfiguration);
            journal.Save();
            Console.WriteLine($"Demo accounts COMPLETE: {created.Count} created, {23-created.Count} preserved. Existing accounts were not repaired; their credentials/roles may differ. Finalization/Scheduler remain Disabled.");
            return 0;
        }
        catch
        {
            if (journal is not null)
            {
                journal.State = "UNKNOWN_REQUIRES_OWNER_RECONCILIATION";
                try { journal.Save(); } catch { /* preserve prior durable file/pending authority */ }
            }
            Console.Error.WriteLine("Demo accounts refused/interrupted. No retry/cleanup. Review configured target, grants and private journal; database outcome may be UNKNOWN. No credential/provider details logged.");
            return 1;
        }
    }
}

public sealed record DemoAccountIdentity(string Username, int Id, bool Created, int? ProfileId, int? UserRoleId, int? RoleId);

public sealed class DemoAccountsJournal
{
    public const string Version = "SPORTHUB_DEMO_ACCOUNTS_V2";
    public string Format { get; set; } = Version;
    public string Server { get; set; } = "";
    public string Database { get; set; } = "";
    public uint Port { get; set; }
    public string Username { get; set; } = "";
    public string State { get; set; } = "IN_PROGRESS";
    public List<DemoAccountIdentity> Accounts { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public string FilePath { get; set; } = "";
    public void ValidateComplete(MySqlConnectionStringBuilder target)
    {
        if (Format != Version || !string.Equals(Server, target.Server, StringComparison.OrdinalIgnoreCase)
            || Database != target.Database || Port != target.Port
            || !string.Equals(Username, target.UserID, StringComparison.OrdinalIgnoreCase) || State != "COMPLETE" ||
            Accounts.Count != 23 || Accounts.Select(a => a.Id).Distinct().Count() != 23 ||
            !Accounts.Select(a => a.Username).Order().SequenceEqual(DevelopmentSeeder.AllAccounts.Select(a => a.Username).Order()) ||
            Accounts.Any(a => a.Id <= 0 || (a.Created ? a.ProfileId is null or <= 0 || a.UserRoleId is null or <= 0 || a.RoleId is null or <= 0
                : a.ProfileId is not null || a.UserRoleId is not null || a.RoleId is not null)))
            throw new InvalidOperationException("Unsupported/incomplete accounts journal; owner reconciliation required.");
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
