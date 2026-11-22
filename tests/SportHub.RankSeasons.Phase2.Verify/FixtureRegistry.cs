using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services.Interfaces;

namespace SportHub.RankSeasons.Phase2.Verify;

internal sealed record RankIdentity(int Id, int UserId, int SportId);
internal sealed record SnapshotIdentity(int Id, int SeasonId, int UserId);
internal sealed record TransientIdentity(string Table, int Id);
internal sealed record FixtureGroup(int SportId, int OtherSportId, int SeasonId, int OtherSeasonId, int[] UserIds);

internal sealed class FixtureRegistry
{
    public string Prefix { get; set; } = "rs_p2_" + Guid.NewGuid().ToString("N");
    public string Database { get; set; } = "sporthub";
    public Dictionary<int, string> Users { get; set; } = [];
    public Dictionary<int, string> Sports { get; set; } = [];
    public Dictionary<int, string> Seasons { get; set; } = [];
    public List<RankIdentity> Ranks { get; set; } = [];
    public List<SnapshotIdentity> Snapshots { get; set; } = [];
    public List<SnapshotIdentity> Enrollments { get; set; } = [];
    public List<TransientIdentity> RolledBackRows { get; set; } = [];
    public bool Cleaned { get; set; }

    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public void Save(string path)
    {
        WriteJournal(path, this);
    }

    internal static void WriteJournal(string path, object value)
    {
        var json = JsonSerializer.Serialize(value, Json);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.WriteAllText(path + ".next", json);
                File.Move(path + ".next", path, overwrite: true);
                return;
            }
            catch (Exception exception) when (attempt < 4 && exception is IOException or UnauthorizedAccessException)
            {
                // Windows/OneDrive can briefly hold the existing journal during replacement.
                // Keep retries bounded; a persistent failure still aborts the fixture transaction.
                Thread.Sleep(50 * (attempt + 1));
            }
        }
    }

    public static FixtureRegistry Read(string path)
    {
        var roots = new[] { "rank-seasons-phase2", "rank-seasons-phase3", "rank-seasons-phase4", "rank-seasons-phase5", "rank-seasons-phase6", "rank-seasons-phase7", "rank-seasons-phase8", "rank-seasons-phase11" }.Select(folder=>
            Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), ".local-database", folder))+Path.DirectorySeparatorChar);
        if (!roots.Any(root=>Path.GetFullPath(path).StartsWith(root,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Recovery registry must be inside .local-database/rank-seasons-phase2.");
        var registry = JsonSerializer.Deserialize<FixtureRegistry>(File.ReadAllText(path), Json)
            ?? throw new InvalidOperationException("Invalid fixture registry.");
        registry.Validate();
        return registry;
    }

    private void Validate()
    {
        if (!(Database == "sporthub" || Database == "sporthub_rs_phase7_clone" && Prefix.StartsWith("rs_p7_",StringComparison.Ordinal)) || !Regex.IsMatch(Prefix, "^rs_p(?:[2345678]|11)_[0-9a-f]{32}$") ||
            Users.Values.Concat(Sports.Values).Concat(Seasons.Values).Any(name => !name.StartsWith(Prefix + "_", StringComparison.Ordinal)) ||
            Users.Keys.Concat(Sports.Keys).Concat(Seasons.Keys).Any(id => id <= 0) ||
            Ranks.Any(r => !Users.ContainsKey(r.UserId) || !Sports.ContainsKey(r.SportId)))
            throw new InvalidOperationException("Registry ownership is invalid; cleanup refused.");
    }

    private void ValidateConnection(string connectionString)
    {
        Validate();var target=new MySqlConnectionStringBuilder(connectionString);
        if(target.Database!=Database || target.Port!=3306 || !new[]{"localhost","127.0.0.1","::1"}.Contains(target.Server,StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Fixture registry cannot cross its exact loopback database boundary.");
    }

    public async Task<FixtureGroup> CreateAsync(string name, int[] ratings, string connectionString, string path, int extraUsers = 0,
        RankSeasonStatus initialStatus = RankSeasonStatus.CLOSING, bool zeroCounters = false)
    {
        ValidateConnection(connectionString);
        await using var context = Context(connectionString);
        await using var transaction = await context.Database.BeginTransactionAsync();
        var now = SportHub.API.Services.SeasonEnrollmentService.UtcNow(TimeProvider.System);
        var sport = new Sport { Name = Prefix + "_" + name + "_Badminton" };
        var otherSport = new Sport { Name = Prefix + "_" + name + "_Football" };
        context.Sports.AddRange(sport, otherSport);
        var users = Enumerable.Range(0, ratings.Length + extraUsers).Select(index => new User
        {
            Username = Prefix + "_" + name + "_" + index,
            Email = Prefix + "_" + name + "_" + index + "@example.test",
            PasswordHash = "FIXTURE_NOT_A_LOGIN"
        }).ToArray();
        context.Users.AddRange(users);
        await context.SaveChangesAsync();
        Sports.Add(sport.Id, sport.Name);
        Sports.Add(otherSport.Id, otherSport.Name);
        foreach (var user in users) Users.Add(user.Id, user.Username);
        // Journal allocated IDs before commit; a crash before commit leaves no rows to remove.
        Save(path);
        var ranks = new List<UserSportRank>();
        for (var index = 0; index < ratings.Length; index++)
        {
            ranks.Add(new(users[index].Id, sport.Id)
            {
                RatingPoints = ratings[index], RankTier = RankTierCalculator.Calculate(ratings[index]),
                RankedMatches = 0, Wins = 0, Losses = 0, Draws = 0
            });
            ranks.Add(new(users[index].Id, otherSport.Id)
            {
                RatingPoints = 777 + index, RankTier = RankTierCalculator.Calculate(777 + index),
                RankedMatches = 0, Wins = 0, Losses = 0, Draws = 0
            });
        }
        context.UserSportRanks.AddRange(ranks);
        var season = new RankSeason(sport.Id, 1, Prefix + "_" + name + "_S1", now.AddDays(-30),
            now.AddDays(30), now);
        var otherSeason = new RankSeason(otherSport.Id, 1, Prefix + "_" + name + "_OtherS1", now.AddDays(-30), now.AddDays(30), now);
        context.RankSeasons.AddRange(season, otherSeason);
        await context.SaveChangesAsync();
        Seasons.Add(season.Id, season.Name);
        Seasons.Add(otherSeason.Id, otherSeason.Name);
        Ranks.AddRange(ranks.Select(r => new RankIdentity(r.Id, r.UserId, r.SportId)));
        // Controlled engine fixtures: enroll zero-counter starting records first, then seed
        // synthetic season counters for the existing fixture-only completion gate. Never legacy repair.
        if(initialStatus!=RankSeasonStatus.UPCOMING)
        {
            var enrollments=ranks.Select(r=>new UserSeasonEnrollment(r.SportId==sport.Id?season.Id:otherSeason.Id,2,r,SeasonEnrollmentSource.FRESH_START,now)).ToArray();
            context.UserSeasonEnrollments.AddRange(enrollments);
            await context.SaveChangesAsync();
            Enrollments.AddRange(enrollments.Select(e=>new SnapshotIdentity(e.Id,e.SeasonId,e.UserId)));
            season.ActivateWithEnrollments(now);otherSeason.ActivateWithEnrollments(now);
            await context.SaveChangesAsync(); // Persist the audited UPCOMING -> ACTIVE boundary before CLOSING.
            if(initialStatus==RankSeasonStatus.CLOSING)season.TransitionTo(RankSeasonStatus.CLOSING,now);
            if(!zeroCounters)
                foreach(var rank in ranks)
                {
                    var other=rank.SportId==otherSport.Id;
                    rank.RankedMatches=other?9:7;rank.Wins=other?5:4;rank.Losses=other?3:2;rank.Draws=1;
                }
            await context.SaveChangesAsync();
        }
        Save(path);
        await transaction.CommitAsync();
        Console.WriteLine($"Fixture {name}: Sports={sport.Id},{otherSport.Id}; Seasons={season.Id},{otherSeason.Id}; Users={users.Length}; Ranks={ranks.Count}");
        return new(sport.Id, otherSport.Id, season.Id, otherSeason.Id, users.Select(u => u.Id).ToArray());
    }

    public async Task<int> AddUpcomingAsync(int sportId, string connectionString, string path)
    {
        await using var context = Context(connectionString);
        await using var transaction = await context.Database.BeginTransactionAsync();
        var now = DateTime.UtcNow;
        var season = new RankSeason(sportId, 2, Prefix + "_upcoming", now.AddDays(31), now.AddDays(61), now);
        context.RankSeasons.Add(season);
        await context.SaveChangesAsync();
        Seasons.Add(season.Id, season.Name);
        Save(path);
        await transaction.CommitAsync();
        return season.Id;
    }

    public static AppDbContext Context(string connectionString) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connectionString).Options);

    public async Task CleanupAsync(string connectionString, string path)
    {
        ValidateConnection(connectionString);
        await using var context = Context(connectionString);
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
        var userIds = Users.Keys.ToArray();
        var sportIds = Sports.Keys.ToArray();
        var seasonIds = Seasons.Keys.ToArray();
        foreach (var id in (await context.Sports.AsNoTracking().Where(s => sportIds.Contains(s.Id)).Select(s => s.Id).ToListAsync()).Order())
            await RankSeasonWriteLock.AcquireAsync(context, id);
        foreach (var id in userIds.Order())
            await context.Users.FromSqlInterpolated($"SELECT * FROM `Users` WHERE `Id`={id} FOR UPDATE").AsNoTracking().ToListAsync();
        foreach (var user in await context.Users.Where(u => userIds.Contains(u.Id)).ToListAsync())
            if (user.Username != Users[user.Id] || user.Email != user.Username + "@example.test") throw new InvalidOperationException("User ownership mismatch.");
        foreach (var sport in await context.Sports.Where(s => sportIds.Contains(s.Id)).ToListAsync())
            if (sport.Name != Sports[sport.Id]) throw new InvalidOperationException("Sport ownership mismatch.");
        var seasons = await context.RankSeasons.Where(s => sportIds.Contains(s.SportId) || seasonIds.Contains(s.Id)).ToListAsync();
        if (seasons.Any(s => !Seasons.TryGetValue(s.Id, out var expectedName) || s.Name != expectedName || !sportIds.Contains(s.SportId)))
            throw new InvalidOperationException("Unowned season depends on fixture parents; cleanup refused.");
        var ranks = await context.UserSportRanks.Where(r => userIds.Contains(r.UserId) || sportIds.Contains(r.SportId)).ToListAsync();
        if (ranks.Any(r => !Ranks.Contains(new(r.Id, r.UserId, r.SportId))))
            throw new InvalidOperationException("Unowned rank depends on fixture parents; cleanup refused.");
        var snapshots = await context.UserSeasonRankResults.Where(r => userIds.Contains(r.UserId) || seasonIds.Contains(r.SeasonId)).ToListAsync();
        var enrollments = await context.UserSeasonEnrollments.Where(e => userIds.Contains(e.UserId) || seasonIds.Contains(e.SeasonId)).ToListAsync();
        if(enrollments.Any(e=>!seasonIds.Contains(e.SeasonId) || !userIds.Contains(e.UserId) || !Ranks.Contains(new(e.UserSportRankId,e.UserId,e.SportId))))
            throw new InvalidOperationException("Unowned enrollment depends on fixture parents.");
        foreach(var e in enrollments)
        {
            var id=new SnapshotIdentity(e.Id,e.SeasonId,e.UserId);
            if(!Enrollments.Contains(id))Enrollments.Add(id);
        }
        if (snapshots.Any(r => !seasonIds.Contains(r.SeasonId) || !userIds.Contains(r.UserId)))
            throw new InvalidOperationException("Unowned snapshot depends on fixture parents; cleanup refused.");
        // Discover committed snapshots after a crash/uncertain response using BOTH owned season and user IDs.
        foreach (var snapshot in snapshots)
        {
            var identity = new SnapshotIdentity(snapshot.Id, snapshot.SeasonId, snapshot.UserId);
            if (Snapshots.Any(s => s.Id == identity.Id && s != identity)) throw new InvalidOperationException("Snapshot ownership mismatch.");
            if (!Snapshots.Contains(identity)) Snapshots.Add(identity);
        }
        Save(path);
        await CheckOtherReferences(context, userIds, sportIds, seasonIds);
        var snapshotIds = snapshots.Select(s => s.Id).ToArray();
        var rankIds = ranks.Select(r => r.Id).ToArray();
        Console.WriteLine($"Cleanup registry: {path}; Users={userIds.Length}; Sports={sportIds.Length}; Seasons={seasonIds.Length}; Ranks={rankIds.Length}; Snapshots={snapshotIds.Length}");
        await context.UserSeasonRankResults.Where(r => snapshotIds.Contains(r.Id)).ExecuteDeleteAsync();
        var enrollmentIds=enrollments.Select(e=>e.Id).ToArray();
        await context.UserSeasonEnrollments.Where(e=>enrollmentIds.Contains(e.Id)).ExecuteDeleteAsync();
        await context.UserSportRanks.Where(r => rankIds.Contains(r.Id)).ExecuteDeleteAsync();
        await context.RankSeasons.Where(s => seasonIds.Contains(s.Id)).ExecuteDeleteAsync();
        await context.Sports.Where(s => sportIds.Contains(s.Id)).ExecuteDeleteAsync();
        await context.Users.Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();
        if (await context.Users.AnyAsync(u => userIds.Contains(u.Id) || u.Username.StartsWith(Prefix)) ||
            await context.Sports.AnyAsync(s => sportIds.Contains(s.Id) || s.Name.StartsWith(Prefix)) ||
            await context.RankSeasons.AnyAsync(s => seasonIds.Contains(s.Id) || s.Name.StartsWith(Prefix)) ||
            await context.UserSportRanks.AnyAsync(r => rankIds.Contains(r.Id)) ||
            await context.UserSeasonRankResults.AnyAsync(r => snapshotIds.Contains(r.Id)))
            throw new InvalidOperationException("Fixture cleanup verification failed.");
        await transaction.CommitAsync();
        Cleaned = true;
        Save(path);
        Console.WriteLine("PASS Fixture cleanup complete: " + Prefix);
    }

    private static async Task CheckOtherReferences(AppDbContext context, int[] users, int[] sports, int[] seasons)
    {
        var connection = (MySqlConnection)context.Database.GetDbConnection();
        var transaction = (MySqlTransaction)context.Database.CurrentTransaction!.GetDbTransaction();
        var references = new List<(string Table, string Column, string Parent)>();
        await using (var command = new MySqlCommand("SELECT TABLE_NAME,COLUMN_NAME,REFERENCED_TABLE_NAME FROM information_schema.KEY_COLUMN_USAGE WHERE CONSTRAINT_SCHEMA=DATABASE() AND REFERENCED_TABLE_SCHEMA=DATABASE() AND LOWER(REFERENCED_TABLE_NAME) IN ('users','sports','rankseasons')", connection, transaction))
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync()) references.Add((reader.GetString(0), reader.GetString(1), reader.GetString(2).ToLowerInvariant()));
        foreach (var reference in references)
        {
            if (new[] { "usersportranks", "rankseasons", "userseasonrankresults", "userseasonenrollments" }.Contains(reference.Table.ToLowerInvariant())) continue;
            var ids = reference.Parent switch { "users" => users, "sports" => sports, _ => seasons };
            if (ids.Length == 0) continue;
            var parameters = ids.Select((_, index) => "@id" + index).ToArray();
            await using var command = new MySqlCommand($"SELECT COUNT(*) FROM `{reference.Table.Replace("`", "``")}` WHERE `{reference.Column.Replace("`", "``")}` IN ({string.Join(',', parameters)})", connection, transaction);
            for (var index = 0; index < ids.Length; index++) command.Parameters.AddWithValue(parameters[index], ids[index]);
            if (Convert.ToInt64(await command.ExecuteScalarAsync()) != 0)
                throw new InvalidOperationException("Unexpected dependency in " + reference.Table + "; cleanup refused before deleting any fixture.");
        }
    }
}

// This permissive implementation exists only in the verification executable, never in the API assembly/DI.
internal sealed class FixtureMatchCompletionGate(FixtureRegistry registry, AppDbContext context) : ISeasonMatchCompletionGate
{
    public async Task<bool> IsCompleteAsync(SeasonMatchCompletionRequest season, CancellationToken cancellationToken = default)
    {
        if (!registry.Seasons.TryGetValue(season.SeasonId, out var name) || !registry.Sports.ContainsKey(season.SportId)) return false;
        if (!await context.RankSeasons.AnyAsync(s => s.Id == season.SeasonId && s.SportId == season.SportId && s.Name == name, cancellationToken)) return false;
        var ranks = await context.UserSportRanks.AsNoTracking().Where(r => r.SportId == season.SportId).ToListAsync(cancellationToken);
        var expected = registry.Ranks.Where(r => r.SportId == season.SportId).ToArray();
        if (ranks.Count != expected.Length || ranks.Any(r => !expected.Contains(new(r.Id, r.UserId, r.SportId)))) return false;
        foreach (var user in ranks)
            if (!registry.Users.TryGetValue(user.UserId, out var username) ||
                !await context.Users.AnyAsync(u => u.Id == user.UserId && u.Username == username, cancellationToken)) return false;
        return true;
    }
}
