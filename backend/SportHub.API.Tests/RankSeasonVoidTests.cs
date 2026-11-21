using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Migrations;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class RankSeasonVoidTests
{
    private static readonly DateTime Now=new(2026,11,16,0,0,0,DateTimeKind.Utc);
    private static AppDbContext Context()=>new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static RankSeason Closing(AppDbContext c,bool proof=true)
    {
        var s=new RankSeason(1,1,"Void fixture",Now.AddDays(-3),Now.AddDays(-1),Now.AddDays(-3));c.Entry(s).Property(s=>s.Id).CurrentValue=1;
        if(proof)s.ActivateWithEnrollments(Now.AddDays(-2));else s.TransitionTo(RankSeasonStatus.ACTIVE,Now.AddDays(-2));
        s.TransitionTo(RankSeasonStatus.CLOSING,Now.AddDays(-1));return s;
    }
    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    [InlineData("C")]
    public void VoidDecisionRetainsLifecycleHistoryAndOccupiedSlotIsReleased(string classification)
    {
        using var c=Context();var s=Closing(c);var audit=new RankSeasonVoidAudit(s,1,classification," justified empty season ",Now,new string('A',64));
        Assert.False(audit.Matches(s));s.TransitionTo(RankSeasonStatus.VOIDED,Now);
        Assert.True(audit.Matches(s));Assert.Equal("justified empty season",audit.Reason);Assert.Null(s.ClosedAt);Assert.Equal(Now,s.VoidedAt);
        Assert.False(RankSeasonRules.IsOccupying(s.Status));Assert.Equal(4,s.Version);
        foreach(var next in Enum.GetValues<RankSeasonStatus>())Assert.Throws<InvalidOperationException>(()=>s.TransitionTo(next,Now.AddDays(1)));
        Assert.Throws<InvalidOperationException>(()=>RankSeasonRules.ValidateNewSeason(new(1,1,"Reused",Now,Now.AddDays(2),Now),[s]));
        Assert.Throws<InvalidOperationException>(()=>RankSeasonRules.ValidateNewSeason(new(1,2,"Overlap",Now.AddDays(-2),Now,Now),[s]));
    }
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void VoidRequiresAnAuditableReason(string? reason)
    {using var c=Context();Assert.Throws<ArgumentException>(()=>new RankSeasonVoidAudit(Closing(c),1,"A",reason!,Now,new string('A',64)));}
    [Fact]
    public void VoidRejectsUnapprovedClassificationOversizeReasonAndInvalidFingerprint()
    {
        using var c=Context();var s=Closing(c);
        Assert.Throws<ArgumentException>(()=>new RankSeasonVoidAudit(s,1,"E","reason",Now,new string('A',64)));
        Assert.Throws<ArgumentException>(()=>new RankSeasonVoidAudit(s,1,"A",new string('x',501),Now,new string('A',64)));
        Assert.Throws<ArgumentException>(()=>new RankSeasonVoidAudit(s,1,"A","reason",Now,"not-a-hash"));
        Assert.Throws<ArgumentException>(()=>new RankSeasonVoidAudit(s,0,"A","reason",Now,new string('A',64)));
    }
    [Fact]
    public void VoidRequiresEndAtAndActivationProof()
    {
        using var c=Context();var s=Closing(c);
        Assert.Throws<InvalidOperationException>(()=>s.TransitionTo(RankSeasonStatus.VOIDED,s.EndAt.AddTicks(-1)));
        var missing=Closing(c,false);Assert.Throws<InvalidOperationException>(()=>missing.TransitionTo(RankSeasonStatus.VOIDED,Now));
        Assert.Equal(RankSeasonStatus.CLOSING,s.Status);Assert.Null(s.VoidedAt);
    }
    [Fact]
    public async Task AuditCannotBeUpdatedOrDeletedThroughEfSavePaths()
    {
        await using var c=Context();var audit=new RankSeasonVoidAudit(Closing(c),1,"A","original",Now,new string('A',64));c.RankSeasonVoidAudits.Add(audit);await c.SaveChangesAsync();
        c.Entry(audit).Property(a=>a.Reason).CurrentValue="rewrite";
        await Assert.ThrowsAsync<InvalidOperationException>(()=>c.SaveChangesAsync());
        c.ChangeTracker.Clear();c.RankSeasonVoidAudits.Attach(audit);c.RankSeasonVoidAudits.Remove(audit);
        Assert.Throws<InvalidOperationException>(()=>c.SaveChanges());
    }
    [Theory]
    [InlineData("OWNER")]
    [InlineData("ADMIN")]
    [InlineData("MANAGER")]
    public async Task RolesAndManageMatchesDoNotGrantVoidPermission(string role)
    {
        var services=new ServiceCollection();services.AddLogging();services.AddRankSeasonFinalization();using var provider=services.BuildServiceProvider();
        var policy=provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value.GetPolicy(Permissions.ManageRankSeasons)!;
        var auth=provider.GetRequiredService<IAuthorizationService>();var identity=new ClaimsIdentity([new(ClaimTypes.Role,role),new("permission",Permissions.ManageMatches)],"fixture");
        Assert.False((await auth.AuthorizeAsync(new ClaimsPrincipal(identity),null,policy)).Succeeded);
        identity.AddClaim(new("permission",Permissions.ManageRankSeasons));Assert.True((await auth.AuthorizeAsync(new ClaimsPrincipal(identity),null,policy)).Succeeded);
    }
    [Fact]
    public async Task PermissionCatalogDoesNotAutomaticallyGrantVoidToNewAdminRole()
    {
        await using var c=Context();var admin=new Role{Name="ADMIN"};c.Roles.Add(admin);await c.SaveChangesAsync();await PermissionSeeder.SeedAsync(c,[admin.Id]);
        Assert.True(await c.Permissions.AnyAsync(p=>p.Name==Permissions.ManageRankSeasons));
        Assert.False(await c.RolePermissions.AnyAsync(rp=>rp.RoleId==admin.Id && rp.Permission.Name==Permissions.ManageRankSeasons));
    }
    [Fact]
    public void MigrationPreservesSupplementalOwnershipAndHasNoAutomaticHistoryDiscard()
    {
        var migration=new AddRankSeasonVoidLifecycle();var tables=migration.UpOperations.OfType<CreateTableOperation>();Assert.Equal("RankSeasonVoidAudits",Assert.Single(tables).Name);
        Assert.DoesNotContain(migration.UpOperations,o=>o is UpdateDataOperation or DeleteDataOperation or DropTableOperation);
        Assert.All(migration.UpOperations.OfType<SqlOperation>(),o=>Assert.StartsWith("CREATE TRIGGER",o.Sql.TrimStart()));
        Assert.Throws<NotSupportedException>(()=>{_ = migration.DownOperations;});
    }
}
