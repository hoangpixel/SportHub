using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using SportHub.API.DTOs.Rank;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SeasonCompletionTests
{
    private static readonly DateTime End = new(2026,11,19,11,50,55,DateTimeKind.Utc);
    private sealed class Host(string name) : IHostEnvironment
    {
        public string EnvironmentName {get;set;}=name;
        public string ApplicationName {get;set;}="Offline";
        public string ContentRootPath {get;set;}=".";
        public IFileProvider ContentRootFileProvider {get;set;}=new NullFileProvider();
    }
    private static Dictionary<string,string?> Values() => new()
    {
        ["RankSeasons:Finalization:Mode"]="ControlledManualSandbox",
        ["RankSeasons:Finalization:SeasonIds:0"]="1",
        ["RankSeasons:Finalization:SportId"]="1",
        ["RankSeasons:Finalization:OwnerApproval"]="FINALIZE_MANUAL_SANDBOX_V1",
        ["RankSeasons:Finalization:ApprovalReference"]="OFFLINE_TEST_NOT_AUTHORIZATION",
        ["ConnectionStrings:DefaultConnection"]="Server=localhost;Port=3306;Database=sporthub_manual_test;User ID=sporthub_manual_demo"
    };
    private static RankSeasonRuntimePolicy Policy(Dictionary<string,string?>? v=null,string environment="Development") =>
        new(new ConfigurationBuilder().AddInMemoryCollection(v??Values()).Build(),new Host(environment));

    [Fact]
    public void ManualScopeDoesNotEnableOtherSeasonsSportsOrProduction()
    {
        var p=Policy(); Assert.True(p.ControlledEnabled);Assert.Equal("ControlledManualSandbox",p.Mode);
        Assert.Equal("sporthub_manual_test",p.Database);Assert.Equal(1,p.ManualSportId);
        var gate=new ControlledSeasonCompletionGate(null!,p,null!);
        Assert.True(gate.Allows(1,1));Assert.False(gate.Allows(2,1));Assert.False(gate.Allows(1,2));
        Assert.Throws<InvalidOperationException>(()=>Policy(environment:"Production"));
        Assert.Throws<InvalidOperationException>(()=>Policy(environment:"Staging"));
    }
    [Theory]
    [InlineData("RankSeasons:Finalization:OwnerApproval",null)]
    [InlineData("RankSeasons:Finalization:ApprovalReference","")]
    [InlineData("RankSeasons:Finalization:SportId","0")]
    [InlineData("RankSeasons:Finalization:SeasonIds:0","0")]
    [InlineData("RankSeasons:Finalization:SeasonIds:0",null)]
    [InlineData("ConnectionStrings:DefaultConnection","Server=localhost;Database=sporthub;User=sporthub_manual_demo")]
    [InlineData("ConnectionStrings:DefaultConnection","Server=localhost;Database=sporthub_rs_e2e;User=sporthub_manual_demo")]
    [InlineData("ConnectionStrings:DefaultConnection","Server=localhost;Database=sporthub_rs_e2e_phase143b;User=sporthub_manual_demo")]
    [InlineData("ConnectionStrings:DefaultConnection","Server=remote;Database=sporthub_manual_test;User=sporthub_manual_demo")]
    [InlineData("ConnectionStrings:DefaultConnection","Server=localhost;Port=3307;Database=sporthub_manual_test;User=sporthub_manual_demo")]
    [InlineData("ConnectionStrings:DefaultConnection","Server=localhost;Database=sporthub_manual_test;User=root")]
    public void UnsafeManualConfigurationFailsClosed(string key,string? value)
    {var v=Values();v[key]=value;Assert.ThrowsAny<Exception>(()=>Policy(v));}
    [Fact]
    public void ManualModeCannotEnableSchedulerOrE2EJwtOverride()
    {
        var v=Values();v["RankSeasons:LifecycleScheduler:Enabled"]="true";v["RankSeasons:LifecycleScheduler:SeasonIds:0"]="1";
        Assert.Throws<InvalidOperationException>(()=>RankSeasonRuntimePolicy.ValidateStartup(new ConfigurationBuilder().AddInMemoryCollection(v).Build(),new Host("Development")));
    }
    private static RankSeason Active()
    {
        var s=new RankSeason(1,1,"Existing Season",End.AddHours(-6),End,End.AddHours(-7));
        typeof(RankSeason).GetProperty(nameof(RankSeason.Id))!.SetValue(s,1);
        s.ActivateWithEnrollments(End.AddHours(-5));return s;
    }
    [Fact]
    public void PreviewProjectsCloseOnlyAfterActualEndWithoutChangingOriginal()
    {
        var s=Active();Assert.Throws<InvalidOperationException>(()=>s.ProjectClosing(End.AddTicks(-1)));
        var projected=s.ProjectClosing(End);
        Assert.Equal(RankSeasonStatus.ACTIVE,s.Status);Assert.Equal(2,s.Version);
        Assert.Equal(RankSeasonStatus.CLOSING,projected.Status);Assert.Equal(3,projected.Version);
        Assert.Null(s.ClosedAt);Assert.Equal(s.EnrollmentActivatedAt,projected.EnrollmentActivatedAt);
    }
    [Theory]
    [InlineData(351,175)]
    [InlineData(-351,-176)]
    [InlineData(0,0)]
    public void CompletionPlanSnapshotsBeforeResetAndPreservesLifetimeCounters(int rating,int after)
    {
        var s=Active();var r=new UserSportRank(2,1){Id=7,RatingPoints=rating,RankTier=RankTierCalculator.Calculate(rating),RankedMatches=7,Wins=4,Losses=2,Draws=1};
        var e=new UserSeasonEnrollment(1,s.Version,r,SeasonEnrollmentSource.LEGACY_CARRY_FORWARD,End.AddHours(-5));
        r.RankedMatches++;r.Wins++;
        var plan=SeasonFinalizationPlan.Create(s.ProjectClosing(End),[r],[e],End);
        Assert.Equal(rating,r.RatingPoints);plan.ApplyResets();
        Assert.Equal(after,r.RatingPoints);Assert.Equal((8,5,2,1),(r.RankedMatches,r.Wins,r.Losses,r.Draws));
        var saved=Assert.Single(plan.Snapshots);Assert.Equal(rating,saved.FinalRating);Assert.Equal(after,saved.NextSeasonInitialRating);Assert.Equal(1,saved.RankedMatches);
        plan.ApplyResets();Assert.Equal(after,r.RatingPoints); // same plan cannot halve twice
    }
    [Theory]
    [InlineData(2,3,true,true)]
    [InlineData(3,3,false,true)]
    [InlineData(3,3,true,false)]
    [InlineData(4,3,true,false)]
    [InlineData(0,1,true,false)]
    public void RetryUsesOriginalActiveVersionNotNewClosedVersion(int expected,int stored,bool complete,bool matches) =>
        Assert.Equal(matches,RankSeasonFinalizeService.MatchesOriginalVersion(expected,stored,complete));

    [Fact]
    public void CompletionMutationRequiresSeparateFinalizePolicyAndPreviewIsGet()
    {
        var method=typeof(RankSeasonFinalizationController).GetMethod("Complete")!;
        Assert.Equal(Permissions.FinalizeRankSeasons,Assert.Single(method.GetCustomAttributes(typeof(AuthorizeAttribute),false).Cast<AuthorizeAttribute>()).Policy);
        Assert.Single(method.GetCustomAttributes(typeof(HttpPostAttribute),false));
        Assert.Single(typeof(RankSeasonFinalizationController).GetMethod("CompletionPreview")!.GetCustomAttributes(typeof(HttpGetAttribute),false));
    }

    [Fact]
    public async Task CurrentDbGrantIsRequiredForBothManagementAndFinalization()
    {
        await using var c=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var u=new User{Username="actor",Email="actor@example.test"};c.Users.Add(u);await c.SaveChangesAsync();
        Assert.False(await SeasonFinalizationAuthorization.HasAsync(c,u.Id,Permissions.FinalizeRankSeasons,default));
        Assert.False(await SeasonFinalizationAuthorization.HasAsync(c,u.Id,Permissions.ManageRankSeasons,default));
        var role=new Role{Name="EXPLICIT_TEST_GRANT",RolePermissions=[new RolePermission{Permission=new Permission{Name=Permissions.FinalizeRankSeasons}}]};
        c.UserRoles.Add(new UserRole{User=u,Role=role});await c.SaveChangesAsync();
        Assert.True(await SeasonFinalizationAuthorization.HasAsync(c,u.Id,Permissions.FinalizeRankSeasons,default));
        u.Status=UserStatus.Banned;await c.SaveChangesAsync();
        Assert.False(await SeasonFinalizationAuthorization.HasAsync(c,u.Id,Permissions.FinalizeRankSeasons,default));
    }

    private sealed class TransactionProbe : IDbContextTransaction
    {
        public Guid TransactionId {get;}=Guid.NewGuid();
        public int Commits,Rollbacks;
        public bool FailCommit;
        public Action Restore=()=>{};
        public void Commit(){Commits++;if(FailCommit)throw new IOException("Lost commit response; outcome unknown.");}
        public Task CommitAsync(CancellationToken token=default){token.ThrowIfCancellationRequested();Commit();return Task.CompletedTask;}
        public void Rollback(){Rollbacks++;Restore();}
        public Task RollbackAsync(CancellationToken token=default){Assert.False(token.IsCancellationRequested);Rollback();return Task.CompletedTask;}
        public void Dispose(){}
        public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    }
    [Theory]
    [InlineData(0)] // after Close
    [InlineData(1)] // after lifecycle audit
    [InlineData(2)] // after snapshots
    [InlineData(3)] // after Elo reset
    [InlineData(4)] // after CLOSED/finalization audit
    public async Task FailureAtAnyStageRollsBackTheWholeUnitAndClearsTracking(int failAt)
    {
        var writes=new List<string>();var cleared=false;
        using var tx=new TransactionProbe{Restore=()=>writes.Clear()};
        await Assert.ThrowsAsync<IOException>(()=>SeasonFinalizationTransaction.RunAsync(tx,()=>
        {
            foreach(var stage in new[]{"Close","LifecycleAudit","Snapshot","Reset","ClosedAudit"})
            {writes.Add(stage);if(writes.Count-1==failAt)throw new IOException("injected persistence failure");}
            return Task.FromResult(new SeasonFinalizeResult(1,1,SeasonFinalizeOutcome.Finalized));
        },()=>cleared=true,default));
        Assert.Empty(writes);Assert.Equal(0,tx.Commits);Assert.Equal(1,tx.Rollbacks);Assert.True(cleared);
    }
    [Fact]
    public async Task SuccessCommitsOnceAndIdempotentRetryDoesNotRunMutationAgain()
    {
        var durable=false;var resets=0;
        async Task<SeasonFinalizeResult> Invoke()
        {
            using var tx=new TransactionProbe();
            var result=await SeasonFinalizationTransaction.RunAsync(tx,()=>
            {
                if(durable)return Task.FromResult(new SeasonFinalizeResult(1,1,SeasonFinalizeOutcome.AlreadyFinalized));
                resets++;return Task.FromResult(new SeasonFinalizeResult(1,1,SeasonFinalizeOutcome.Finalized));
            },()=>{},default);
            if(result.Outcome==SeasonFinalizeOutcome.Finalized){Assert.Equal(1,tx.Commits);durable=true;}
            else {Assert.Equal(0,tx.Commits);Assert.Equal(1,tx.Rollbacks);}
            return result;
        }
        Assert.Equal(SeasonFinalizeOutcome.Finalized,(await Invoke()).Outcome);
        Assert.Equal(SeasonFinalizeOutcome.AlreadyFinalized,(await Invoke()).Outcome);Assert.Equal(1,resets);
    }
    [Fact]
    public async Task LostCommitResponseDoesNotAutomaticallyReplayAndStillClearsTracking()
    {
        using var tx=new TransactionProbe{FailCommit=true};var operations=0;var clear=false;
        await Assert.ThrowsAsync<IOException>(()=>SeasonFinalizationTransaction.RunAsync(tx,()=>
        {operations++;return Task.FromResult(new SeasonFinalizeResult(1,1,SeasonFinalizeOutcome.Finalized));},()=>clear=true,default));
        Assert.Equal(1,operations);Assert.Equal(1,tx.Commits);Assert.True(clear);
    }
}
