using Microsoft.EntityFrameworkCore;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using Xunit;

namespace SportHub.API.Tests;

public sealed class RankSeasonDiagnosticsTests
{
    [Theory]
    [InlineData(1,0,0,0,0,SeasonActivity.A_ENROLLED_NO_STARTED_MATCH,true)]
    [InlineData(0,0,0,0,0,SeasonActivity.B_NO_ENROLLMENT_NO_STARTED_MATCH,true)]
    [InlineData(1,0,0,1,0,SeasonActivity.C_WALKOVERS_ONLY_OBSERVED,true)]
    [InlineData(1,1,1,0,0,SeasonActivity.D_PENDING_OR_UNBOUND_ACTIVITY,false)]
    [InlineData(1,0,1,0,0,SeasonActivity.D_PENDING_OR_UNBOUND_ACTIVITY,false)]
    [InlineData(1,1,0,0,1,SeasonActivity.E_FORFEIT_ONLY_WITH_STARTED_MATCH,false)]
    [InlineData(1,2,0,0,1,SeasonActivity.RANKED_ACTIVITY,false)]
    public void EmptyPendingAndForfeitAreDifferent(int enrollment,int matches,int pending,int walkovers,int forfeits,SeasonActivity expected,bool policyRequired)
    {
        var actual=EmptySeasonSafety.Classify(enrollment,matches,pending,walkovers,forfeits);
        Assert.Equal(expected,actual);Assert.Equal(policyRequired,EmptySeasonSafety.RequiresAdministrativePolicy(actual));
    }
    [Theory]
    [InlineData(-1,0,0,0,0)]
    [InlineData(1,0,0,0,1)]
    public void InvalidActivityCountsAreRejected(int a,int b,int c,int d,int e)=>Assert.Throws<ArgumentException>(()=>EmptySeasonSafety.Classify(a,b,c,d,e));

    [Fact]
    public void DryRunIsDeterministicAndCannotApproveOrApplyAnEmptyPolicy()
    {
        var season=new SeasonDiagnostic(10,1,"CLOSING",3,DateTime.UtcNow,0,1,0,0,SeasonActivity.A_ENROLLED_NO_STARTED_MATCH,false,false,
            [new(DiagnosticCode.EMPTY_SEASON,"Policy required.")],[]);
        var report=new RankSeasonDiagnosticReport(DateTime.UtcNow,"sporthub","READ_ONLY",true,"BLOCKED","fingerprint",false,false,false,[],
            [new(1,"FRESH_OR_EXPLAINED_CARRY_FORWARD","BLOCKED_EMPTY_SEASON_POLICY",[],[season],[],[])]);
        var first=ReconciliationDryRun.Create(report);var next=ReconciliationDryRun.Create(report with{CapturedAtUtc=DateTime.UtcNow.AddDays(1)});
        Assert.Equal(first.PlanFingerprint,next.PlanFingerprint);Assert.False(first.DatabaseMutationAuthorized);
        Assert.Equal("PROPOSED_NOT_APPROVED",first.ApprovalStatus);Assert.Contains("NO DEFAULT DECISION",Assert.Single(first.Proposals).Action);
        var markdown=RankSeasonDiagnosticMarkdown.Render(report,first);
        Assert.Contains("Void/cancel without reset",markdown);Assert.Contains("published 50% reset",markdown);Assert.Contains("NOT EXECUTED",markdown);
    }
    [Fact]
    public void ValidCarryForwardIsInformationalAndCountersUseTheBaseline()
    {
        var now=DateTime.SpecifyKind(new DateTime(2026,11,16),DateTimeKind.Utc);
        var season=new RankSeason(1,1,"test",now.AddDays(-1),now.AddDays(1),now);
        // Identity is assigned by persistence in production; this is a pure contract test.
        using var c=new SportHub.API.Data.AppDbContext(new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<SportHub.API.Data.AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        c.Entry(season).Property(s=>s.Id).CurrentValue=1;season.ActivateWithEnrollments(now);season.TransitionTo(RankSeasonStatus.CLOSING,now);
        var rank=new UserSportRank(1,1){Id=2,RatingPoints=600,RankTier=RankTier.DIAMOND,RankedMatches=30,Wins=20,Losses=10};
        var e=new UserSeasonEnrollment(1,2,rank,SeasonEnrollmentSource.LEGACY_CARRY_FORWARD,now);
        var facts=RankReceiptEvidence.Assess(season,rank,e,[]);
        Assert.Equal(DiagnosticCode.LEGACY_BASELINE_OBSERVED,Assert.Single(facts).Code);Assert.All(facts,f=>Assert.False(f.BlocksEvidence));
        rank.RankedMatches++;
        Assert.Contains(RankReceiptEvidence.Assess(season,rank,e,[]),f=>f.Code==DiagnosticCode.COUNTER_BASELINE_MISMATCH);
    }
    [Fact]
    public void MissingEnrollmentHasAnExplicitClassification()
    {
        var now=DateTime.UtcNow;var season=new RankSeason(1,1,"test",now.AddDays(-1),now.AddDays(1),now);
        var finding=Assert.Single(RankReceiptEvidence.Assess(season,new(1,1),null,[]));
        Assert.Equal(DiagnosticCode.MISSING_ENROLLMENT,finding.Code);Assert.True(finding.BlocksEvidence);
    }
}
