using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using SportHub.API.Controllers;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

public sealed class TeamEloPolicyV1Tests
{
    [Fact]
    public void RuntimeEnablesApprovedPolicyButRetainsUnavailableFinalizeGate()
    {
        var services=new ServiceCollection();services.AddRankSeasonFinalization();
        Assert.Equal(typeof(TeamEloPolicyV1),services.Single(s=>s.ServiceType==typeof(IRankedMatchRatingPolicy)).ImplementationType);
        using(var provider=services.BuildServiceProvider()) Assert.IsType<UnavailableSeasonMatchCompletionGate>(provider.GetRequiredService<ISeasonMatchCompletionGate>());
    }
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public async Task EverySelectedPlayerReceivesFullTeamDelta(int count)
    {
        var players=new[]{new MatchRatingPlayer(1,10,300,RankTier.GOLD),new MatchRatingPlayer(2,10,400,RankTier.GOLD)}
            .Concat(Enumerable.Range(3,count).Select(id=>new MatchRatingPlayer(id,20,350,RankTier.GOLD))).ToArray();
        var result=await new TeamEloPolicyV1(new EloRatingService()).CalculateAsync(new(1,1,10,20,10,players));
        Assert.Equal(2+count,result!.Count);
        Assert.All(players,p=>Assert.Equal(p.TournamentTeamId==10?16:-16,result[p.UserId]));
        Assert.Equal(32-16*count,result.Values.Sum());
    }
    [Theory]
    [InlineData(350,350,0,0)]
    [InlineData(300,500,8,-8)]
    [InlineData(-10,-10,0,0)]
    public void DrawUsesHalfActualScore(double a,double b,int da,int db)
    {
        var result=new EloRatingService().Calculate(a,b,EloOutcome.Draw);
        Assert.Equal(da,result.DeltaA);Assert.Equal(db,result.DeltaB);
    }
    [Theory]
    [InlineData(-10,350,true)]
    [InlineData(350,900,false)]
    [InlineData(350,350,true)]
    public void ExistingBoolCallersKeepTheirFormula(double a,double b,bool won)
    {
        var service=new EloRatingService();var r=service.Calculate(a,b,won);
        var expected=1/(1+Math.Pow(10,(b-a)/400));
        Assert.Equal((int)Math.Round(32*((won?1:0)-expected),MidpointRounding.AwayFromZero),r.DeltaA);
        Assert.Equal(r,service.Calculate(a,b,won?EloOutcome.TeamAWin:EloOutcome.TeamBWin));
    }
    [Fact]
    public async Task MeanKeepsFractionAndCannotOverflowIntSum()
    {
        var spy=new CapturingElo();
        await new TeamEloPolicyV1(spy).CalculateAsync(new(1,1,10,20,10,
            [new(1,10,int.MaxValue,RankTier.CHALLENGER),new(2,10,int.MaxValue-1,RankTier.CHALLENGER),new(3,20,0,RankTier.IRON)],EloOutcome.Draw));
        Assert.Equal(int.MaxValue-.5,spy.A);Assert.Equal(EloOutcome.Draw,spy.Outcome);
    }
    [Fact]
    public async Task EmptySideAndDuplicateUserAreRejected()
    {
        var policy=new TeamEloPolicyV1(new EloRatingService());
        await Assert.ThrowsAsync<ArgumentException>(()=>policy.CalculateAsync(new(1,1,10,20,10,[new(1,10,350,RankTier.GOLD)])));
        await Assert.ThrowsAsync<ArgumentException>(()=>policy.CalculateAsync(new(1,1,10,20,10,[new(1,10,350,RankTier.GOLD),new(1,20,350,RankTier.GOLD)])));
    }
    [Theory]
    [InlineData(nameof(TournamentRegistrationController.Create),Permissions.ManageTournaments)]
    [InlineData(nameof(TournamentRegistrationController.Update),Permissions.ManageTournaments)]
    [InlineData(nameof(TournamentRegistrationController.ChangeStatus),Permissions.ManageTournaments)]
    [InlineData(nameof(TournamentRegistrationController.Review),Permissions.ManageTournaments)]
    [InlineData(nameof(TournamentRegistrationController.List),Permissions.ManageTournaments)]
    [InlineData(nameof(TournamentRegistrationController.Register),TournamentRegistrationService.RegistrationPolicy)]
    [InlineData(nameof(TournamentRegistrationController.Nominate),TournamentRegistrationService.RegistrationPolicy)]
    public void RegistrationEndpointsRequireExplicitPermission(string name,string permission)=>
        Assert.Equal(permission,typeof(TournamentRegistrationController).GetMethod(name)!.GetCustomAttribute<AuthorizeAttribute>()!.Policy);
    private sealed class CapturingElo:IEloRatingService
    {
        public double A;public EloOutcome Outcome;
        public SportHub.API.DTOs.Elo.EloCalculationResult Calculate(double a,double b,bool won)=>Calculate(a,b,won?EloOutcome.TeamAWin:EloOutcome.TeamBWin);
        public SportHub.API.DTOs.Elo.EloCalculationResult Calculate(double a,double b,EloOutcome outcome)
        {A=a;Outcome=outcome;return new EloRatingService().Calculate(a,b,outcome);}
    }
}
