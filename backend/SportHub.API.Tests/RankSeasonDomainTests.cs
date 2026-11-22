using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class RankSeasonDomainTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static RankSeason Season(int sport = 1, int number = 1, int offset = 0) =>
        new(sport, number, "Test season", Start.AddDays(offset), Start.AddDays(offset + 30), Start);

    [Theory]
    [InlineData(350, 175)]
    [InlineData(351, 175)]
    [InlineData(400, 200)]
    [InlineData(1000, 500)]
    [InlineData(0, 0)]
    [InlineData(-1, -1)]
    [InlineData(int.MaxValue, 1073741823)]
    [InlineData(int.MinValue, -1073741824)]
    public void ResetUsesExactDecimalFloor(int final, int expected) =>
        Assert.Equal(expected, SeasonRatingCalculator.Calculate(final));

    public static IEnumerable<object[]> TierBoundaries()
    {
        var tiers = Enum.GetValues<RankTier>();
        yield return [int.MinValue, RankTier.IRON];
        yield return [0, RankTier.IRON];
        for (var i = 1; i < tiers.Length; i++)
        {
            yield return [i * 100 - 1, tiers[i - 1]];
            yield return [i * 100, tiers[i]];
        }
        yield return [int.MaxValue, RankTier.CHALLENGER];
    }

    [Theory]
    [MemberData(nameof(TierBoundaries))]
    public async Task ExistingEloServiceAndSeasonCalculationShareOriginalThresholds(int rating, RankTier expected)
    {
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var rank = new UserSportRank(1, 1)
        {
            User = new User { Id = 1, Username = "tier_test", Email = "tier@example.test" },
            Sport = new Sport { Id = 1, Name = "tier_test" }
        };
        context.UserSportRanks.Add(rank);
        await context.SaveChangesAsync();
        await new UserSportRankService(new UserSportRankRepository(context)).ApplyEloChangeAsync(1, 1, rating);
        Assert.Equal(expected, rank.RankTier);
        Assert.Equal(expected, RankTierCalculator.Calculate(rating));
        Assert.Equal(rating, rank.RatingPoints);
    }

    public static IEnumerable<object[]> Transitions() =>
        from current in Enum.GetValues<RankSeasonStatus>()
        from next in Enum.GetValues<RankSeasonStatus>()
        select new object[] { current, next, current == RankSeasonStatus.UPCOMING && next == RankSeasonStatus.ACTIVE ||
            current == RankSeasonStatus.ACTIVE && next == RankSeasonStatus.CLOSING ||
            current == RankSeasonStatus.CLOSING && next is RankSeasonStatus.CLOSED or RankSeasonStatus.VOIDED };

    [Theory]
    [MemberData(nameof(Transitions))]
    public void OnlyForwardAdjacentTransitionsAreAllowed(RankSeasonStatus current, RankSeasonStatus next, bool valid)
    {
        var season = Season();
        if(current!=RankSeasonStatus.UPCOMING)season.ActivateWithEnrollments(Start);
        if(current is RankSeasonStatus.CLOSING or RankSeasonStatus.CLOSED or RankSeasonStatus.VOIDED)season.TransitionTo(RankSeasonStatus.CLOSING,Start);
        if(current is RankSeasonStatus.CLOSED or RankSeasonStatus.VOIDED)season.TransitionTo(current,Start.AddDays(31));
        var version = season.Version;
        if (valid)
        {
            var changed=next==RankSeasonStatus.VOIDED?Start.AddDays(31):Start.AddDays(1);
            season.TransitionTo(next, changed);
            Assert.Equal(version + 1, season.Version);
            Assert.Equal(next == RankSeasonStatus.CLOSED ? Start.AddDays(1) : (DateTime?)null, season.ClosedAt);
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => season.TransitionTo(next, Start));
            Assert.Equal(current, season.Status);
            Assert.Equal(version, season.Version);
        }
    }

    [Fact]
    public void InvalidSeasonInputsAndNonUtcTimestampsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Season(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Season(number: 0));
        Assert.Throws<ArgumentException>(() => new RankSeason(1, 1, " ", Start, Start.AddDays(1), Start));
        Assert.Throws<ArgumentException>(() => new RankSeason(1, 1, new string('x', 151), Start, Start.AddDays(1), Start));
        Assert.Throws<ArgumentException>(() => new RankSeason(1, 1, "Test", Start, Start, Start));
        Assert.Throws<ArgumentException>(() => new RankSeason(1, 1, "Test", Start.AddDays(1), Start, Start));
        Assert.Throws<ArgumentException>(() => new RankSeason(1, 1, "Test", DateTime.SpecifyKind(Start, DateTimeKind.Unspecified), Start.AddDays(1), Start));
        Assert.Throws<ArgumentException>(() => Season().TransitionTo(RankSeasonStatus.ACTIVE, Start.ToLocalTime()));
    }

    [Fact]
    public void OverlapsIncludeContainmentButAllowAdjacentAndDifferentSports()
    {
        var existing = Season();
        Assert.Throws<InvalidOperationException>(() => RankSeasonRules.ValidateNewSeason(Season(number: 2, offset: 1), [existing]));
        Assert.Throws<InvalidOperationException>(() => RankSeasonRules.ValidateNewSeason(Season(number: 2, offset: -1), [existing]));
        Assert.Throws<InvalidOperationException>(() => RankSeasonRules.ValidateNewSeason(Season(number: 1, offset: 30), [existing]));
        Assert.Throws<InvalidOperationException>(() => RankSeasonRules.ValidateNewSeason(
            new(1, 2, "Contained", Start.AddDays(2), Start.AddDays(3), Start), [existing]));
        RankSeasonRules.ValidateNewSeason(Season(number: 2, offset: 30), [existing]);
        RankSeasonRules.ValidateNewSeason(Season(sport: 2), [existing]);
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(1, -1, 0, 0, 0)]
    [InlineData(1, 0, -1, 0, 0)]
    [InlineData(1, 0, 0, -1, 0)]
    [InlineData(1, 0, 0, 0, -1)]
    public void SnapshotRejectsInvalidPositionsAndCounters(int position, int matches, int wins, int losses, int draws) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new UserSeasonRankResult(1, 1, 351, RankTier.GOLD,
            position, matches, wins, losses, draws, Start));

    [Fact]
    public async Task SnapshotCannotBeOverwrittenThroughEfSavePaths()
    {
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var result = new UserSeasonRankResult(1, 1, 351, RankTier.GOLD, 1, 3, 1, 1, 1, Start);
        Assert.Equal(175, result.NextSeasonInitialRating);
        context.UserSeasonRankResults.Add(result);
        await context.SaveChangesAsync();
        context.Entry(result).Property(r => r.FinalRating).CurrentValue = 999;
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.SaveChangesAsync());
        Assert.Throws<InvalidOperationException>(() => context.SaveChanges());
    }
}
