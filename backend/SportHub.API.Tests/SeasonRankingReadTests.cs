using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using SportHub.API.Controllers;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SeasonRankingReadTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData("  Mùa thu  ", "Mùa thu")]
    [InlineData(" 5 ", "5")]
    [InlineData("%_!' OR 1=1 --", "%_!' OR 1=1 --")]
    public void SeasonSearchNormalizesWithoutInterpretingWildcards(string? input, string? expected)
        => Assert.Equal(expected, SeasonRankingReader.NormalizeSeasonSearch(input));

    [Fact]
    public void SeasonSearchHasBoundedInputAndRemainsAnOptionalPublicGet()
    {
        Assert.Equal(new string('a',150),SeasonRankingReader.NormalizeSeasonSearch(new string('a',150)));
        Assert.Throws<ArgumentException>(()=>SeasonRankingReader.NormalizeSeasonSearch(new string('a',151)));
        var method=typeof(SeasonRankingsController).GetMethod(nameof(SeasonRankingsController.Seasons))!;
        Assert.NotNull(method.GetCustomAttribute<Microsoft.AspNetCore.Mvc.HttpGetAttribute>());
        Assert.Null(method.GetCustomAttribute<AuthorizeAttribute>());
        var search=method.GetParameters().Single(p=>p.Name=="search");
        Assert.True(search.IsOptional);Assert.Null(search.DefaultValue);
    }
    private static readonly DateTime Now = new(2026, 11, 16, 0, 0, 0, DateTimeKind.Utc);
    private static (RankSeason, UserSportRank, UserSeasonEnrollment) Carry()
    {
        var season = new RankSeason(3, 2, "Carry baseline", Now.AddDays(-1), Now.AddDays(1), Now);
        typeof(RankSeason).GetProperty(nameof(RankSeason.Id))!.SetValue(season, 12);
        var rank = new UserSportRank(4, 3) { Id=10, RatingPoints=320, RankTier=RankTier.GOLD, RankedMatches=20, Wins=10, Losses=8, Draws=2 };
        var enrollment = new UserSeasonEnrollment(12, 2, rank, SeasonEnrollmentSource.LEGACY_CARRY_FORWARD, Now);
        season.ActivateWithEnrollments(Now);
        return (season, rank, enrollment);
    }
    [Fact]
    public void SeasonCountersSubtractEveryCumulativeBaseline()
    {
        var (s,r,e)=Carry();r.RankedMatches+=4;r.Wins+=2;r.Losses++;r.Draws++;
        var dto=SeasonRankingReader.Current(s,r,e,6);
        Assert.Equal((4,2,1,1),(dto.RankedMatches,dto.Wins,dto.Losses,dto.Draws));
        Assert.Equal(6,dto.Position);Assert.Null(dto.NextSeasonInitialRating);
    }
    [Fact]
    public void MissingOrWrongIdentityCannotBecomeZeroSeasonStatistics()
    {
        var (s,r,e)=Carry();Assert.Throws<InvalidOperationException>(()=>SeasonRankingReader.Current(s,r,null,1));
        r.SportId=9;Assert.Throws<InvalidOperationException>(()=>SeasonRankingReader.Current(s,r,e,1));
    }
    [Fact]
    public void RegressedCountersOrTierFailSafe()
    {
        var (s,r,e)=Carry();r.Wins--;r.RankedMatches--;
        Assert.Throws<InvalidOperationException>(()=>SeasonRankingReader.Current(s,r,e,1));
        r.Wins++;r.RankedMatches++;r.RankTier=RankTier.IRON;
        Assert.Throws<InvalidOperationException>(()=>SeasonRankingReader.Current(s,r,e,1));
    }
    [Fact]
    public void ClosingIsProvisionalAndTerminalStatesCannotUseLiveRank()
    {
        var (s,r,e)=Carry();s.TransitionTo(RankSeasonStatus.CLOSING,Now.AddDays(1));
        Assert.Null(SeasonRankingReader.Current(s,r,e,1).NextSeasonInitialRating);
        s.TransitionTo(RankSeasonStatus.VOIDED,Now.AddDays(1));
        Assert.Throws<InvalidOperationException>(()=>SeasonRankingReader.Current(s,r,e,1));
    }
    [Fact]
    public void SnapshotUsesStoredPositionAndResetBaseline()
    {
        var r=new UserSeasonRankResult(12,4,321,RankTier.GOLD,61,4,2,1,1,Now);
        var dto=SeasonRankingReader.Final(r);Assert.Equal(61,dto.Position);Assert.Equal(160,dto.NextSeasonInitialRating);Assert.Equal(321,dto.RatingPoints);
    }
    [Fact]
    public void PrivateHistoryRequiresAuthenticationAndHasNoArbitraryUserId()
    {
        var method=typeof(SeasonRankingsController).GetMethod(nameof(SeasonRankingsController.Mine))!;
        Assert.NotNull(method.GetCustomAttribute<AuthorizeAttribute>());
        Assert.DoesNotContain(method.GetParameters(),p=>p.Name=="userId");
        Assert.Empty(typeof(SeasonRankingsController).GetMethods().SelectMany(m=>m.GetCustomAttributes<Microsoft.AspNetCore.Mvc.HttpPostAttribute>()));
    }
}
