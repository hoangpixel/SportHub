using SportHub.API.Domain.Tournament;
using Xunit;

namespace SportHub.API.Tests;

public sealed class TournamentEngineTests
{
    [Theory]
    [InlineData(3, 1, 3, 0)]
    [InlineData(4, 1, 6, 0)]
    [InlineData(5, 1, 10, 0)]
    [InlineData(6, 2, 6, 4)]
    [InlineData(7, 2, 9, 4)]
    [InlineData(8, 2, 12, 4)]
    [InlineData(9, 3, 9, 3)]
    [InlineData(10, 3, 12, 3)]
    [InlineData(11, 3, 15, 3)]
    [InlineData(12, 3, 18, 3)]
    [InlineData(16, 4, 24, 7)]
    [InlineData(24, 6, 36, 15)]
    [InlineData(32, 8, 48, 15)]
    public void SchedulesAndAdvancesSupportedTeamCounts(int count, int groups, int matches, int knockout)
    {
        var plan = TournamentEngine.Create(Teams(count));
        Assert.Equal(groups, plan.Groups.Count);
        Assert.Equal(matches, plan.Groups.Sum(group => group.Matches.Count));
        foreach (var group in plan.Groups)
        {
            Assert.Equal(group.Matches.Count, group.Matches.Select(match =>
                (Math.Min(match.HomeTeamId, match.AwayTeamId), Math.Max(match.HomeTeamId, match.AwayTeamId))).Distinct().Count());
            Assert.All(group.Matches.GroupBy(match => match.Round), round =>
                Assert.Equal(round.Count() * 2, round.SelectMany(match => new[] { match.HomeTeamId, match.AwayTeamId }).Distinct().Count()));
        }
        Assert.Equal(knockout, Advance(plan).Count);
    }

    [Fact]
    public void SupportsFourGroupsAndOptionalPlacementMatches()
    {
        var twelve = TournamentEngine.Create(Teams(12), new(TwelveTeams: TwelveTeamMode.FourGroups));
        Assert.Equal(new[] { 3, 3, 3, 3 }, twelve.Groups.Select(group => group.Teams.Count));
        Assert.Equal(7, Advance(twelve).Count);
        var five = TournamentEngine.Create(Teams(5), new(HasFinal: true, HasThirdPlace: true));
        var playoffs = Advance(five);
        Assert.Equal(2, playoffs.Count);
        Assert.Equal(new BracketSlot.Entrant(1), playoffs[0].Home);
        Assert.Equal(new BracketSlot.Entrant(3), Assert.Single(playoffs, match => match.IsThirdPlace).Home);
    }

    [Fact]
    public void PenaltiesAdvanceWinnersAndLosersToTheirCorrectMatches()
    {
        var plan = TournamentEngine.Create(Teams(4), new(FourTeams: FourTeamMode.Knockout));
        var semis = TournamentEngine.ResolveBracket(plan.Bracket, new Dictionary<int, MatchScore>());
        Assert.Equal(2, semis.Count);
        Assert.Throws<ArgumentException>(() => TournamentEngine.DecideKnockout(semis[0], new(1, 1)));
        Assert.Throws<ArgumentException>(() => TournamentEngine.DecideKnockout(semis[0], new(1, 1, 4, 4)));
        var scores = new Dictionary<int, MatchScore> { [semis[0].Id] = new(1, 1, 4, 5), [semis[1].Id] = new(2, 0) };
        var resolved = TournamentEngine.ResolveBracket(plan.Bracket, scores).ToDictionary(match => match.Id);
        var final = resolved[Assert.Single(plan.Bracket, node => node.Round == 2 && !node.IsThirdPlace).Id];
        var bronze = resolved[Assert.Single(plan.Bracket, node => node.IsThirdPlace).Id];
        Assert.Equal((semis[0].AwayTeamId, semis[1].HomeTeamId), (final.HomeTeamId, final.AwayTeamId));
        Assert.Equal((semis[0].HomeTeamId, semis[1].AwayTeamId), (bronze.HomeTeamId, bronze.AwayTeamId));
    }

    [Fact]
    public void RanksThreeWayTieUsingHeadToHeadGoals()
    {
        var group = Assert.Single(TournamentEngine.Create(Teams(3)).Groups);
        var scores = group.Matches.ToDictionary(match => match.Id, match =>
        {
            var (winner, goals) = (Math.Min(match.HomeTeamId, match.AwayTeamId), Math.Max(match.HomeTeamId, match.AwayTeamId)) switch
            {
                (1, 2) => (1, 3),
                (2, 3) => (2, 2),
                _ => (3, 1)
            };
            return match.HomeTeamId == winner ? new MatchScore(goals, goals - 1) : new MatchScore(goals - 1, goals);
        });
        var standings = StandingsCalculator.Rank(group, scores);
        Assert.All(standings, row => Assert.Equal(3, row.Points));
        Assert.Equal(new[] { 2, 1, 3 }, standings.Select(row => row.Team.Id));
    }

    [Fact]
    public void GdFirstCanReverseHeadToHeadOrder()
    {
        var plan = TournamentEngine.Create(Teams(4));
        var group = Assert.Single(plan.Groups);
        var results = new Dictionary<(int, int), (int, int)>
        {
            [(1, 2)] = (1, 0), [(1, 3)] = (0, 1), [(1, 4)] = (1, 0),
            [(2, 3)] = (5, 0), [(2, 4)] = (2, 0), [(3, 4)] = (0, 0)
        };
        var scores = group.Matches.ToDictionary(match => match.Id, match =>
        {
            var low = Math.Min(match.HomeTeamId, match.AwayTeamId);
            var high = Math.Max(match.HomeTeamId, match.AwayTeamId);
            var (a, b) = results[(low, high)];
            return match.HomeTeamId == low ? new MatchScore(a, b) : new MatchScore(b, a);
        });
        Assert.Equal(1, StandingsCalculator.Rank(group, scores)[0].Team.Id);
        Assert.Equal(2, StandingsCalculator.Rank(group, scores, TieBreakerMode.GdFirst)[0].Team.Id);
    }

    [Fact]
    public void UnevenGroupsExcludeResultsAgainstLastPlaceForRunnerUpComparison()
    {
        var plan = TournamentEngine.Create(Teams(10));
        var large = plan.Groups.Single(group => group.Teams.Count == 4);
        var small = plan.Groups.First(group => group.Teams.Count == 3);
        var bottom = large.Teams.MaxBy(team => team.DrawLot)!.Id;
        var winner = small.Teams.MinBy(team => team.DrawLot)!.Id;
        var runner = small.Teams.OrderBy(team => team.DrawLot).ElementAt(1).Id;
        var scores = plan.Groups.SelectMany(group => group.Matches)
            .ToDictionary(match => match.Id, _ => new MatchScore(0, 0));
        foreach (var match in large.Matches.Where(match => match.HomeTeamId == bottom || match.AwayTeamId == bottom))
            scores[match.Id] = match.HomeTeamId == bottom ? new(0, 5) : new(5, 0);
        foreach (var match in small.Matches)
        {
            var expectedWinner = match.HomeTeamId == winner || match.AwayTeamId == winner ? winner : runner;
            scores[match.Id] = match.HomeTeamId == expectedWinner ? new(1, 0) : new(0, 1);
        }
        var largeRunner = StandingsCalculator.Rank(large, scores)[1].Team.Id;
        var qualifiers = TournamentEngine.Advance(plan, scores).Where(node => node.Round == 1)
            .SelectMany(node => new[] { node.Home, node.Away }).OfType<BracketSlot.Entrant>().Select(slot => slot.TeamId);
        Assert.Contains(runner, qualifiers);
        Assert.DoesNotContain(largeRunner, qualifiers);
    }

    [Fact]
    public void RanksEqualDrawsUsingFairPlayAndDrawLots()
    {
        var group = Assert.Single(TournamentEngine.Create(Teams(3)).Groups);
        var scores = group.Matches.ToDictionary(match => match.Id, match => new MatchScore(0, 0,
            HomeCards: match.HomeTeamId == 1 ? new Cards(DirectRed: 1) : null,
            AwayCards: match.AwayTeamId == 1 ? new Cards(DirectRed: 1) : null));
        var standings = StandingsCalculator.Rank(group, scores);
        Assert.All(standings, row => Assert.Equal(2, row.Points));
        Assert.Equal(new[] { 2, 3, 1 }, standings.Select(row => row.Team.Id));
    }

    [Fact]
    public void AdditionalSportsmanshipPenaltiesReduceFairPlayAndAffectStandings()
    {
        var group = Assert.Single(TournamentEngine.Create(Teams(3)).Groups);
        var scores = group.Matches.ToDictionary(match => match.Id, match => new MatchScore(0, 0,
            HomeCards: match.HomeTeamId == 1 ? new Cards(Yellow: 1) : null,
            AwayCards: match.AwayTeamId == 1 ? new Cards(Yellow: 1) : null,
            HomeSportsmanshipPenalty: match.HomeTeamId == 2 ? 3 : 0,
            AwaySportsmanshipPenalty: match.AwayTeamId == 2 ? 3 : 0));

        var standings = StandingsCalculator.Rank(group, scores);

        Assert.Equal(-2, standings.Single(row => row.Team.Id == 1).FairPlay);
        Assert.Equal(-6, standings.Single(row => row.Team.Id == 2).FairPlay);
        Assert.Equal(0, standings.Single(row => row.Team.Id == 3).FairPlay);
        Assert.Equal(new[] { 3, 1, 2 }, standings.Select(row => row.Team.Id));
    }

    private static Team[] Teams(int count) => Enumerable.Range(1, count).Select(id => new Team(id, id, id)).ToArray();

    private static IReadOnlyList<BracketNode> Advance(TournamentPlan plan)
    {
        return TournamentEngine.Advance(plan,
            plan.Groups.SelectMany(group => group.Matches).ToDictionary(match => match.Id, _ => new MatchScore(0, 0)));
    }
}
