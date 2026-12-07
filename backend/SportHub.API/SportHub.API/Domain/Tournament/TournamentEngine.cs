namespace SportHub.API.Domain.Tournament;

public static class TournamentEngine
{
    public static bool Supports(int count) => count is >= 3 and <= 12 or 16 or 24 or 32;

    public static TournamentPlan Create(IEnumerable<Team> entrants, TournamentOptions? options = null)
    {
        options ??= new();
        var teams = entrants.OrderBy(team => team.Seed).ThenBy(team => team.Id).ToArray();
        if (teams.Select(team => team.Id).Distinct().Count() != teams.Length)
        {
            throw new ArgumentException("Team IDs must be unique.", nameof(entrants));
        }
        if (teams.Length == 4 && options.FourTeams == FourTeamMode.Knockout)
        {
            return new([], BuildBracket([teams[0], teams[3], teams[1], teams[2]], 1, true), options);
        }
        var groupCount = teams.Length switch
        {
            >= 3 and <= 5 => 1,
            >= 6 and <= 8 => 2,
            12 when options.TwelveTeams == TwelveTeamMode.FourGroups => 4,
            >= 9 and <= 12 => 3,
            16 or 24 or 32 => teams.Length / 4,
            _ => throw new ArgumentException("Supported team counts are 3 through 12, 16, 24, and 32.", nameof(entrants))
        };
        var missingLots = teams.Where(team => team.DrawLot is null).Select(team => team.Id).ToArray();
        Random.Shared.Shuffle(missingLots);
        var lots = missingLots
            .Select((
            id,
            index) => (id, index))
            .ToDictionary(row => row.id, row => row.index);
        var groups = Enumerable.Range(0, groupCount).Select(_ => new List<Team>()).ToArray();
        for (var index = 0; index < teams.Length; index++)
        {
            var group = index % groupCount;
            if (index / groupCount % 2 != 0)
            {
                group = groupCount - 1 - group;
            }
            var team = teams[index];
            groups[group].Add(team.DrawLot.HasValue ? team : team with { DrawLot = lots[team.Id] });
        }

        var nextId = 1;
        return new(groups.Select((group, index) =>
        {
            var name = $"Group {(char)('A' + index)}";
            return new TournamentGroup(name, group.ToArray(), RoundRobin(group, name, ref nextId));
        }).ToArray(), [], options);
    }

    private static Match[] RoundRobin(IReadOnlyList<Team> teams, string name, ref int nextId)
    {
        var rotation = teams.Select(team => (int?)team.Id).ToList();
        if (rotation.Count % 2 != 0)
        {
            rotation.Add(null);
        }
        var matches = new List<Match>();
        for (var round = 1; round < rotation.Count; round++)
        {
            for (var index = 0; index < rotation.Count / 2; index++)
            {
                var home = rotation[index];
                var away = rotation[rotation.Count - 1 - index];
                if (home.HasValue && away.HasValue)
                {
                    matches.Add(new(nextId++, MatchStage.Group, round, home.Value, away.Value, name));
                }
            }
            var last = rotation[^1];
            rotation.RemoveAt(rotation.Count - 1);
            rotation.Insert(1, last);
        }
        return matches.ToArray();
    }

    public static IReadOnlyList<BracketNode> Advance(
        TournamentPlan plan,
        IReadOnlyDictionary<int, MatchScore> scores)
    {
        var groups = plan.Groups;
        if (groups.Count == 0)
        {
            return plan.Bracket;
        }
        if (groups.SelectMany(group => group.Matches).Any(match => !scores.ContainsKey(match.Id)))
        {
            throw new InvalidOperationException("All group matches must have results before advancement.");
        }
        var standings = groups
            .Select(group => StandingsCalculator.Rank(
            group,
            scores,
            plan.Options.TieBreaker))
            .ToArray();
        var placements = groups
            .Select((group, index) => (group.Name, Rows: standings[index]))
            .ToDictionary(group => group.Name, group => (IReadOnlyList<int>)group.Rows
                .Select(row => row.Team.Id)
                .ToArray());
        int[] best = groups.Count == 3 ? StandingsCalculator.BestPlaced(groups, standings, scores, 2, 1)
            : groups.Sum(group => group.Teams.Count) == 24 ? StandingsCalculator.BestPlaced(
                groups,
                standings,
                scores,
                3,
                4) : [];
        return Advance(plan, placements, best);
    }

    private static IReadOnlyList<BracketNode> Advance(
        TournamentPlan plan,
        IReadOnlyDictionary<string, IReadOnlyList<int>> groupPlacements,
        IReadOnlyList<int>? bestPlacedTeamIds = null)
    {
        var groups = plan.Groups;
        if (groups.Count == 0)
        {
            return plan.Bracket;
        }
        var matches = groups.SelectMany(group => group.Matches).ToArray();
        var standings = groups
            .Select(group =>
        {
            if (!groupPlacements.TryGetValue(group.Name, out var placements) ||
                !placements.Order().SequenceEqual(group.Teams.Select(team => team.Id).Order()))
            {
                throw new ArgumentException($"Provide the complete finishing order for {group.Name}.", nameof(groupPlacements));
            }
            var teams = group.Teams.ToDictionary(team => team.Id);
            return placements.Select(id => teams[id]).ToArray();
        })
            .ToArray();
        var nextId = matches.Max(match => match.Id) + 1;
        var size = groups.Sum(group => group.Teams.Count);

        if (groups.Count == 1)
        {
            var places = standings[0];
            var playoffs = new List<BracketNode>();
            if (size is 3 or 5 && plan.Options.HasFinal)
            {
                playoffs.Add(new(
                    nextId++,
                    1,
                    new BracketSlot.Entrant(places[0].Id),
                    new BracketSlot.Entrant(places[1].Id)));
            }
            if (size == 5 && plan.Options.HasThirdPlace)
            {
                playoffs.Add(new(
                    nextId,
                    1,
                    new BracketSlot.Entrant(places[2].Id),
                    new BracketSlot.Entrant(places[3].Id),
                    true));
            }
            return playoffs;
        }
        if (groups.Count == 2)
        {
            return BuildBracket([standings[0][0], standings[1][1], standings[1][0], standings[0][1]], nextId, true);
        }
        var winners = standings.Select(group => group[0]).ToArray();
        if (groups.Count == 3)
        {
            var runnerUp = SelectBestPlaced(1, 1)[0];
            var sameGroup = Array.FindIndex(standings, group => group[1].Id == runnerUp.Id);
            var opponent = (sameGroup + 1) % winners.Length;
            return BuildBracket(
                [winners[opponent], runnerUp, .. winners.Where((
                _,
                index) => index != opponent)],
                nextId,
                false);
        }
        var runnersUp = standings.Select(group => group[1]).ToArray();
        var opponents = size == 24
            ? runnersUp.Concat(SelectBestPlaced(2, 4)).ToArray()
            : runnersUp;
        var topSeeds = size == 24 ? winners.Concat(opponents.Take(2)).ToArray() : winners;
        if (size == 24)
        {
            opponents = opponents.Skip(2).ToArray();
        }
        var groupByTeam = groups.SelectMany(group => group.Teams.Select(team => (team.Id, group.Name)))
            .ToDictionary(row => row.Id, row => row.Name);
        var used = new bool[opponents.Length];
        var pairings = new Team[topSeeds.Length * 2];
        if (!Pair(0))
        {
            throw new InvalidOperationException("Could not pair qualifiers from different groups.");
        }
        return BuildBracket(pairings, nextId, false);

        Team[] SelectBestPlaced(int position, int count)
        {
            var candidates = standings.ToDictionary(group => group[position].Id, group => group[position]);
            if (bestPlacedTeamIds is null || bestPlacedTeamIds.Count != count
                ||
                bestPlacedTeamIds
                    .Distinct()
                    .Count() != count
                || bestPlacedTeamIds.Any(id => !candidates.ContainsKey(id)))
            {
                throw new ArgumentException("Provide the qualifying teams at the required group position.", nameof(bestPlacedTeamIds));
            }
            return bestPlacedTeamIds.Select(id => candidates[id]).ToArray();
        }

        bool Pair(int index)
        {
            if (index == topSeeds.Length)
            {
                return true;
            }
            for (var offset = 1; offset <= opponents.Length; offset++)
            {
                var candidate = (index + offset) % opponents.Length;
                if (used[candidate] || groupByTeam[topSeeds[index].Id] == groupByTeam[opponents[candidate].Id])
                {
                    continue;
                }
                used[candidate] = true;
                pairings[2 * index] = topSeeds[index];
                pairings[2 * index + 1] = opponents[candidate];
                if (Pair(index + 1))
                {
                    return true;
                }
                used[candidate] = false;
            }
            return false;
        }
    }

    private static IReadOnlyList<BracketNode> BuildBracket(
        IReadOnlyList<Team> teams,
        int nextId,
        bool thirdPlace)
    {
        var nodes = new List<BracketNode>();
        BracketSlot[] slots = teams
            .Select(team => (BracketSlot)new BracketSlot.Entrant(team.Id))
            .ToArray();
        for (var round = 1; slots.Length > 1; round++)
        {
            var winners = new BracketSlot[slots.Length / 2];
            for (var index = 0; index < winners.Length; index++)
            {
                var node = new BracketNode(nextId++, round, slots[2 * index], slots[2 * index + 1]);
                nodes.Add(node);
                winners[index] = new BracketSlot.Winner(node.Id);
            }
            if (thirdPlace && winners.Length == 1)
            {
                var semis = slots.Cast<BracketSlot.Winner>().ToArray();
                nodes.Add(new(
                    nextId++,
                    round,
                    new BracketSlot.Loser(semis[0].MatchId),
                    new BracketSlot.Loser(semis[1].MatchId),
                    true));
            }
            slots = winners;
        }
        return nodes;
    }

    public static IReadOnlyList<Match> ResolveBracket(
        IReadOnlyList<BracketNode> nodes,
        IReadOnlyDictionary<int, MatchScore> scores)
    {
        var outcomes = new Dictionary<int, KnockoutResult>();
        var matches = new List<Match>();
        foreach (var node in nodes.OrderBy(node => node.Round).ThenBy(node => node.Id))
        {
            var home = Resolve(node.Home);
            var away = Resolve(node.Away);
            if (!home.HasValue || !away.HasValue)
            {
                if (scores.ContainsKey(node.Id))
                {
                    throw new InvalidOperationException("Knockout participants are not yet known.");
                }
                continue;
            }
            var match = new Match(node.Id, MatchStage.Knockout, node.Round, home.Value, away.Value);
            matches.Add(match);
            if (scores.TryGetValue(node.Id, out var score))
            {
                outcomes.Add(node.Id, DecideKnockout(match, score));
            }
        }
        return matches;

        int? Resolve(BracketSlot slot) => slot switch
        {
            BracketSlot.Entrant entrant => entrant.TeamId,
            BracketSlot.Winner winner when outcomes.TryGetValue(winner.MatchId, out var result) => result.WinnerTeamId,
            BracketSlot.Loser loser when outcomes.TryGetValue(loser.MatchId, out var result) => result.LoserTeamId,
            _ => null
        };
    }

    public static KnockoutResult DecideKnockout(Match match, MatchScore score)
    {
        if (match.Stage != MatchStage.Knockout)
        {
            throw new ArgumentException("A knockout match is required.", nameof(match));
        }
        ValidateKnockoutScore(score);
        var homeWon = score.Home == score.Away ? score.PenaltiesHome > score.PenaltiesAway : score.Home > score.Away;
        return homeWon ? new(match.HomeTeamId, match.AwayTeamId) : new(match.AwayTeamId, match.HomeTeamId);
    }

    private static void ValidateKnockoutScore(MatchScore score)
    {
        if (score.Home < 0 || score.Away < 0 || score.HomeSportsmanshipPenalty < 0 || score.AwaySportsmanshipPenalty < 0
            || score.HomeCards?.IsValid == false || score.AwayCards?.IsValid == false)
        {
            throw new ArgumentException("Scores and card counts must be nonnegative.", nameof(score));
        }
        if (score.Home == score.Away)
        {
            if (score.PenaltiesHome is null or < 0
                || score.PenaltiesAway is null or < 0
                || score.PenaltiesHome == score.PenaltiesAway)
            {
                throw new ArgumentException("A tied knockout match requires a decisive penalty shootout.", nameof(score));
            }
        }
        else if (score.PenaltiesHome.HasValue || score.PenaltiesAway.HasValue)
        {
            throw new ArgumentException("Penalties apply only to tied knockout matches.", nameof(score));
        }
    }
}
