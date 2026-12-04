using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MySql.Data.MySqlClient;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Services;
using SportHub.API.Repositories;

namespace SportHub.API.Data.Seed;

public static class DevelopmentDemo2026Command
{
    public const string Flag = "--seed-demo-2026";

    // Configuration validation only: no connections, filesystem, or credential logging.
    public static void Validate(IConfiguration configuration, IHostEnvironment environment, string[] args)
    {
        if (!environment.IsDevelopment() || args.Count(a => a == Flag) != 1 ||
            !configuration.GetValue<bool>("DemoSeed2026:Enabled"))
            throw new InvalidOperationException("Explicit Development demo opt-in and command required.");
        RequireConnection(configuration.GetConnectionString("DefaultConnection"));
        if ((configuration["RankSeasons:Finalization:Mode"] ?? "Disabled") != "Disabled" ||
            configuration.GetValue<bool>("RankSeasons:LifecycleScheduler:Enabled"))
            throw new InvalidOperationException("Demo command requires finalization and scheduler Disabled.");
        if (!int.TryParse(configuration["DemoSeed2026:ActorUserId"], out var actor) || actor <= 0 ||
            !int.TryParse(configuration["DemoSeed2026:SportId"], out var sport) || sport < 0 ||
            (sport == 0 && !configuration.GetValue<bool>("DemoSeed2026:CreateFootball")))
            throw new InvalidOperationException("Explicit existing sport and authorized actor IDs required.");
        var duration = configuration.GetValue<int?>("DemoSeed2026:SeasonDurationMinutes") ?? 120;
        if (duration is < 15 or > 1440) throw new InvalidOperationException("Season duration must be 15..1440 minutes.");
        var directory = configuration["DemoSeed2026:JournalDirectory"];
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory) || directory.StartsWith("\\\\"))
            throw new InvalidOperationException("An absolute local durable journal directory is required.");
    }

    public static MySqlConnectionStringBuilder RequireConnection(string? connection)
    {
        var target = DatabaseConfiguration.ParseMySqlTarget(connection);
        if (target.ConnectionProtocol != MySqlConnectionProtocol.Tcp || target.Pooling || target.AllowLoadLocalInfile)
            throw new InvalidOperationException("Demo seed requires TCP with connection pooling and local infile disabled.");
        return target;
    }

    public static async Task<int> RunAsync(IConfiguration configuration, IHostEnvironment environment,
        string[] args, CancellationToken token = default)
    {
        // No WebApplication.Build/host start, JWT/Azure setup, baseline seeder, migrations or scheduler.
        DemoSeedJournal? journal = null;
        var stage = "VALIDATE_OFFLINE_GUARDS";
        try
        {
            Validate(configuration, environment, args);
            var target = RequireConnection(configuration.GetConnectionString("DefaultConnection"));
            stage = "ACQUIRE_JOURNAL_AUTHORITY";
            using var authority = DemoSeedJournal.Acquire(configuration["DemoSeed2026:JournalDirectory"]!);
            var journalFile = Path.Combine(configuration["DemoSeed2026:JournalDirectory"]!, "registry.json");
            if (File.Exists(journalFile + ".pending"))
                throw new InvalidOperationException("Pending journal persistence requires owner reconciliation before connection.");
            // UNKNOWN/legacy authority must stop before any connection or seeder operation.
            RejectUnreconciledRegistry(journalFile, target);
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseMySQL(configuration.GetConnectionString("DefaultConnection")!).Options;
            await using var context = new AppDbContext(options);
            stage = "CONNECT_AND_VERIFY_EFFECTIVE_TARGET";
            await context.Database.OpenConnectionAsync(token);
            await using (var command = context.Database.GetDbConnection().CreateCommand())
            {
                command.CommandText = "SELECT DATABASE(),USER(),CURRENT_USER(),@@port";
                await using var reader = await command.ExecuteReaderAsync(token);
                if (!await reader.ReadAsync(token) || reader.GetString(0) != target.Database
                    || !DatabaseConfiguration.MatchesConfiguredUsername(reader.GetString(1), target.UserID)
                    || !DatabaseConfiguration.MatchesConfiguredUsername(reader.GetString(2), target.UserID)
                    || Convert.ToUInt32(reader.GetValue(3)) != target.Port)
                    throw new InvalidOperationException("Effective MySQL identity differs from the configured target.");
            }
            // One process/connection at a time, including runs using another journal directory.
            await using (var command = context.Database.GetDbConnection().CreateCommand())
            {
                command.CommandText = "SELECT GET_LOCK('sporthub_manual_demo_2026',0)";
                if (Convert.ToInt32(await command.ExecuteScalarAsync(token)) != 1)
                    throw new InvalidOperationException("Another demo command holds the sandbox lock.");
            }
            var actor = configuration.GetValue<int>("DemoSeed2026:ActorUserId");
            var sport = configuration.GetValue<int>("DemoSeed2026:SportId");
            stage = "VERIFY_PRIOR_REGISTRY_OR_PREFLIGHT";
            if (File.Exists(journalFile))
            {
                var prior = JsonSerializer.Deserialize<DemoSeedJournal>(await File.ReadAllTextAsync(journalFile, token))
                    ?? throw new InvalidOperationException("Invalid journal.");
                prior.ValidateCompleteShape();
                if (prior.Format != DemoSeedJournal.Version || prior.State != "COMPLETE" ||
                    !prior.MatchesTarget(target) || prior.ActorUserId != actor || (sport != 0 && prior.SportId != sport))
                    throw new InvalidOperationException("Incomplete or different journal: owner reconciliation required; never auto-replay.");
                await VerifyCompletedAsync(context, prior, token);
                Console.WriteLine("Demo registry COMPLETE: exact IDs verified; no writes performed.");
                return 0;
            }
            if (sport == 0)
            {
                if (!await SeasonFinalizationAuthorization.HasAsync(context, actor, Permissions.ManageRankSeasons, token))
                    throw new SeasonAdminForbiddenException();
                var football = await context.Sports.AsNoTracking().SingleOrDefaultAsync(s => s.Name == "Football", token);
                if (football is not null) sport = football.Id; // existing record is read/preserved, not owned
                else
                {
                    if (!await SeasonFinalizationAuthorization.HasAsync(context, actor, Permissions.CreateSport, token))
                        throw new SeasonAdminForbiddenException();
                    journal = new DemoSeedJournal { FilePath = journalFile, ActorUserId = actor, Server = target.Server,
                        Database = target.Database, Port = target.Port, Username = target.UserID,
                        Step = "CREATE_FOOTBALL", Season = RankSeasonsDemo2026Seeder.Plan(TimeProvider.System,
                            configuration.GetValue<int?>("DemoSeed2026:SeasonDurationMinutes") ?? 120) };
                    journal.Save();
                    // This guarded legacy workflow journals its exact ranks separately below.
                    var createdSport = await new SportService(new SportRepository(context, initializeRanks: false)).CreateAsync(new()
                        { Name = "Football", Status = "ACTIVE", DefaultMatchDurationMinutes = 90 });
                    sport = createdSport.Id; context.ChangeTracker.Clear();
                    journal.SportId = sport; journal.Records.Add(new("Sports", sport, true)); journal.Save();
                }
            }
            await PreflightAsync(context, actor, sport, token);
            // Validate all missing-account credentials before any transaction/write or registry creation.
            var accountNames = DevelopmentSeeder.Accounts.Select(a => a.Username).ToArray();
            var accountEmails = DevelopmentSeeder.Accounts.Select(a => a.Email).ToArray();
            var allExisting = await context.Users.AsNoTracking().Where(u => accountNames.Contains(u.Username) || accountEmails.Contains(u.Email)).ToListAsync(token);
            var roleId = await context.Roles.Where(r => r.Name == "USER").Select(r => r.Id).SingleAsync(token);
            var hasher = new PasswordHasher<User>();
            _ = DevelopmentSeeder.BuildMissingUsers(allExisting, roleId,
                name => configuration[$"DemoSeed2026:Passwords:{name}"], hasher, DateTime.UtcNow);
            journal ??= new DemoSeedJournal
            {
                FilePath = journalFile, ActorUserId = actor, SportId = sport, Server = target.Server,
                Database = target.Database, Port = target.Port, Username = target.UserID,
                Season = RankSeasonsDemo2026Seeder.Plan(TimeProvider.System,
                    configuration.GetValue<int?>("DemoSeed2026:SeasonDurationMinutes") ?? 120)
            };
            journal.Step = "CREATE_ACCOUNTS";
            stage = "EXECUTE_REQUESTED_SUBSET";
            journal.Save();
            var users = await DevelopmentSeeder.SeedAsync(context, configuration, hasher, journal, token);
            if (users.Count != 20) throw new InvalidOperationException("Account set did not resolve to exactly 20 users.");
            foreach (var user in users)
                if (!journal.Records.Any(r => r.Table == "Users" && r.Id == user.Id)) journal.Records.Add(new("Users", user.Id, false));
            journal.Save();
            await RankSeasonsDemo2026Seeder.SeedAsync(context, sport, actor, users.Select(u => u.Id).ToArray(), journal, token);
            journal.State = "COMPLETE";
            journal.Step = "ONE_CURRENT_UPCOMING_SEASON_READY_FOR_OWNER_ACTIVATION";
            journal.ValidateCompleteShape();
            journal.Save();
            Console.WriteLine($"Demo seed COMPLETE: 20 accounts, 20 registered ranks, 1 UPCOMING season. Activate manually before {journal.Season!.EndAt:O}. Review local exact-ID registry. Finalization remains Disabled.");
            return 0;
        }
        catch
        {
            // Never echo provider exceptions/configuration/credentials. A failed durable write also
            // leaves an earlier IN_PROGRESS journal that cannot be replayed automatically.
            if (journal is not null)
            {
                journal.State = "UNKNOWN_REQUIRES_OWNER_RECONCILIATION";
                try { journal.Save(); } catch { /* retain last durable authority */ }
            }
            Console.Error.WriteLine($"Demo seed refused/interrupted at {stage}. No automatic retry/cleanup. Review guards and durable registry privately; database outcome may be UNKNOWN.");
            return 1;
        }
    }

    public static void RejectUnreconciledRegistry(string path, MySqlConnectionStringBuilder target)
    {
        if (!File.Exists(path)) return;
        var prior = JsonSerializer.Deserialize<DemoSeedJournal>(File.ReadAllText(path))
            ?? throw new InvalidOperationException("Invalid existing registry.");
        if (prior.State != "COMPLETE" || prior.Format != DemoSeedJournal.Version)
            throw new InvalidOperationException("Existing registry requires owner reconciliation; no connection/replay allowed.");
        prior.ValidateCompleteShape();
        if (!prior.MatchesTarget(target))
            throw new InvalidOperationException("Existing registry belongs to a different configured target; no connection/replay allowed.");
    }

    private static async Task PreflightAsync(AppDbContext context, int actor, int sport, CancellationToken token)
    {
        if (!await context.Sports.AnyAsync(s => s.Id == sport && s.Name == "Football" && s.Status == "ACTIVE", token) ||
            !await SeasonFinalizationAuthorization.HasAsync(context, actor, Permissions.ManageRankSeasons, token))
            throw new InvalidOperationException("Existing supported Football sport and current DB management grant required.");
        if (await context.RankSeasons.AnyAsync(s => s.SportId == sport, token))
            throw new InvalidOperationException("Sport already has Season history. Do not adopt existing Seasons or use a new registry to retry.");
        string[] allowed = [Permissions.ViewSports, Permissions.ViewVenues, Permissions.ViewCourts,
            Permissions.CreateBooking, Permissions.ViewOwnBookings, Permissions.ViewTeams, Permissions.CreateTeam,
            Permissions.ViewTournaments, Permissions.RegisterTournament, Permissions.ViewMatches,
            Permissions.CreateReview, Permissions.ViewSupport];
        var role = await context.Roles.Include(r => r.RolePermissions).ThenInclude(r => r.Permission)
            .SingleAsync(r => r.Name == "USER", token);
        if (role.RolePermissions.Any(p => !allowed.Contains(p.Permission.Name)))
            throw new InvalidOperationException("USER role has unexpected elevated permissions.");
        var names = DevelopmentSeeder.Accounts.Select(a => a.Username).ToArray();
        var existing = await context.Users.Include(u => u.Profile).Include(u => u.UserRoles)
            .Where(u => names.Contains(u.Username)).ToListAsync(token);
        if (existing.Any(u => u.Status != Enums.UserStatus.Active || u.Profile is null || !u.UserRoles.Any(r => r.RoleId == role.Id)))
            throw new InvalidOperationException("Existing account dependencies require owner review, not automatic repair.");
    }

    private static async Task VerifyCompletedAsync(AppDbContext context, DemoSeedJournal journal, CancellationToken token)
    {
        var userIds = journal.Records.Where(r => r.Table == "Users").Select(r => r.Id).ToArray();
        var seasonIds = journal.Records.Where(r => r.Table == "RankSeasons").Select(r => r.Id).ToArray();
        var users = await context.Users.AsNoTracking().Include(u => u.Profile).Include(u => u.UserRoles)
            .Where(u => userIds.Contains(u.Id)).ToListAsync(token);
        if (users.Count != 20 || !users.Select(u => u.Username).Order().SequenceEqual(DevelopmentSeeder.Accounts.Select(a => a.Username).Order()) ||
            users.Any(u => u.Profile is null || u.UserRoles.Count == 0)) throw new InvalidOperationException("Completed account registry drift.");
        var seasons = await context.RankSeasons.AsNoTracking().Where(s => seasonIds.Contains(s.Id)).ToListAsync(token);
        var plan = journal.Season!;
        if (seasons.Count != 1 || !seasons.Any(s =>
            s.SportId == journal.SportId && s.SeasonNumber == plan.Number && s.Name == plan.Name &&
            s.StartAt == plan.StartAt && s.EndAt == plan.EndAt))
            throw new InvalidOperationException("Completed season identity drift.");
        foreach (var entry in journal.Records)
        {
            var present = entry.Table switch
            {
                "Sports" => await context.Sports.AnyAsync(s => s.Id == entry.Id && s.Id == journal.SportId && s.Name == "Football" && s.Status == "ACTIVE", token),
                "Users" => users.Any(u => u.Id == entry.Id),
                "UserProfiles" => await context.UserProfiles.AnyAsync(p => p.Id == entry.Id && userIds.Contains(p.UserId), token),
                "UserRoles" => await context.UserRoles.AnyAsync(r => r.Id == entry.Id && userIds.Contains(r.UserId) && r.Role.Name == "USER", token),
                "UserSportRanks" => await context.UserSportRanks.AnyAsync(r => r.Id == entry.Id && userIds.Contains(r.UserId) && r.SportId == journal.SportId, token),
                "RankSeasons" => await context.RankSeasons.AnyAsync(s => s.Id == entry.Id && s.SportId == journal.SportId, token),
                "RankSeasonLifecycleAudits" => await context.RankSeasonLifecycleAudits.AnyAsync(a => a.Id == entry.Id && a.ActorUserId == journal.ActorUserId &&
                    seasonIds.Contains(a.SeasonId) && a.SportId == journal.SportId && a.PreviousStatus == null && a.NewStatus == "UPCOMING", token),
                _ => false
            };
            if (!present) throw new InvalidOperationException("Completed exact-ID registry drift.");
        }
    }
}

public sealed record DemoSeedRecord(string Table, int Id, bool Created);

public sealed class DemoSeedJournal
{
    // Older fixed-target registries are intentionally not upgraded/adopted.
    public const string Version = "SPORTHUB_DEMO_CURRENT_V3";
    public string Format { get; set; } = Version;
    public string Server { get; set; } = "";
    public string Database { get; set; } = "";
    public uint Port { get; set; }
    public string Username { get; set; } = "";
    public string State { get; set; } = "IN_PROGRESS";
    public string Step { get; set; } = "CREATE_ACCOUNTS";
    public int ActorUserId { get; set; }
    public int SportId { get; set; }
    public RankSeasonsDemo2026Seeder.SeasonPlan? Season { get; set; }
    public List<DemoSeedRecord> Records { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore] public string FilePath { get; set; } = "";

    public void ValidateCompleteShape()
    {
        if (Format != Version || State != "COMPLETE" || string.IsNullOrWhiteSpace(Server)
            || string.IsNullOrWhiteSpace(Database) || Port is < 1 or > 65535 || string.IsNullOrWhiteSpace(Username) ||
            ActorUserId <= 0 || SportId <= 0 || Season is null || Season.Number != 1 ||
            Season.StartAt.Kind != DateTimeKind.Utc || Season.EndAt.Kind != DateTimeKind.Utc ||
            Season.StartAt >= Season.EndAt || string.IsNullOrWhiteSpace(Season.Name) ||
            Records.Any(r => r.Id <= 0) ||
            Records.Select(r => (r.Table, r.Id)).Distinct().Count() != Records.Count)
            throw new InvalidOperationException("Invalid complete registry identity.");
        var expected = new Dictionary<string, int>
        {
            ["Users"] = 20, ["UserSportRanks"] = 20,
            ["RankSeasons"] = 1, ["RankSeasonLifecycleAudits"] = 1
        };
        foreach (var pair in expected)
            if (Records.Count(r => r.Table == pair.Key) != pair.Value)
                throw new InvalidOperationException("Incomplete exact-ID registry.");
        var newUsers = Records.Count(r => r.Table == "Users" && r.Created);
        if (Records.Count(r => r.Table == "UserProfiles") != newUsers ||
            Records.Count(r => r.Table == "UserRoles") != newUsers ||
            Records.Count(r => r.Table == "Sports") > 1 ||
            Records.Any(r => r.Table == "Sports" && (r.Id != SportId || !r.Created)) ||
            Records.Any(r => !expected.ContainsKey(r.Table) && r.Table is not ("UserProfiles" or "UserRoles" or "Sports")) ||
            Records.Any(r => r.Table is "RankSeasons" or "RankSeasonLifecycleAudits" && !r.Created))
            throw new InvalidOperationException("Unsupported ownership registry.");
    }

    public bool MatchesTarget(MySqlConnectionStringBuilder target) =>
        string.Equals(Server, target.Server, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Database, target.Database, StringComparison.Ordinal)
        && Port == target.Port
        && string.Equals(Username, target.UserID, StringComparison.OrdinalIgnoreCase);

    public static FileStream Acquire(string directory)
    {
        if (!Directory.Exists(directory) || (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("Prepare an existing private durable local journal directory.");
        return new FileStream(Path.Combine(directory, "authority.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
    }
    public void Save()
    {
        var temporary = FilePath + ".pending";
        // Never overwrite a previous failed persistence attempt or infer its outcome.
        using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            JsonSerializer.Serialize(file, this, new JsonSerializerOptions { WriteIndented = true });
            file.Flush(true);
        }
        File.Move(temporary, FilePath, true);
    }
}
