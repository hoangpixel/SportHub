using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

public sealed class DevelopmentDemo2026Tests
{
    private static string Password() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(24));
    private static readonly DateTime Now = new(2026, 11, 18, 0, 0, 0, DateTimeKind.Utc);
    private static readonly PasswordHasher<User> Hasher = new();

    [Fact]
    public void TwentyAccountsHaveUniqueIdentitiesHashedCredentialsAndOnlyUserRole()
    {
        var secret = Password();
        var users = DevelopmentSeeder.BuildMissingUsers([], 7, _ => secret, Hasher, Now);
        Assert.Equal(20, users.Count);
        Assert.Equal(Enumerable.Range(1, 20).Select(n => $"user{n:00}"), users.Select(u => u.Username));
        Assert.Equal(20, users.Select(u => u.Email).Distinct().Count());
        foreach (var user in users)
        {
            Assert.NotEqual(secret, user.PasswordHash);
            Assert.NotNull(user.PasswordHash);
            Assert.Equal(PasswordVerificationResult.Success, Hasher.VerifyHashedPassword(user, user.PasswordHash, secret));
            Assert.Equal(7, Assert.Single(user.UserRoles).RoleId);
            Assert.False(string.IsNullOrWhiteSpace(user.Profile!.FullName));
            Assert.Equal(UserStatus.Active, user.Status);
        }
        Assert.Empty(DevelopmentSeeder.BuildMissingUsers(users, 7, _ => throw new Exception("Must not request existing credentials"), Hasher, Now));
    }

    [Fact]
    public void ExistingUser01IsPreservedWithoutRepairOrPasswordLookup()
    {
        var old = new User { Id = 42, Username = "USER01", Email = "existing@example.com", PasswordHash = "untouched", Status = UserStatus.Banned };
        var secret = Password();
        var users = DevelopmentSeeder.BuildMissingUsers([old], 7,
            name => name == "user01" ? throw new Exception("Existing credentials must not be requested") : secret, Hasher, Now);
        Assert.Equal(19, users.Count);
        Assert.DoesNotContain(users, u => u.Username == "user01");
        Assert.Equal("untouched", old.PasswordHash);
        Assert.Equal(UserStatus.Banned, old.Status);
        Assert.Null(old.Profile);
        Assert.Empty(old.UserRoles);
    }

    [Fact]
    public void EmailCollisionAndMissingSecretFailBeforePersistingAnything()
    {
        Assert.Throws<InvalidOperationException>(() => DevelopmentSeeder.BuildMissingUsers(
            [new User { Username = "someone", Email = "USER01@example.com" }], 1, _ => Password(), Hasher, Now));
        Assert.Throws<InvalidOperationException>(() => DevelopmentSeeder.BuildMissingUsers([], 1, _ => null, Hasher, Now));
    }

    [Fact]
    public async Task CreatedGraphPersistsProfileAndRoleForeignKeysAndRegistrationUsesExistingService()
    {
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var role = new Role { Name = "USER" };
        var sport = new Sport { Name = "Football", Status = "ACTIVE" };
        context.AddRange(role, sport);
        await context.SaveChangesAsync();
        var secret = Password();
        var users = DevelopmentSeeder.BuildMissingUsers([], role.Id, _ => secret, Hasher, Now);
        context.Users.AddRange(users);
        await context.SaveChangesAsync();
        var service = new UserSportRankService(new UserSportRankRepository(context));
        foreach (var user in users)
        {
            Assert.Equal(user.Id, user.Profile!.UserId);
            Assert.Equal(user.Id, Assert.Single(user.UserRoles).UserId);
            Assert.True(await service.CreateUserSportRankAsync(user.Id, sport.Id));
            Assert.False(await service.CreateUserSportRankAsync(user.Id, sport.Id));
        }
        Assert.Equal(20, await context.UserProfiles.CountAsync());
        Assert.Equal(20, await context.UserRoles.CountAsync());
        Assert.Equal(20, await context.UserSportRanks.CountAsync());
        Assert.All(await context.UserSportRanks.ToListAsync(), r => Assert.Equal((0, RankTier.IRON, 0), (r.RatingPoints, r.RankTier, r.RankedMatches)));
        Assert.Empty(context.UserSeasonRankResults);
        Assert.Empty(context.RankSeasonFinalizationAudits);
    }

    [Fact]
    public void CurrentSeasonCanActivateNowAndDoesNotFakeActivationOrClosedState()
    {
        var clock = new FixedClock(Now);
        var plan = RankSeasonsDemo2026Seeder.Plan(clock);
        var season = new RankSeason(1, plan.Number, plan.Name, plan.StartAt, plan.EndAt, Now);
        RankSeasonRules.ValidateNewSeason(season, []);
        RankSeasonsDemo2026Seeder.RequireActivationWindow(plan, clock);
        Assert.Equal(1, plan.Number);
        Assert.Equal(Now.AddMinutes(-5), plan.StartAt);
        Assert.Equal(Now.AddHours(2), plan.EndAt);
        Assert.Equal(RankSeasonStatus.UPCOMING, season.Status);
        Assert.Null(season.ClosedAt);
        Assert.Null(season.EnrollmentActivatedAt);
    }

    private sealed class FixedClock(DateTime time) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(time);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(1440)]
    public void DurationIsBoundedAndExpiryDoesNotSilentlyExtendPlan(int minutes)
    {
        var plan = RankSeasonsDemo2026Seeder.Plan(new FixedClock(Now), minutes);
        Assert.Equal(Now.AddMinutes(minutes), plan.EndAt);
        Assert.Throws<InvalidOperationException>(() => RankSeasonsDemo2026Seeder.RequireActivationWindow(plan, new FixedClock(plan.EndAt)));
        Assert.Throws<InvalidOperationException>(() => RankSeasonsDemo2026Seeder.RequireActivationWindow(plan, new FixedClock(plan.StartAt.AddTicks(-1))));
        Assert.Equal(Now.AddMinutes(minutes), plan.EndAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(14)]
    [InlineData(1441)]
    public void InvalidDurationIsRejected(int minutes) => Assert.Throws<ArgumentOutOfRangeException>(() =>
        RankSeasonsDemo2026Seeder.Plan(new FixedClock(Now), minutes));

    [Theory]
    [InlineData(EloOutcome.TeamAWin)]
    [InlineData(EloOutcome.TeamBWin)]
    [InlineData(EloOutcome.Draw)]
    public async Task TeamOutcomeUsesExistingEloServiceWithoutFabricatedDeltas(EloOutcome outcome)
    {
        // Calculation regression only, NOT fabricated persisted match evidence.
        var elo = new EloRatingService();
        var policy = new TeamEloPolicyV1(elo);
        var players = new[] { new MatchRatingPlayer(1, 11, 0, RankTier.IRON), new MatchRatingPlayer(2, 11, 0, RankTier.IRON),
            new MatchRatingPlayer(3, 12, 0, RankTier.IRON), new MatchRatingPlayer(4, 12, 0, RankTier.IRON) };
        var expected = elo.Calculate(0, 0, outcome);
        var deltas = await policy.CalculateAsync(new(1, 1, 11, 12, outcome == EloOutcome.TeamBWin ? 12 : 11, players, outcome));
        Assert.Equal(expected.DeltaA, deltas![1]); Assert.Equal(expected.DeltaA, deltas[2]);
        Assert.Equal(expected.DeltaB, deltas[3]); Assert.Equal(expected.DeltaB, deltas[4]);
        Assert.Equal(TeamEloPolicyV1.Identity, policy.PolicyId);
    }

    private static Dictionary<string, string?> Config() => new()
    {
        ["DemoSeed2026:Enabled"] = "true", ["DemoSeed2026:OwnerApproval"] = DevelopmentDemo2026Command.Approval,
        ["DemoSeed2026:ApprovalReference"] = "OFFLINE_TEST_ONLY_NOT_LIVE_AUTHORIZATION",
        ["DemoSeed2026:ActorUserId"] = "1", ["DemoSeed2026:SportId"] = "1",
        ["DemoSeed2026:JournalDirectory"] = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "sporthub-offline-journal")),
        ["ConnectionStrings:DefaultConnection"] = $"Server=localhost;Port=3306;Database={DevelopmentDemo2026Command.Target};User ID={DevelopmentDemo2026Command.DatabaseUser};Password={Password()};Pooling=false;AllowLoadLocalInfile=false"
    };
    private sealed class EnvironmentStub(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "OfflineTests";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
    private static void Validate(Dictionary<string,string?> values, string environment = "Development", string[]? args = null) =>
        DevelopmentDemo2026Command.Validate(new ConfigurationBuilder().AddInMemoryCollection(values).Build(), new EnvironmentStub(environment), args ?? [DevelopmentDemo2026Command.Flag]);

    [Fact] public void ExactSandboxGuardAcceptsExplicitDevelopmentPlanWithoutConnecting() => Validate(Config());
    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void NonDevelopmentAlwaysRefused(string environment) => Assert.Throws<InvalidOperationException>(() => Validate(Config(), environment));
    [Fact] public void NoCommandFlagRefused() => Assert.Throws<InvalidOperationException>(() => Validate(Config(), args: []));
    [Fact]
    public void AutoSeedRequiresDedicatedDevelopmentTargetAndMatchingOwnerApproval()
    {
        var values = Config(); values["DemoSeed2026:AutoSeedOnStartup"] = "true";
        Assert.Throws<InvalidOperationException>(() => Validate(values)); // manual sandbox NEVER automatic
        values["DemoSeed2026:Database"] = DevelopmentDemo2026Command.DevelopmentTarget;
        values["ConnectionStrings:DefaultConnection"] = values["ConnectionStrings:DefaultConnection"]!
            .Replace("Database=sporthub_manual_test", "Database=sporthub_development");
        Assert.Throws<InvalidOperationException>(() => Validate(values)); // manual approval is not reusable
        values["DemoSeed2026:OwnerApproval"] = DevelopmentDemo2026Command.ApprovalFor("sporthub_development");
        values["DemoSeed2026:SportId"] = "0"; values["DemoSeed2026:CreateFootball"] = "true";
        Validate(values);
    }

    [Fact]
    public void UnknownRegistryIsReadOnlyAndRejectedBeforeConnection()
    {
        var path = Path.GetTempFileName();
        try
        {
            const string evidence = "{\"State\":\"UNKNOWN_REQUIRES_OWNER_RECONCILIATION\"}";
            File.WriteAllText(path, evidence);
            Assert.Throws<InvalidOperationException>(() => DevelopmentDemo2026Command.RejectUnreconciledRegistry(path));
            Assert.Equal(evidence, File.ReadAllText(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public async Task CompletedReplayVerifiesOwnedFootballWithoutCreatingMoreRecords()
    {
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var sport = new Sport { Name = "Football", Status = "ACTIVE" };
        var role = new Role { Name = "USER" };
        context.AddRange(sport, role); await context.SaveChangesAsync();
        var secret = Password();
        var users = DevelopmentSeeder.BuildMissingUsers([], role.Id, _ => secret, Hasher, Now);
        context.Users.AddRange(users); await context.SaveChangesAsync();
        var plan = RankSeasonsDemo2026Seeder.Plan(new FixedClock(Now));
        var season = new RankSeason(sport.Id, plan.Number, plan.Name, plan.StartAt, plan.EndAt, Now);
        context.RankSeasons.Add(season); await context.SaveChangesAsync();
        var audit = new RankSeasonLifecycleAudit(season, null, 0, "MANUAL", users[0].Id, Now);
        context.RankSeasonLifecycleAudits.Add(audit);
        context.UserSportRanks.AddRange(users.Select(u => new UserSportRank(u.Id, sport.Id)));
        await context.SaveChangesAsync();
        var journal = new DemoSeedJournal { Database = DevelopmentDemo2026Command.DevelopmentTarget,
            State = "COMPLETE", ActorUserId = users[0].Id, SportId = sport.Id, Season = plan };
        journal.Records.Add(new("Sports", sport.Id, true));
        foreach (var user in users)
        {
            journal.Records.Add(new("Users", user.Id, true));
            journal.Records.Add(new("UserProfiles", user.Profile!.Id, true));
            journal.Records.Add(new("UserRoles", user.UserRoles.Single().Id, true));
        }
        foreach (var rank in await context.UserSportRanks.ToListAsync()) journal.Records.Add(new("UserSportRanks", rank.Id, true));
        journal.Records.Add(new("RankSeasons", season.Id, true));
        journal.Records.Add(new("RankSeasonLifecycleAudits", audit.Id, true));
        journal.ValidateCompleteShape(); context.ChangeTracker.Clear();
        var verify = typeof(DevelopmentDemo2026Command).GetMethod("VerifyCompletedAsync",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        for (var attempt = 0; attempt < 2; attempt++)
            await (Task)verify.Invoke(null, [context, journal, CancellationToken.None])!;
        Assert.False(context.ChangeTracker.HasChanges());
        Assert.Equal(20, await context.Users.CountAsync());
        Assert.Equal(20, await context.UserSportRanks.CountAsync());
        Assert.Single(context.Sports); Assert.Single(context.RankSeasons); Assert.Single(context.RankSeasonLifecycleAudits);
    }
    [Fact]
    public async Task CommandWithoutOwnerApprovalExitsBeforeConnectionOrJournalAccess()
    {
        var values = Config(); values.Remove("DemoSeed2026:OwnerApproval");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        Assert.Equal(1, await DevelopmentDemo2026Command.RunAsync(configuration,
            new EnvironmentStub("Development"), [DevelopmentDemo2026Command.Flag]));
    }

    [Fact]
    public void CompleteRegistryRequiresEveryExactIdentityAndUnknownStateCannotReplay()
    {
        var journal = new DemoSeedJournal { State = "COMPLETE", ActorUserId = 3, SportId = 2,
            Season = RankSeasonsDemo2026Seeder.Plan(new FixedClock(Now)) };
        for (var i = 1; i <= 20; i++)
        {
            journal.Records.Add(new("Users", i, false));
            journal.Records.Add(new("UserSportRanks", i + 20, true));
        }
        journal.Records.Add(new("RankSeasons", 41, true));
        journal.Records.Add(new("RankSeasonLifecycleAudits", 51, true));
        journal.ValidateCompleteShape();
        var serialized = System.Text.Json.JsonSerializer.Serialize(journal);
        var restored = System.Text.Json.JsonSerializer.Deserialize<DemoSeedJournal>(serialized)!;
        restored.ValidateCompleteShape();
        Assert.Equal(journal.Season, restored.Season);
        restored.Format = "SPORTHUB_MANUAL_DEMO_2026_V1";
        Assert.Throws<InvalidOperationException>(() => restored.ValidateCompleteShape());
        journal.Records.Add(journal.Records[0]);
        Assert.Throws<InvalidOperationException>(() => journal.ValidateCompleteShape());
        journal.Records.RemoveAt(journal.Records.Count - 1);
        journal.State = "UNKNOWN_REQUIRES_OWNER_RECONCILIATION";
        Assert.Throws<InvalidOperationException>(() => journal.ValidateCompleteShape());
    }
    [Theory]
    [InlineData("DemoSeed2026:Enabled", "false")]
    [InlineData("DemoSeed2026:OwnerApproval", "")]
    [InlineData("DemoSeed2026:ApprovalReference", "")]
    [InlineData("DemoSeed2026:ActorUserId", "0")]
    [InlineData("DemoSeed2026:JournalDirectory", "relative/path")]
    [InlineData("DemoSeed2026:SeasonDurationMinutes", "14")]
    [InlineData("DemoSeed2026:SeasonDurationMinutes", "1441")]
    [InlineData("RankSeasons:Finalization:Mode", "ControlledE2E")]
    [InlineData("RankSeasons:LifecycleScheduler:Enabled", "true")]
    public void MissingApprovalOrUnsafeOptionsRefused(string key, string value)
    {
        var values = Config(); values[key] = value;
        Assert.Throws<InvalidOperationException>(() => Validate(values));
    }
    [Theory]
    [InlineData("sporthub", "localhost", "sporthub_manual_demo", false)]
    [InlineData("sporthub_rs_e2e", "localhost", "sporthub_manual_demo", false)]
    [InlineData("sporthub_rs_e2e_phase143b", "localhost", "sporthub_manual_demo", false)]
    [InlineData("sporthub_manual_test", "remote", "sporthub_manual_demo", false)]
    [InlineData("sporthub_manual_test", "localhost", "root", false)]
    [InlineData("sporthub_manual_test", "localhost", "sporthub_stagea_ro", false)]
    [InlineData("sporthub_manual_test", "localhost", "sporthub_manual_demo", true)]
    public void ProtectedTargetsAndUnsafeAccountsRefused(string database, string host, string user, bool pooling)
    {
        var connection = $"Server={host};Port=3306;Database={database};User ID={user};Password={Password()};Pooling={pooling}";
        Assert.Throws<InvalidOperationException>(() => DevelopmentDemo2026Command.RequireConnection(connection));
    }

    [Fact]
    public void JournalWritesExactIdsAndNeverSilentlyOverwritesPendingPersistence()
    {
        var directory = Path.Combine(Path.GetTempPath(), "sporthub-demo-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            using var authority = DemoSeedJournal.Acquire(directory);
            Assert.Throws<IOException>(() => DemoSeedJournal.Acquire(directory));
            var journal = new DemoSeedJournal { FilePath = Path.Combine(directory, "registry.json"), ActorUserId = 1, SportId = 2 };
            journal.Records.Add(new("Users", 123, true));
            journal.Save();
            var text = File.ReadAllText(journal.FilePath);
            Assert.Contains("IN_PROGRESS", text); Assert.Contains("123", text);
            Assert.DoesNotContain("Password", text);
            File.WriteAllText(journal.FilePath + ".pending", "uncertain-write");
            Assert.Throws<IOException>(() => journal.Save());
            Assert.Equal(text, File.ReadAllText(journal.FilePath));
            Assert.Throws<InvalidOperationException>(() => journal.ValidateCompleteShape());
        }
        finally
        {
            foreach (var name in new[] { "authority.lock", "registry.json", "registry.json.pending" })
                File.Delete(Path.Combine(directory, name));
            Directory.Delete(directory); // no recursive cleanup; only exact generated local test files
        }
    }
}
