using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SeasonEnrollmentTests
{
    private static readonly DateTime Now=new(2026,11,16,1,2,3,DateTimeKind.Utc);
    private static UserSportRank Rank()=>new(1,1){Id=1,RatingPoints=600,RankTier=RankTier.DIAMOND,RankedMatches=30,Wins=20,Losses=10};
    [Fact]
    public void LegacyBaselineIsCapturedWithoutClaimingSeasonStatistics()
    {
        var r=Rank();var e=new UserSeasonEnrollment(1,2,r,SeasonEnrollmentSource.LEGACY_CARRY_FORWARD,Now);
        Assert.Equal((600,RankTier.DIAMOND,30,20,10,0),(e.InitialRating,e.InitialRankTier,e.BaselineRankedMatches,e.BaselineWins,e.BaselineLosses,e.BaselineDraws));
        Assert.Equal(30,r.RankedMatches);Assert.Equal(Now,e.EnrolledAt);
    }
    [Theory]
    [InlineData(SeasonEnrollmentSource.FRESH_START)]
    [InlineData(SeasonEnrollmentSource.NEW_RANK)]
    public void NonzeroCountersCannotBeDisguisedAsFresh(SeasonEnrollmentSource source)=>
        Assert.Throws<ArgumentException>(()=>new UserSeasonEnrollment(1,2,Rank(),source,Now));
    [Fact]
    public void InconsistentTierCountersAndNonUtcTimeAreRejected()
    {
        var r=Rank();r.RankTier=RankTier.IRON;
        Assert.Throws<ArgumentException>(()=>new UserSeasonEnrollment(1,2,r,SeasonEnrollmentSource.LEGACY_CARRY_FORWARD,Now));
        r.RankTier=RankTier.DIAMOND;r.RankedMatches=31;
        Assert.Throws<ArgumentException>(()=>new UserSeasonEnrollment(1,2,r,SeasonEnrollmentSource.LEGACY_CARRY_FORWARD,Now));
        r.RankedMatches=30;
        Assert.Throws<ArgumentException>(()=>new UserSeasonEnrollment(1,2,r,SeasonEnrollmentSource.LEGACY_CARRY_FORWARD,DateTime.SpecifyKind(Now,DateTimeKind.Unspecified)));
    }
    [Fact]
    public void EnrolledPlanSnapshotsOnlyDeltasAndPreservesCumulativeCounters()
    {
        var r=Rank();var e=new UserSeasonEnrollment(1,2,r,SeasonEnrollmentSource.LEGACY_CARRY_FORWARD,Now);
        var season=new RankSeason(1,1,"Season",Now.AddDays(-1),Now.AddDays(1),Now.AddDays(-1));
        // IDs are persistence generated; setting them through EF metadata keeps domain setters private.
        using var c=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        c.Entry(season).Property(s=>s.Id).CurrentValue=1;
        season.ActivateWithEnrollments(Now);season.TransitionTo(RankSeasonStatus.CLOSING,Now);
        r.RatingPoints=616;r.RankedMatches=31;r.Wins=21;
        var plan=SeasonFinalizationPlan.Create(season,[r],[e],Now);
        var snapshot=Assert.Single(plan.Snapshots);
        Assert.Equal((1,1,0,0),(snapshot.RankedMatches,snapshot.Wins,snapshot.Losses,snapshot.Draws));
        plan.ApplyResets();Assert.Equal(308,r.RatingPoints);Assert.Equal((31,21,10,0),(r.RankedMatches,r.Wins,r.Losses,r.Draws));
        Assert.Throws<ArgumentException>(()=>SeasonFinalizationPlan.Create(season,[r],[],Now));
    }
    [Fact]
    public void SequenceDoesNotChangeLifecycleVersion()
    {
        var season=new RankSeason(1,1,"Season",Now.AddDays(-1),Now.AddDays(1),Now);
        season.TransitionTo(RankSeasonStatus.ACTIVE,Now);
        Assert.Equal(1,season.AllocateResultSequence());Assert.Equal(2,season.AllocateResultSequence());Assert.Equal(2,season.Version);
    }
    [Fact]
    public void EnrollmentMigrationOnlyAddsItsOwnedSchema()
    {
        using var c=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL("Server=localhost;Database=model_only;User=unused;Password=unused").Options);
        var assembly=c.GetService<IMigrationsAssembly>();var entry=Assert.Single(assembly.Migrations,m=>m.Key.EndsWith("AddSeasonEnrollmentsAndResultSequence"));
        var migration=assembly.CreateMigration(entry.Value,c.Database.ProviderName!);
        Assert.Equal("UserSeasonEnrollments",Assert.Single(migration.UpOperations.OfType<CreateTableOperation>()).Name);
        Assert.All(migration.UpOperations,op=>Assert.True(op switch {
            AddColumnOperation x=>x.Table=="RankSeasons" && x.Name=="ResultSequence",
            AddUniqueConstraintOperation x=>x.Table is "RankSeasons" or "UserSportRanks",
            CreateTableOperation x=>x.Name=="UserSeasonEnrollments",
            CreateIndexOperation x=>x.Table=="UserSeasonEnrollments",
            AddCheckConstraintOperation x=>x.Table=="RankSeasons",
            SqlOperation x=>x.Sql.Contains("TR_UserSeasonEnrollments_"),_=>false}));
        Assert.DoesNotContain(migration.UpOperations,op=>op is DropTableOperation or DeleteDataOperation or UpdateDataOperation);
    }
    [Fact]
    public void ActivationProofMigrationIsAdditiveAndScoped()
    {
        using var c=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL("Server=localhost;Database=model_only;User=unused;Password=unused").Options);
        var assembly=c.GetService<IMigrationsAssembly>();var entry=Assert.Single(assembly.Migrations,m=>m.Key.EndsWith("AddSeasonEnrollmentActivationProof"));
        var migration=assembly.CreateMigration(entry.Value,c.Database.ProviderName!);
        Assert.All(migration.UpOperations,op=>Assert.True(op switch {
            AddColumnOperation x=>x.Table=="RankSeasons" && x.Name=="EnrollmentActivatedAt",
            AddCheckConstraintOperation x=>x.Table=="RankSeasons",
            SqlOperation x=>x.Sql.Contains("TR_RankSeasons_EnrollmentActivation") || x.Sql.Contains("TR_UserSeasonEnrollments_ActivationProof"),_=>false}));
    }
}
