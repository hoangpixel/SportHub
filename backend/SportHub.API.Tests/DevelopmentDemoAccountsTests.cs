using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class DevelopmentDemoAccountsTests
{
    private const string SharedDemoPassword = "12345678"; // explicitly public, Development fixture only
    private static readonly DateTime Now = new(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc);
    private static readonly PasswordHasher<User> Hasher = new();
    private static readonly Dictionary<string,int> Roles = new() { ["USER"]=1, ["ADMIN"]=2, ["OWNER"]=3, ["STAFF"]=4 };
    private static IReadOnlyList<User> Build(IReadOnlyCollection<User> existing) =>
        DevelopmentSeeder.BuildMissingDemoAccounts(existing, Roles, _=>SharedDemoPassword, Hasher, Now);

    [Fact]
    public async Task Creates23HashedAccountsWithExactRolesAndNoSeasonGrantsOrBusinessData()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        await PermissionSeeder.SeedAsync(db, await RoleSeeder.SeedAsync(db));
        var ids = await db.Roles.ToDictionaryAsync(r=>r.Name,r=>r.Id);
        var before = await db.RolePermissions.CountAsync();
        var users = DevelopmentSeeder.BuildMissingDemoAccounts([],ids,_=>SharedDemoPassword,Hasher,Now);
        Assert.Equal(23,users.Count);
        db.Users.AddRange(users);await db.SaveChangesAsync();
        foreach (var spec in DevelopmentSeeder.AllAccounts)
        {
            var user=users.Single(u=>u.Username==spec.Username);
            Assert.NotEqual(SharedDemoPassword,user.PasswordHash);
            Assert.NotNull(user.PasswordHash);
            Assert.Equal(PasswordVerificationResult.Success,Hasher.VerifyHashedPassword(user,user.PasswordHash,SharedDemoPassword));
            Assert.Equal(ids[spec.Role],Assert.Single(user.UserRoles).RoleId);
            Assert.Equal(user.Id,user.Profile!.UserId);
        }
        Assert.Equal(20,DevelopmentSeeder.Accounts.Count);
        Assert.Equal(44,await db.Permissions.CountAsync());Assert.Equal(before,await db.RolePermissions.CountAsync());
        Assert.DoesNotContain(await db.RolePermissions.Where(r=>r.Role.Name!="ADMIN").Select(r=>r.Permission.Name).ToListAsync(),
            p=>p is Permissions.ManageRankSeasons or Permissions.FinalizeRankSeasons);
        Assert.Empty(db.UserSportRanks);Assert.Empty(db.RankSeasons);Assert.Empty(db.UserSeasonRankResults);
        Assert.Empty(DevelopmentSeeder.BuildMissingDemoAccounts(users,ids,_=>throw new Exception("Existing credential lookup"),Hasher,Now));
    }

    [Fact]
    public void ExistingPrivilegedNameIsNeverPromotedResetReactivatedOrReprofiled()
    {
        var old=new User {Id=77,Username="ADMIN01",Email="existing@example.test",PasswordHash="unchanged",Status=UserStatus.Banned,
            UserRoles=[new UserRole{RoleId=Roles["USER"],UserId=77}]};
        var created=DevelopmentSeeder.BuildMissingDemoAccounts([old],Roles,name=>name=="admin01"?throw new Exception("Must preserve existing") : SharedDemoPassword,Hasher,Now);
        Assert.Equal(22,created.Count);Assert.DoesNotContain(created,u=>u.Username=="admin01");
        Assert.Equal("unchanged",old.PasswordHash);Assert.Equal(UserStatus.Banned,old.Status);
        Assert.Equal(Roles["USER"],Assert.Single(old.UserRoles).RoleId);Assert.Null(old.Profile);Assert.Equal(77,old.Id);
        Assert.Equal("existing@example.test",old.Email);
    }

    [Fact]
    public void TwentyExistingUsersArePreservedWhileOnlyThreeMissingRoleAccountsAreBuilt()
    {
        var existing=Build([]).Where(u=>u.Username.StartsWith("user",StringComparison.Ordinal)).ToArray();
        for(var i=0;i<existing.Length;i++)existing[i].Id=100+i;
        var before=existing.Select(u=>(u.Id,u.Username,u.PasswordHash,u.Status,u.Profile,u.UserRoles.Single().RoleId)).ToArray();
        var lookups=new List<string>();
        var created=DevelopmentSeeder.BuildMissingDemoAccounts(existing,Roles,name=>{lookups.Add(name);return SharedDemoPassword;},Hasher,Now);
        Assert.Equal(3,created.Count);Assert.Equal(new[]{"admin01","owner01","staff01"},lookups);
        Assert.Equal(before,existing.Select(u=>(u.Id,u.Username,u.PasswordHash,u.Status,u.Profile,u.UserRoles.Single().RoleId)).ToArray());
    }

    [Fact]
    public void MissingPasswordCollisionAndMissingRolesFailWithoutChangingExisting()
    {
        Assert.Throws<InvalidOperationException>(()=>DevelopmentSeeder.BuildMissingDemoAccounts([],Roles,_=>null,Hasher,Now));
        Assert.Throws<InvalidOperationException>(()=>Build([new User{Username="unrelated",Email="ADMIN01@example.com"}]));
        Assert.Throws<InvalidOperationException>(()=>Build([new User{Username="ADMIN01"},new User{Username="admin01"}]));
        Assert.Throws<ArgumentException>(()=>DevelopmentSeeder.BuildMissingDemoAccounts([],new Dictionary<string,int>(),_=>SharedDemoPassword,Hasher,Now));
        // Original 20-USER workflow retains its minimum length; no weakening of legacy/manual admission.
        Assert.Throws<InvalidOperationException>(()=>DevelopmentSeeder.BuildMissingUsers([],1,_=>SharedDemoPassword,Hasher,Now));
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void NonDevelopmentAlwaysRefused(string environment) =>
        Assert.Throws<InvalidOperationException>(()=>DevelopmentDemoAccountsCommand.Validate(Config(),new Env(environment),[DevelopmentDemoAccountsCommand.Flag]));

    [Theory]
    [InlineData("DemoAccounts:Enabled","false")]
    [InlineData("DemoAccounts:OwnerApproval","")]
    [InlineData("DemoAccounts:ApprovalReference","")]
    [InlineData("DemoAccounts:SharedPassword","")]
    [InlineData("DemoAccounts:SharedPassword","short")]
    [InlineData("DemoAccounts:Database","sporthub_manual_test")]
    [InlineData("RankSeasons:Finalization:Mode","ControlledManualSandbox")]
    [InlineData("RankSeasons:LifecycleScheduler:Enabled","true")]
    [InlineData("DemoSeed2026:Enabled","true")]
    [InlineData("DemoSeed2026:AutoSeedOnStartup","true")]
    public void MissingOptInOrUnsafeModesRefused(string key,string value) =>
        Assert.Throws<InvalidOperationException>(()=>DevelopmentDemoAccountsCommand.Validate(Config(key,value),new Env("Development"),[DevelopmentDemoAccountsCommand.Flag]));

    [Theory]
    [InlineData("sporthub")]
    [InlineData("sporthub_manual_test")]
    [InlineData("sporthub_rs_e2e")]
    [InlineData("sporthub_rs_e2e_phase143b")]
    public void EveryProtectedDatabaseRefusedBeforeConnection(string database) =>
        Assert.Throws<InvalidOperationException>(()=>DevelopmentDemoAccountsCommand.Validate(Config("ConnectionStrings:DefaultConnection",Connection(database)),new Env("Development"),[DevelopmentDemoAccountsCommand.Flag]));

    [Fact]
    public void ExplicitAccountsCommandAndSafeTargetRequiredWithoutFallback()
    {
        DevelopmentDemoAccountsCommand.Validate(Config(),new Env("Development"),[DevelopmentDemoAccountsCommand.Flag]);
        Assert.Throws<InvalidOperationException>(()=>DevelopmentDemoAccountsCommand.Validate(Config(),new Env("Development"),[]));
        Assert.Throws<InvalidOperationException>(()=>DevelopmentDemoAccountsCommand.Validate(Config(),new Env("Development"),[DevelopmentDemoAccountsCommand.Flag,DevelopmentDemo2026Command.Flag]));
        foreach(var connection in new[]{Connection(user:"root"),Connection(host:"127.0.0.1"),Connection()+"Pooling=true;",Connection()+"AllowLoadLocalInfile=true;"})
            Assert.Throws<InvalidOperationException>(()=>DevelopmentDemoAccountsCommand.Validate(Config("ConnectionStrings:DefaultConnection",connection),new Env("Development"),[DevelopmentDemoAccountsCommand.Flag]));
    }

    [Fact]
    public void ExistingRoleSeasonGrantsRefuseNewAccountsRatherThanRewritingPolicy()
    {
        DevelopmentDemoAccountsCommand.RequireSafeDemoGrants([Permissions.ViewUsers,Permissions.ManageRolePermissions]);
        foreach(var permission in new[]{Permissions.ManageRankSeasons,Permissions.FinalizeRankSeasons})
            Assert.Throws<InvalidOperationException>(()=>DevelopmentDemoAccountsCommand.RequireSafeDemoGrants([permission]));
    }

    [Fact]
    public void JournalRejectsUnknownLegacyPendingAndWrongScopeWithoutReplay()
    {
        var dir=Path.Combine(Path.GetTempPath(),"sporthub-demo-accounts-test-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
        var path=Path.Combine(dir,"registry.json");
        try
        {
            var journal=CompleteJournal();journal.FilePath=path;journal.Save();
            Assert.Equal(23,DevelopmentDemoAccountsCommand.LoadPrior(path)!.Accounts.Count);
            foreach(var state in new[]{"UNKNOWN_REQUIRES_OWNER_RECONCILIATION","IN_PROGRESS"})
            {
                journal.State=state;journal.Save();var before=File.ReadAllBytes(path);
                Assert.Throws<InvalidOperationException>(()=>DevelopmentDemoAccountsCommand.LoadPrior(path));Assert.Equal(before,File.ReadAllBytes(path));
            }
            journal=CompleteJournal();journal.FilePath=path;journal.Format=DemoSeedJournal.Version;journal.Save();
            Assert.Throws<InvalidOperationException>(()=>DevelopmentDemoAccountsCommand.LoadPrior(path));
            journal=CompleteJournal();journal.Database="sporthub_manual_test";Assert.Throws<InvalidOperationException>(journal.ValidateComplete);
            File.WriteAllText(path+".pending","synthetic pending");
            Assert.Throws<InvalidOperationException>(()=>DevelopmentDemoAccountsCommand.LoadPrior(path));
            var pendingAttempt=CompleteJournal();pendingAttempt.FilePath=path;
            Assert.Throws<IOException>(pendingAttempt.Save);
        }
        finally { File.Delete(path+".pending");File.Delete(path);Directory.Delete(dir); }
    }

    private static DemoAccountsJournal CompleteJournal() => new()
    {
        State="COMPLETE", Accounts=DevelopmentSeeder.AllAccounts.Select((a,i)=>new DemoAccountIdentity(a.Username,i+1,true,100+i,200+i,Roles[a.Role])).ToList()
    };
    private static string Connection(string database=DevelopmentDemoAccountsCommand.Database,string user=DevelopmentDemo2026Command.DatabaseUser,string host="localhost") =>
        $"Server={host};Port=3306;Database={database};User ID={user};Password=offline-fixture-only;Pooling=false;AllowLoadLocalInfile=false;";
    private static IConfiguration Config(string? key=null,string? value=null)
    {
        var values=new Dictionary<string,string?>
        {
            ["ConnectionStrings:DefaultConnection"]=Connection(),["DemoAccounts:Enabled"]="true",
            ["DemoAccounts:Database"]=DevelopmentDemoAccountsCommand.Database,["DemoAccounts:OwnerApproval"]=DevelopmentDemoAccountsCommand.Approval,
            ["DemoAccounts:ApprovalReference"]="offline-fixture-approval",["DemoAccounts:SharedPassword"]=SharedDemoPassword,
            ["DemoAccounts:JournalDirectory"]=Path.Combine(Path.GetTempPath(),"never-created-demo-accounts-fixture")
        };
        if(key!=null)values[key]=value;return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
    private sealed class Env(string name):IHostEnvironment
    {
        public string EnvironmentName {get;set;}=name;public string ApplicationName {get;set;}="OfflineTests";
        public string ContentRootPath {get;set;}=Path.GetTempPath();public IFileProvider ContentRootFileProvider {get;set;}=new NullFileProvider();
    }
}
