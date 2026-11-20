using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Migrations;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SeasonFinalizationControlTests
{
    private static readonly DateTime Now=new(2026,11,17,0,0,0,DateTimeKind.Utc);
    private static RankSeasonFinalizationAudit Audit()=>new(1,2,3,4,new string('A',64),new string('B',64),5,Now);

    [Fact]
    public void DefaultRegistrationCannotEnableProductionGateThroughConfiguration()
    {
        var services=new ServiceCollection();services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{{"EnableFinalize","true"},{"RankSeasons:EnableFinalize","true"}}).Build());
        services.AddRankSeasonFinalization();
        using(var gateProvider=services.BuildServiceProvider()) Assert.IsType<UnavailableSeasonMatchCompletionGate>(gateProvider.GetRequiredService<ISeasonMatchCompletionGate>());
        using var provider=services.BuildServiceProvider();var options=provider.GetRequiredService<IOptions<AuthorizationOptions>>().Value;
        foreach(var name in new[]{Permissions.ManageRankSeasons,Permissions.FinalizeRankSeasons})
        {
            var policy=options.GetPolicy(name)!;Assert.Contains(policy.Requirements,r=>r is DenyAnonymousAuthorizationRequirement);
            var claim=Assert.Single(policy.Requirements.OfType<ClaimsAuthorizationRequirement>());Assert.Equal("permission",claim.ClaimType);Assert.Equal(new[]{name},claim.AllowedValues);
            Assert.DoesNotContain(policy.Requirements,r=>r is RolesAuthorizationRequirement);
        }
        Assert.NotEqual(Permissions.ManageRankSeasons,Permissions.FinalizeRankSeasons);Assert.Contains(Permissions.FinalizeRankSeasons,Permissions.All);
    }
    [Fact]
    public void MigrationAddsOnlyDurableAuditAndRefusesDestructiveDowngrade()
    {
        var migration=new AddRankSeasonFinalizationAudit();var table=Assert.Single(migration.UpOperations.OfType<CreateTableOperation>());
        Assert.Equal("RankSeasonFinalizationAudits",table.Name);Assert.Equal(2,table.CheckConstraints.Count);Assert.Equal(2,table.ForeignKeys.Count);
        Assert.All(migration.UpOperations,o=>Assert.True(o switch{
            CreateTableOperation t=>t.Name==table.Name,CreateIndexOperation i=>i.Table==table.Name,
            SqlOperation s=>s.Sql.StartsWith("CREATE TRIGGER TR_FinalizeAudit_"),_=>false}));
        Assert.Contains(migration.UpOperations.OfType<CreateIndexOperation>(),i=>i.IsUnique&&i.Columns.SequenceEqual(new[]{"SeasonId"}));
        Assert.Throws<NotSupportedException>(()=>{_ = migration.DownOperations;});
    }
    [Fact]
    public async Task EfRejectsFinalizationDecisionRewriteAndDelete()
    {
        await using var c=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var audit=Audit();c.Add(audit);await c.SaveChangesAsync();
        c.Entry(audit).Property(a=>a.EvidenceFingerprint).CurrentValue=new string('C',64);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>c.SaveChangesAsync());
        c.ChangeTracker.Clear();c.Attach(audit);c.Remove(audit);Assert.Throws<InvalidOperationException>(()=>c.SaveChanges());
    }
    [Theory]
    [InlineData(0,1,1,1,1)]
    [InlineData(1,0,1,1,1)]
    [InlineData(1,1,0,1,1)]
    [InlineData(1,1,1,0,1)]
    [InlineData(1,1,1,2147483647,1)]
    [InlineData(1,1,1,1,0)]
    public void AuditRejectsInvalidIdentityVersionOrCount(int season,int sport,int actor,int version,int count)=>
        Assert.Throws<ArgumentException>(()=>new RankSeasonFinalizationAudit(season,sport,actor,version,new string('A',64),new string('B',64),count,Now));
    [Fact]
    public void AuditNormalizesFingerprintAndRequiresUtc()
    {
        var audit=new RankSeasonFinalizationAudit(1,2,3,4,new string('a',64),new string('b',64),5,Now);
        Assert.Equal(5,audit.NewVersion);Assert.Equal(new string('A',64),audit.EvidenceFingerprint);Assert.Equal("FINALIZED",audit.Outcome);
        Assert.False(RankSeasonFinalizationAudit.ValidHash(null));Assert.False(RankSeasonFinalizationAudit.ValidHash(new string('G',64)));
        Assert.Throws<ArgumentException>(()=>new RankSeasonFinalizationAudit(1,2,3,4,new string('A',64),new string('B',64),5,DateTime.SpecifyKind(Now,DateTimeKind.Unspecified)));
    }
}
