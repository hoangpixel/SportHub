using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using SportHub.API.DTOs.Auth;
using SportHub.API.DTOs.Sport;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

// EF InMemory for business contracts; the recording double below proves rollback orchestration only.
public sealed class RankInitializationTests : IDisposable
{
    private readonly DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    private readonly AppDbContext db;
    public RankInitializationTests() => db = new(options);
    private RankInitializationService Initializer => new(db, TimeProvider.System);
    private readonly PasswordHasher<User> passwords = new();
    public void Dispose() => db.Dispose();
    private async Task<User> Player(string role = "USER", UserStatus status = UserStatus.Active)
    {
        var r = await db.Roles.SingleOrDefaultAsync(r => r.Name == role) ?? new Role { Name = role };
        var u = new User { Username = Guid.NewGuid().ToString("N"), Email = Guid.NewGuid()+"@example.invalid", Status = status };
        u.UserRoles.Add(new UserRole { User = u, Role = r }); db.Users.Add(u); await db.SaveChangesAsync(); return u;
    }
    private async Task<Sport> Sport(string status = "ACTIVE")
    {
        var sport = new Sport { Name = Guid.NewGuid().ToString("N"), Status = status }; db.Sports.Add(sport); await db.SaveChangesAsync(); return sport;
    }

    [Fact] public async Task SixOfficialSportsCreate126RanksForTwentyUsersAndOwnerWithoutAdministrativeRanks()
    {
        var roles = new[] { "USER", "OWNER", "STAFF", "ADMIN" }.Select(n => new Role { Name=n }).ToArray();
        db.Roles.AddRange(roles); await db.SaveChangesAsync();
        var accounts = DevelopmentSeeder.BuildMissingDemoAccounts([],roles.ToDictionary(r=>r.Name,r=>r.Id),
            _=>"FixturePassword123!",passwords,DateTime.UtcNow);
        db.Users.AddRange(accounts); await db.SaveChangesAsync();
        var sports = new SportService(new SportRepository(db));
        foreach(var name in new[]{"Football","Basketball","Volleyball","Badminton","Tennis","Pickleball"})
        {
            var created = await sports.CreateAsync(new CreateSportRequest { Name = name });
            Assert.Equal(new SportRankInitializationResponse(21, 0, false), created.RankInitialization);
            Assert.Null((await sports.GetByIdAsync(created.Id))!.RankInitialization);
        }
        Assert.Equal(6,await db.Sports.CountAsync(s=>s.Status=="ACTIVE"));
        Assert.Equal(126,await db.UserSportRanks.CountAsync());
        Assert.All(await db.UserSportRanks.ToArrayAsync(),r=>{
            Assert.Equal(0,r.RatingPoints);Assert.Equal(RankTier.IRON,r.RankTier);
            Assert.Equal((0,0,0,0),(r.RankedMatches,r.Wins,r.Losses,r.Draws));
        });
        var adminIds=accounts.Where(u=>u.Username is "admin01" or "staff01").Select(u=>u.Id).ToArray();
        Assert.False(await db.UserSportRanks.AnyAsync(r=>adminIds.Contains(r.UserId)));
        Assert.Empty(await db.UserSeasonEnrollments.ToArrayAsync());
    }

    [Theory]
    [InlineData("USER",true)][InlineData("OWNER",true)][InlineData("ADMIN",false)][InlineData("STAFF",false)]
    public void RolePolicyIsExplicitAndInactiveNeverEligible(string role,bool eligible)
    {
        Assert.Equal(eligible,RankInitializationService.IsPlayer(UserStatus.Active,[role]));
        Assert.False(RankInitializationService.IsPlayer((UserStatus)999,[role]));
        Assert.True(RankInitializationService.IsPlayer(UserStatus.Active,["ADMIN","USER"]));
    }

    [Fact] public async Task RegisterUsesSharedCreationAndNoSeasonIsRequired()
    {
        await Sport();db.Roles.Add(new Role{Name="USER"});await db.SaveChangesAsync();
        var auth = new AuthService(new UserRepository(db),new RoleRepository(db),passwords,
            new JwtHelper(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()));
        var result=await auth.RegisterAsync(new RegisterRequest{Username="newplayer",Email="newplayer@example.invalid",Password="FixturePassword123!",FullName="Fixture"});
        var rank=await db.UserSportRanks.SingleAsync();Assert.Equal(result.Id,rank.UserId);Assert.Equal(0,rank.RatingPoints);
        Assert.Empty(await db.UserSeasonEnrollments.ToArrayAsync());
    }

    [Fact] public async Task AccountWithoutActiveSportsSucceedsAndActivationCatchesUpOnlyMissingPairs()
    {
        var user = await Player();
        var sports = new SportService(new SportRepository(db));
        var sport = await sports.CreateAsync(new CreateSportRequest { Name = "New sport", Status = "INACTIVE" });
        Assert.Empty(await db.UserSportRanks.ToArrayAsync());
        Assert.Equal(0,(await Initializer.CatchUpAsync()).Created);

        var activated = await sports.UpdateAsync(sport.Id, new UpdateSportRequest { Name = sport.Name, Status = "ACTIVE" });
        Assert.Equal(new SportRankInitializationResponse(1, 0, false), activated!.RankInitialization);
        Assert.Equal(user.Id,(await db.UserSportRanks.SingleAsync()).UserId);
        Assert.Equal(0,(await Initializer.CatchUpAsync()).Created);
    }

    [Fact] public async Task InactiveAndPureAdministrativeUsersAreExcludedByTheDatabaseQuery()
    {
        await Sport();await Player("ADMIN");await Player("STAFF");await Player("USER",(UserStatus)999);
        Assert.Equal(0,(await Initializer.CatchUpAsync()).Created);Assert.Empty(await db.UserSportRanks.ToArrayAsync());
    }

    [Fact] public async Task GuardedLegacyDemoKeepsItsOwnRankJournalOwnership()
    {
        await Player();
        await new SportService(new SportRepository(db,initializeRanks:false)).CreateAsync(new CreateSportRequest{Name="Football"});
        Assert.Empty(await db.UserSportRanks.ToArrayAsync());
        Assert.Equal(1,(await Initializer.CatchUpAsync()).Created);
    }

    [Fact] public async Task CatchUpPreservesExistingEloCountersAndOnlyAddsMissingSport()
    {
        var user=await Player();var a=await Sport();var b=await Sport();
        db.UserSportRanks.Add(new(user.Id,a.Id){RatingPoints=616,RankTier=RankTier.DIAMOND,RankedMatches=31,Wins=21,Losses=10});await db.SaveChangesAsync();
        var result=await Initializer.CatchUpAsync(user.Id);Assert.Equal(1,result.Created);Assert.Equal(1,result.AlreadyPresent);
        var old=await db.UserSportRanks.SingleAsync(r=>r.SportId==a.Id);Assert.Equal((616,31,21,10),(old.RatingPoints,old.RankedMatches,old.Wins,old.Losses));
        Assert.Equal(0,(await Initializer.CatchUpAsync()).Created);Assert.Equal(2,await db.UserSportRanks.CountAsync());
    }

    [Fact] public async Task SimultaneousOfflineCatchUpCannotInsertDuplicatePairs()
    {
        await Player();await Sport();
        // Separate contexts share an InMemory store. This is not a MySQL lock test.
        await using var other=new AppDbContext(options);
        var results=await Task.WhenAll(Initializer.CatchUpAsync(),new RankInitializationService(other,TimeProvider.System).CatchUpAsync());
        Assert.Equal(1,results.Sum(r=>r.Created));Assert.Single(await db.UserSportRanks.ToArrayAsync());
    }

    private async Task<RankSeason> Season(string state, int sport)
    {
        var now=DateTime.UtcNow;var expired=state is "EXPIRED" or "CLOSING" or "CLOSED" or "VOIDED";
        var s=new RankSeason(sport,1,"Fixture",now.AddDays(-2),expired?now.AddDays(-1):now.AddDays(1),now.AddDays(-3));
        if(state!="UPCOMING")s.ActivateWithEnrollments(now.AddDays(-2));
        if(state is "CLOSING" or "CLOSED" or "VOIDED")s.TransitionTo(RankSeasonStatus.CLOSING,now.AddHours(-1));
        if(state=="CLOSED")s.TransitionTo(RankSeasonStatus.CLOSED,now);
        if(state=="VOIDED")s.TransitionTo(RankSeasonStatus.VOIDED,now);
        db.RankSeasons.Add(s);await db.SaveChangesAsync();return s;
    }

    [Theory]
    [InlineData("UPCOMING")][InlineData("EXPIRED")][InlineData("CLOSING")][InlineData("CLOSED")][InlineData("VOIDED")]
    public async Task UnavailableSeasonDefersRankWithoutBlockingNewAccount(string state)
    {
        var sport=await Sport();await Season(state,sport.Id);db.Roles.Add(new Role{Name="USER"});await db.SaveChangesAsync();
        var auth=new AuthService(new UserRepository(db),new RoleRepository(db),passwords,new JwtHelper(new ConfigurationBuilder().Build()));
        var user=await auth.RegisterAsync(new RegisterRequest{Username="newplayer",Email="newplayer@example.invalid",Password="FixturePassword123!",FullName="Fixture"});
        Assert.True(await db.Users.AnyAsync(u=>u.Id==user.Id));Assert.Empty(await db.UserSportRanks.ToArrayAsync());
        Assert.Equal(new[]{sport.Id},(await Initializer.CatchUpAsync()).DeferredSportIds);
        Assert.Empty(await db.UserSeasonEnrollments.ToArrayAsync());
    }

    [Fact] public async Task ActiveSeasonCreatesExactlyOneNewRankEnrollmentAndNeverAdoptsAnExistingRank()
    {
        var sport=await Sport();var user=await Player();var season=await Season("ACTIVE",sport.Id);
        Assert.Equal(1,(await Initializer.CatchUpAsync()).Created);
        var enrollment=await db.UserSeasonEnrollments.SingleAsync();Assert.Equal(SeasonEnrollmentSource.NEW_RANK,enrollment.EnrollmentSource);
        Assert.Equal(season.Id,enrollment.SeasonId);Assert.Equal(user.Id,enrollment.UserId);
        Assert.Equal(0,(await Initializer.CatchUpAsync()).Created);Assert.Single(await db.UserSeasonEnrollments.ToArrayAsync());
        db.UserSeasonEnrollments.Remove(enrollment);await db.SaveChangesAsync();
        Assert.Equal(0,(await Initializer.CatchUpAsync()).Created);Assert.Empty(await db.UserSeasonEnrollments.ToArrayAsync());
    }

    [Fact] public async Task MissingActiveProofDefersWithoutInventingAnEnrollment()
    {
        var sport=await Sport();await Player();var season=await Season("ACTIVE",sport.Id);
        db.Entry(season).Property(s=>s.EnrollmentActivatedAt).CurrentValue=null;await db.SaveChangesAsync();
        Assert.Equal(0,(await Initializer.CatchUpAsync()).Created);Assert.Empty(await db.UserSeasonEnrollments.ToArrayAsync());
    }

    [Fact] public async Task RelationalBarrierFailureRollsBackWithoutSaveOrRetry_RecordingOnly()
    {
        using var connection=new SupportRecordingConnection();using var recording=new SupportRecordingDb(connection);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>new RankInitializationService(recording,TimeProvider.System).CatchUpAsync());
        Assert.Single(connection.Transactions);Assert.Contains("ROLLBACK",connection.Log);
        Assert.DoesNotContain("COMMIT",connection.Log);Assert.Equal(0,recording.Saves);
    }

    [Theory]
    [InlineData(true)][InlineData(false)]
    public async Task RelationalBarrierFailureCannotSaveEitherCreationGraph_RecordingOnly(bool userGraph)
    {
        using var connection=new SupportRecordingConnection();using var recording=new SupportRecordingDb(connection);
        if(userGraph)recording.Users.Add(new User{Username="fixture",Email="fixture@example.invalid"});
        else recording.Sports.Add(new Sport{Name="Fixture",Status="ACTIVE"});
        await Assert.ThrowsAsync<InvalidOperationException>(()=>userGraph
            ? new UserRepository(recording).SaveChangesAsync() : new SportRepository(recording).SaveChangesAsync());
        Assert.Single(connection.Transactions);Assert.Contains("ROLLBACK",connection.Log);
        Assert.DoesNotContain("COMMIT",connection.Log);Assert.Equal(0,recording.Saves);Assert.Empty(recording.ChangeTracker.Entries());
    }

    private sealed class Actor:ICurrentUserService{public int UserId=>99;}
    [Fact] public async Task CatchUpRequiresCurrentPersistedAdministrativePermission()
    {
        Assert.Equal(Permissions.ManageRankSeasons,typeof(RankInitializationController).GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        var response=await new RankInitializationController(db,Initializer,new Actor()).InitializeMissing(null,null,default);
        Assert.IsType<ForbidResult>(response);Assert.Empty(await db.UserSportRanks.ToArrayAsync());
    }
}
