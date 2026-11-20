using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Controllers;
using SportHub.API.Entities;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

public sealed class RankCreationReceiptTests
{
    private sealed class Repository(UserSportRank? existing=null,bool race=false):IUserSportRankRepository
    {
        internal UserSportRank? Row=existing;
        internal int Added,Validated,Reads;
        public Task<UserSportRank?> GetByUserAndSportAsync(int user,int sport){Reads++;return Task.FromResult(race&&Reads==1?null:Row);}
        public Task AddAsync(UserSportRank rank){rank.Id=42;Row=rank;Added++;return Task.CompletedTask;}
        public Task SaveChangesAsync()=>Task.CompletedTask;
        public Task ValidateCurrentEnrollmentAsync(UserSportRank rank){Validated++;return Task.CompletedTask;}
        public Task WithSeasonBarrierAsync(int sport,bool manual,Func<Task> action)=>action();
        public Task<UserSportRank?> GetByIdAsync(int id)=>Task.FromResult(Row);
        public Task<List<UserSportRank>> GetByUserIdAsync(int id)=>Task.FromResult(Row is null?new List<UserSportRank>():[Row]);
        public Task<List<UserSportRank>> GetBySportIdAsync(int id,int limit=50)=>GetByUserIdAsync(id);
    }
    private sealed class Actor:ICurrentUserService{public int UserId=>7;}
    [Fact] public async Task OnlyAnActualInsertReturnsNewCreationReceipt()
    {
        var repository=new Repository();var service=new UserSportRankService(repository);
        Assert.True(await service.CreateUserSportRankAsync(7,11));Assert.False(await service.CreateUserSportRankAsync(7,11));
        Assert.Equal(1,repository.Added);Assert.Equal(1,repository.Validated);Assert.Equal(0,repository.Row!.RatingPoints);
    }
    [Fact] public async Task AForeignCreationBetweenControllerCheckAndSportBarrierIsNotClaimed()
    {
        var foreign=new UserSportRank(7,11){Id=99,RatingPoints=616,RankTier=SportHub.API.Enums.RankTier.DIAMOND,RankedMatches=31,Wins=21,Losses=10};
        var repository=new Repository(foreign,true);var service=new UserSportRankService(repository);
        var controller=new UserSportRankController(service,new Actor()){ControllerContext=new ControllerContext{HttpContext=new DefaultHttpContext()}};
        var response=await controller.CreateMyRank(11);
        Assert.IsType<CreatedAtActionResult>(response.Result); // existing response status/body contract retained
        Assert.Equal("false",controller.Response.Headers["X-SportHub-Rank-Created"].ToString());
        Assert.Equal(0,repository.Added);Assert.Equal(616,foreign.RatingPoints);Assert.Equal(31,foreign.RankedMatches);
    }
}
