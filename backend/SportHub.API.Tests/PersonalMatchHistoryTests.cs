using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Controllers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class PersonalMatchHistoryTests
{
    private static readonly DateTime Now=new(2026,11,19,12,0,0,DateTimeKind.Utc);
    private static PersonalMatchRow Receipt => new() {UserId=2,MatchId=4,TournamentId=3,RankSeasonId=1,SportId=1,
        Team1Id=11,Team2Id=12,OwnTeamId=11,OwnTeamName="Pair A",OpponentTeamName="Pair B",Score1=2,Score2=0,WinnerId=11,
        Result="WIN",ResultKind="NORMAL_WIN_LOSS",StartedAt=Now.AddHours(-1),EndedAt=Now,RecordedAt=Now,AuditedAt=Now,
        ProcessedAt=Now,ResultSequence=1,RatingPolicy=TeamEloPolicyV1.Identity,Before=31,Delta=16,After=47,AfterTier="IRON"};
    [Fact]
    public void StoredReceiptRetainsHistorical47WithoutAnyLiveRankOrSnapshot()
    {
        var item=PersonalMatchHistoryReader.Project(Receipt);
        Assert.Equal((31,16,47,"IRON"),(item.EloBefore,item.EloDelta,item.EloAfter,item.TierAfter));
        Assert.Equal("PERSISTED_RECEIPT",item.RatingEvidence);Assert.Equal("WIN",item.Result);
        Assert.Equal((11,12),(item.OwnTeamId,item.OpponentTeamId));Assert.Null(item.MatchDetailUrl);
    }
    [Fact]
    public void TeamTwoPerspectiveAndDrawTieBreakDoNotTurnEloDrawIntoWin()
    {
        var loss=PersonalMatchHistoryReader.Project(Receipt with {OwnTeamId=12,Result="LOSS",Before=31,Delta=-16,After=15});
        Assert.Equal((0,2,"LOSS"),(loss.OwnScore,loss.OpponentScore,loss.Result));Assert.Equal(11,loss.OpponentTeamId);
        var draw=PersonalMatchHistoryReader.Project(Receipt with {Score1=2,Score2=2,Result="DRAW",ResultKind="DRAW_WITH_TIEBREAK",TieBreakType="PENALTIES",TieBreakWinnerId=11});
        Assert.Equal("DRAW",draw.Result);Assert.True(draw.WonTieBreak);Assert.Equal(47,draw.EloAfter);
    }
    [Fact]
    public void MissingOrInconsistentProvenanceIsNullNotReconstructed()
    {
        foreach(var row in new[]{Receipt with {Before=null},Receipt with {After=null},Receipt with {After=99},
            Receipt with {ResultSequence=null},Receipt with {ProcessedAt=null},Receipt with {RatingPolicy="UNKNOWN"},
            Receipt with {AuditedAt=null},Receipt with {Result="LOSS"}})
        {
            var item=PersonalMatchHistoryReader.Project(row);
            Assert.Null(item.EloBefore);Assert.Null(item.EloAfter);Assert.Null(item.EloDelta);Assert.Null(item.TierAfter);
            Assert.Equal("NOT_VERIFIED",item.RatingEvidence);
        }
        Assert.Equal("IRON",PersonalMatchHistoryReader.Project(Receipt with {AfterTier=null}).TierAfter);
        Assert.Null(PersonalMatchHistoryReader.Project(Receipt with {AfterTier="CHALLENGER"}).TierAfter);
    }
    [Fact]
    public void AdministrativeForfeitAndNegativeReceiptAreNotRecalculated()
    {
        var forfeit=PersonalMatchHistoryReader.Project(Receipt with {ResultKind="FORFEIT",Result="FORFEIT",RatingPolicy=RankedMatchService.AdministrativePolicy,ProcessedAt=null,Delta=0,After=31,Score1=null,Score2=null});
        Assert.Equal((31,0,31),(forfeit.EloBefore,forfeit.EloDelta,forfeit.EloAfter));Assert.Equal("FORFEIT",forfeit.Result);
        var negative=PersonalMatchHistoryReader.Project(Receipt with {OwnTeamId=12,Result="LOSS",Before=5,Delta=-16,After=-11});
        Assert.Equal(-11,negative.EloAfter);Assert.Equal("IRON",negative.TierAfter);
    }
    [Fact]
    public void ActualDataReaderMappingPreservesNullsAndUtcWithoutAnyConnection()
    {
        var values=new object?[]{2,4,3,1,1,"Final",11,12,11,"Pair A","Pair B",2,0,11,"WIN","NORMAL_WIN_LOSS",null,null,Now.AddHours(-1),Now,Now,Now,Now,1L,TeamEloPolicyV1.Identity,31,16,47,"IRON"};
        var table=new System.Data.DataTable();
        for(var i=0;i<values.Length;i++)table.Columns.Add("c"+i,values[i]?.GetType()??typeof(string));
        table.Rows.Add(values.Select(v=>v??DBNull.Value).ToArray());
        using var data=table.CreateDataReader();Assert.True(data.Read());
        var mapped=PersonalMatchHistoryRepository.ReadRow(data);
        Assert.Equal(2,mapped.UserId);Assert.Equal(47,mapped.After);Assert.Null(mapped.TieBreakWinnerId);
        Assert.Equal(DateTimeKind.Utc,mapped.EndedAt!.Value.Kind);Assert.Equal("PERSISTED_RECEIPT",PersonalMatchHistoryReader.Project(mapped).RatingEvidence);
    }
    [Fact]
    public async Task ControllerReaderRepositoryBoundaryUsesAuthenticatedSubjectAndExactFilters()
    {
        var repo=new CaptureRepository();var reader=new PersonalMatchHistoryReader(repo);
        var controller=new PersonalMatchHistoryController(reader) {ControllerContext=new() {HttpContext=new DefaultHttpContext()}};
        Assert.IsType<UnauthorizedResult>(await controller.Mine(default));Assert.Equal(0,repo.Calls);
        controller.HttpContext.User=new ClaimsPrincipal(new ClaimsIdentity([new(ClaimTypes.NameIdentifier,"2"),new("userId","999")],"Test"));
        var result=Assert.IsType<OkObjectResult>(await controller.Mine(default,1,1,"WIN",2,10));
        var data=Assert.IsType<SeasonPage<PersonalMatchItem>>(result.Value);
        Assert.Equal((2,1,1,"WIN",2,10),repo.Scope);Assert.Equal(1,repo.Calls);Assert.Equal(2,data.Page);Assert.Equal(47,Assert.Single(data.Items).EloAfter);
        repo.Rows=[Receipt with {UserId=99}];
        await Assert.ThrowsAsync<InvalidOperationException>(()=>reader.MineAsync(2,1,1,null,1,10,default));
        repo.Rows=[Receipt with {RankSeasonId=2}];
        await Assert.ThrowsAsync<InvalidOperationException>(()=>reader.MineAsync(2,1,1,null,1,10,default));
        repo.Rows=[Receipt with {SportId=2}];
        await Assert.ThrowsAsync<InvalidOperationException>(()=>reader.MineAsync(2,1,1,null,1,10,default));
    }
    [Fact]
    public async Task InvalidInputsDoNotReachRepositoryAndEmptyPageIsValid()
    {
        var repo=new CaptureRepository();var reader=new PersonalMatchHistoryReader(repo);
        foreach(var args in new[]{(0,1,1,1,10),(2,0,1,1,10),(2,1,0,1,10),(2,1,1,0,10),(2,1,1,1,101)})
            await Assert.ThrowsAsync<ArgumentException>(()=>reader.MineAsync(args.Item1,args.Item2,args.Item3,null,args.Item4,args.Item5,default));
        await Assert.ThrowsAsync<ArgumentException>(()=>reader.MineAsync(2,1,1,"ALL OR 1=1",1,10,default));
        Assert.Equal(0,repo.Calls);repo.Rows=[];
        Assert.Empty((await reader.MineAsync(2,null,null,null,1,10,default)).Items);
    }
    [Fact]
    public void PublicContractIsPrivateGetAndQueriesHaveNoWriteOrLockingIntent()
    {
        Assert.NotNull(typeof(PersonalMatchHistoryController).GetCustomAttribute<AuthorizeAttribute>());
        var action=typeof(PersonalMatchHistoryController).GetMethod("Mine")!;
        Assert.NotEmpty(action.GetCustomAttributes<HttpGetAttribute>());
        var routes=action.GetCustomAttributes<HttpGetAttribute>().Select(route=>route.Template).ToArray();
        Assert.Contains("me",routes);
        Assert.Contains("/api/users/me/match-history",routes);
        Assert.DoesNotContain(action.GetParameters(),p=>p.Name=="userId");
        var sql=PersonalMatchHistoryRepository.DataSql;
        Assert.Contains("p.user_id=@actor",sql);Assert.Contains("m.rank_season_id=@season",sql);Assert.Contains("p.result=@result",sql);
        Assert.Contains("LIMIT @size OFFSET @skip",sql);Assert.Contains("m.result_sequence DESC,m.id DESC",sql);
        Assert.Contains("p.rank_tier_after FROM match_participants",sql);
        foreach(var forbidden in new[]{"FOR UPDATE","FOR SHARE","UserSportRanks","UserSeasonRankResults","INSERT ","UPDATE ","DELETE "})Assert.DoesNotContain(forbidden,sql);
    }
    private sealed class CaptureRepository : IPersonalMatchHistoryRepository
    {
        public int Calls;public (int,int?,int?,string?,int,int) Scope;
        public IReadOnlyList<PersonalMatchRow> Rows=[Receipt];
        public Task<SeasonPage<PersonalMatchRow>> ReadAsync(int actor,int? sport,int? season,string? result,int page,int size,CancellationToken token)
        {Calls++;Scope=(actor,sport,season,result,page,size);return Task.FromResult(new SeasonPage<PersonalMatchRow>(Rows.Count,page,size,Rows));}
    }
}
