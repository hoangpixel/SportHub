using Microsoft.Extensions.DependencyInjection;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

public sealed class RankSeasonFinalizeDomainTests
{
    private static readonly DateTime Now = new(2026, 11, 15, 1, 2, 3, DateTimeKind.Utc);
    private static UserSportRank Rank(int user, int rating, int sport = 1) => new(user, sport)
    {
        RatingPoints = rating, RankTier = RankTierCalculator.Calculate(rating),
        RankedMatches = 7, Wins = 4, Losses = 2, Draws = 1,
        UpdatedAt = Now.AddDays(-1)
    };

    [Theory]
    [InlineData(350, 175)]
    [InlineData(351, 175)]
    [InlineData(400, 200)]
    [InlineData(1000, 500)]
    [InlineData(0, 0)]
    [InlineData(-351, -176)]
    [InlineData(-1, -1)]
    [InlineData(int.MinValue, -1073741824)]
    [InlineData(int.MaxValue, 1073741823)]
    public void SnapshotPrecedesResetAndRetainsEveryOriginalValue(int finalRating, int nextRating)
    {
        var rank = Rank(1, finalRating);
        var plan = SeasonFinalizationPlan.Create(1, 1, [rank], Now);
        var snapshot = Assert.Single(plan.Snapshots);
        Assert.Equal(finalRating, rank.RatingPoints);
        Assert.Equal(Now.AddDays(-1), rank.UpdatedAt);
        Assert.Equal(finalRating, snapshot.FinalRating);
        Assert.Equal(rank.RankTier, snapshot.FinalTier);
        Assert.Equal((7, 4, 2, 1), (snapshot.RankedMatches, snapshot.Wins, snapshot.Losses, snapshot.Draws));
        Assert.Equal(nextRating, snapshot.NextSeasonInitialRating);
        plan.ApplyResets();
        Assert.Equal(nextRating, rank.RatingPoints);
        Assert.Equal(RankTierCalculator.Calculate(nextRating), rank.RankTier);
        Assert.Equal((0, 0, 0, 0), (rank.RankedMatches, rank.Wins, rank.Losses, rank.Draws));
        Assert.Equal(Now, rank.UpdatedAt);
        Assert.Equal(finalRating, snapshot.FinalRating);
        Assert.Equal((7, 4, 2, 1), (snapshot.RankedMatches, snapshot.Wins, snapshot.Losses, snapshot.Draws));
    }

    [Fact]
    public void PositionsUseRatingThenUserIdWithNoTop50Limit()
    {
        var ranks = Enumerable.Range(1, 65).Reverse().Select(id => Rank(id, id == 65 ? 1000 : 351)).ToList();
        var snapshots = SeasonFinalizationPlan.Create(1, 1, ranks, Now).Snapshots;
        Assert.Equal(65, snapshots.Count);
        Assert.Equal(new[] { 65 }.Concat(Enumerable.Range(1, 64)), snapshots.Select(s => s.UserId));
        Assert.Equal(Enumerable.Range(1, 65), snapshots.Select(s => s.FinalPosition));
        Assert.All(ranks.Where(r => r.UserId != 65), rank => Assert.Equal(351, rank.RatingPoints));
    }

    [Fact]
    public void InvalidInputsDoNotPartiallyResetAnyRank()
    {
        var rank = Rank(1, 351);
        Assert.Throws<ArgumentException>(() => SeasonFinalizationPlan.Create(1, 1, [rank, Rank(2, 500, 2)], Now));
        Assert.Throws<ArgumentException>(() => SeasonFinalizationPlan.Create(1, 1, [rank, Rank(1, 500)], Now));
        var invalid = Rank(2, 500);
        invalid.Wins = -1;
        Assert.Throws<ArgumentOutOfRangeException>(() => SeasonFinalizationPlan.Create(1, 1, [rank, invalid], Now));
        Assert.Equal(351, rank.RatingPoints);
        Assert.Equal(7, rank.RankedMatches);
        Assert.Throws<ArgumentException>(() => SeasonFinalizationPlan.Create(1, 1, [rank], DateTime.SpecifyKind(Now, DateTimeKind.Unspecified)));
    }

    [Fact]
    public void EmptySportHasNoInventedRankOrSnapshot()
    {
        var plan = SeasonFinalizationPlan.Create(1, 1, [], Now);
        plan.ApplyResets();
        Assert.Empty(plan.Snapshots);
    }

    [Fact]
    public async Task RuntimeRegistrationAlwaysBlocksUntilPhase3ImplementsMatchCompletion()
    {
        using var provider = new ServiceCollection().AddRankSeasonFinalization().BuildServiceProvider();
        using var scope = provider.CreateScope();
        var gate = scope.ServiceProvider.GetRequiredService<ISeasonMatchCompletionGate>();
        Assert.IsType<UnavailableSeasonMatchCompletionGate>(gate);
        Assert.False(await gate.IsCompleteAsync(new(1, 1, Now, Now.AddDays(1), 3)));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await gate.IsCompleteAsync(new(1, 1, Now, Now.AddDays(1), 3), canceled.Token));
    }
}
