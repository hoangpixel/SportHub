using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Migrations;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SeasonLifecycleSchedulerTests
{
    [Fact]
    public async Task DisabledSchedulerNeverRequestsADatabaseScope()
    {
        var factory=new NoScope();using var monitor=new SeasonLifecycleMonitor();var defaults=new SeasonLifecycleSchedulerOptions();
        Assert.False(defaults.Enabled);Assert.Equal(60,defaults.PollIntervalSeconds);
        var service=new SeasonLifecycleTickService(factory,Options.Create(defaults),TimeProvider.System,monitor,NullLogger<SeasonLifecycleTickService>.Instance);
        var result=await service.RunOnceAsync();Assert.False(result.Enabled);Assert.Empty(result.Items);Assert.Equal(0,factory.Calls);
    }
    [Theory]
    [InlineData(9,50,false)]
    [InlineData(3601,50,false)]
    [InlineData(60,0,false)]
    [InlineData(60,101,false)]
    [InlineData(10,1,true)]
    [InlineData(3600,100,true)]
    public void PollingAndBatchBoundsPreventUnboundedWork(int seconds,int batch,bool valid)=>Assert.Equal(valid,new SeasonLifecycleSchedulerOptions{PollIntervalSeconds=seconds,BatchSize=batch}.IsValid());
    [Fact]
    public void SchedulerIdentityNeverInventsAUser()
    {Assert.Equal("SCHEDULER",SeasonLifecycleActor.Scheduler.Source);Assert.Null(SeasonLifecycleActor.Scheduler.UserId);Assert.Throws<ArgumentException>(()=>SeasonLifecycleActor.Manual(0));}
    [Theory]
    [InlineData(RankSeasonStatus.CLOSED)]
    [InlineData(RankSeasonStatus.VOIDED)]
    [InlineData(RankSeasonStatus.UPCOMING)]
    public async Task LifecycleCommandsCannotInvokeForbiddenTargets(RankSeasonStatus target)
    {
        await using var c=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var service=new SeasonLifecycleService(c,new(c,TimeProvider.System),TimeProvider.System,NullLogger<SeasonLifecycleService>.Instance);
        await Assert.ThrowsAsync<ArgumentException>(()=>service.AdvanceAsync(1,target,SeasonLifecycleActor.Scheduler));
    }
    [Fact]
    public async Task LifecycleAuditCannotBeRewrittenOrDeletedByEf()
    {
        await using var c=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var now=DateTime.SpecifyKind(new DateTime(2026,11,16),DateTimeKind.Utc);var season=new RankSeason(1,1,"test",now,now.AddDays(1),now);c.Entry(season).Property(s=>s.Id).CurrentValue=1;
        Assert.Throws<ArgumentException>(()=>new RankSeasonLifecycleAudit(season,null,0,"SCHEDULER",null,now));
        var audit=new RankSeasonLifecycleAudit(season,null,0,"MANUAL",1,now);c.RankSeasonLifecycleAudits.Add(audit);await c.SaveChangesAsync();
        c.Entry(audit).Property(a=>a.Source).CurrentValue="SCHEDULER";await Assert.ThrowsAsync<InvalidOperationException>(()=>c.SaveChangesAsync());
        c.ChangeTracker.Clear();c.Attach(audit);c.Remove(audit);Assert.Throws<InvalidOperationException>(()=>c.SaveChanges());
    }
    [Fact]
    public void MigrationAddsOnlyOwnedAuditAndPreservesHistoryOnDowngrade()
    {
        var migration=new AddRankSeasonLifecycleAudits();Assert.Equal("RankSeasonLifecycleAudits",Assert.Single(migration.UpOperations.OfType<CreateTableOperation>()).Name);
        Assert.DoesNotContain(migration.UpOperations,o=>o is UpdateDataOperation or DeleteDataOperation or DropTableOperation or DropColumnOperation);
        Assert.All(migration.UpOperations.OfType<SqlOperation>(),s=>Assert.StartsWith("CREATE TRIGGER TR_LifecycleAudit_",s.Sql.TrimStart()));
        Assert.Throws<NotSupportedException>(()=>{_ = migration.DownOperations;});
    }
    private sealed class NoScope:IServiceScopeFactory
    {public int Calls;public IServiceScope CreateScope(){Calls++;throw new Exception("Disabled worker asked for a DB scope.");}}
}
