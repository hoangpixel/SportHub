using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class RankedMatchDomainTests
{
    [Theory]
    [InlineData(nameof(TournamentBracketController.StartMatch),Permissions.ManageMatches)]
    [InlineData(nameof(TournamentBracketController.RecordResult),Permissions.ManageMatches)]
    [InlineData(nameof(TournamentBracketController.ScheduleMatch),Permissions.ManageMatches)]
    [InlineData(nameof(TournamentBracketController.GenerateBracket),Permissions.ManageTournaments)]
    public void MutationsRequireCurrentOperationalPermission(string action,string permission) =>
        Assert.Equal(permission,typeof(TournamentBracketController).GetMethod(action)!.GetCustomAttribute<AuthorizeAttribute>()!.Policy);

    [Theory]
    [InlineData(nameof(TournamentBracketController.StartMatch), "/api/staff/matches/{id:int}/start")]
    [InlineData(nameof(TournamentBracketController.RecordResult), "/api/staff/matches/{id:int}/result")]
    public void StaffMatchLifecycleRoutesRemainCompatible(string action, string staffRoute)
    {
        var routes = typeof(TournamentBracketController).GetMethod(action)!
            .GetCustomAttributes<HttpPostAttribute>()
            .Select(route => route.Template)
            .OfType<string>()
            .ToArray();

        Assert.Contains(staffRoute, routes);
        Assert.Contains(routes, route => route.Contains("matches/{id:int}"));
    }

    [Fact]
    public async Task ExplicitUnapprovedPolicyRemainsFailClosed()
    {
        var policy=new UnapprovedRankedMatchRatingPolicy();
        Assert.Null(policy.PolicyId);
        Assert.Null(await policy.CalculateAsync(new(1,1,1,2,1,[])));
    }

    [Theory]
    [InlineData(RankSeasonStatus.ACTIVE)]
    [InlineData(RankSeasonStatus.CLOSING)]
    [InlineData(RankSeasonStatus.CLOSED)]
    public async Task ManualEloNeverBypassesSeasonProvenance(RankSeasonStatus status)
    {
        await using var context=new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var now=DateTime.UtcNow;
        var season=new RankSeason(1,1,"Test",now.AddDays(-1),now.AddDays(1),now);
        for(var step=1;step<=(int)status;step++) season.TransitionTo((RankSeasonStatus)step,now);
        context.RankSeasons.Add(season);
        context.UserSportRanks.Add(new(1,1){RatingPoints=350,RankTier=RankTier.GOLD});
        await context.SaveChangesAsync();
        await Assert.ThrowsAsync<ConflictException>(()=>new UserSportRankService(new UserSportRankRepository(context)).ApplyEloChangeAsync(1,1,32));
        Assert.Equal(350,(await context.UserSportRanks.SingleAsync()).RatingPoints);
        if(status!=RankSeasonStatus.ACTIVE)
            await Assert.ThrowsAsync<ConflictException>(()=>new UserSportRankService(new UserSportRankRepository(context)).CreateUserSportRankAsync(2,1));
    }
}
