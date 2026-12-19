namespace SportHub.API.Domain.Tournament;

public static class StandingsCalculator
{
    public static IReadOnlyList<GroupStanding> Rank(
        TournamentGroup group,
        IReadOnlyDictionary<int, MatchScore> scores,
        TieBreakerMode mode = TieBreakerMode.H2hFirst)
    {
        var played = group.Matches.Where(match => scores.ContainsKey(match.Id)).ToArray();
        foreach (var match in played)
        {
            var score = scores[match.Id];
            if (score.Home < 0
                || score.Away < 0
                || score.HomeSportsmanshipPenalty < 0
                || score.AwaySportsmanshipPenalty < 0
                || score.HomeCards?.IsValid == false
                || score.AwayCards?.IsValid == false
                || score.PenaltiesHome.HasValue
                || score.PenaltiesAway.HasValue)
            {
                throw new ArgumentException("Invalid group match score.", nameof(scores));
            }
        }

        return group.Teams
            .Select(team => Calculate(team, played, scores))
            .GroupBy(row => row.Points)
            .OrderByDescending(tie => tie.Key)
            .SelectMany(tie =>
            {
                var tiedIds = tie.Select(row => row.Team.Id).ToHashSet();
                var headToHead = played
                    .Where(match => tiedIds.Contains(match.HomeTeamId)
                        && tiedIds.Contains(match.AwayTeamId))
                    .ToArray();
                var h2h = tie.ToDictionary(row => row.Team.Id, row => Calculate(row.Team, headToHead, scores));
                var ordered = mode == TieBreakerMode.GdFirst
                    ? tie
                        .OrderByDescending(row => row.GoalDifference)
                        .ThenByDescending(row => h2h[row.Team.Id].Points)
                    : tie.OrderByDescending(row => h2h[row.Team.Id].Points);
                ordered = ordered.ThenByDescending(row => h2h[row.Team.Id].GoalDifference)
                    .ThenByDescending(row => h2h[row.Team.Id].GoalsFor);
                if (mode == TieBreakerMode.H2hFirst)
                {
                    ordered = ordered.ThenByDescending(row => row.GoalDifference);
                }
                return ordered
                    .ThenByDescending(row => row.GoalsFor)
                    .ThenByDescending(row => row.FairPlay)
                    .ThenBy(row => row.Team.DrawLot ?? int.MaxValue)
                    .ThenBy(row => row.Team.Id);
            })
            .ToArray();
    }

    private static GroupStanding Calculate(
        Team team,
        IEnumerable<Match> matches,
        IReadOnlyDictionary<int, MatchScore> scores)
    {
        int wins = 0, draws = 0, losses = 0, goalsFor = 0, goalsAgainst = 0, fairPlay = 0;
        foreach (var match in matches)
        {
            var atHome = match.HomeTeamId == team.Id;
            if (!atHome && match.AwayTeamId != team.Id)
            {
                continue;
            }
            var score = scores[match.Id];
            var (scored, conceded, cards, sportsmanshipPenalty) = atHome
                ? (score.Home, score.Away, score.HomeCards, score.HomeSportsmanshipPenalty)
                : (score.Away, score.Home, score.AwayCards, score.AwaySportsmanshipPenalty);
            if (scored > conceded)
            {
                wins++;
            }
            else if (scored == conceded)
            {
                draws++;
            }
            else
            {
                losses++;
            }
            goalsFor += scored;
            goalsAgainst += conceded;
            fairPlay += (cards?.FairPlay ?? 0) - sportsmanshipPenalty;
        }

        return new(team, wins + draws + losses, wins, draws, losses, goalsFor, goalsAgainst, fairPlay);
    }

    internal static int[] BestPlaced(
        IReadOnlyList<TournamentGroup> groups,
        IReadOnlyList<GroupStanding>[] standings,
        IReadOnlyDictionary<int, MatchScore> scores,
        int position,
        int count)
    {
        var comparableSize = groups.Min(group => group.Teams.Count);
        return groups
            .Select((group, index) =>
        {
            var included = standings[index].Take(comparableSize).Select(row => row.Team.Id).ToHashSet();
            return Calculate(
                standings[index][position - 1].Team,
                group.Matches.Where(match => included.Contains(match.HomeTeamId)
                    && included.Contains(match.AwayTeamId)),
                scores);
        })
            .OrderByDescending(row => row.Points)
            .ThenByDescending(row => row.GoalDifference)
            .ThenByDescending(row => row.GoalsFor)
            .ThenByDescending(row => row.FairPlay)
            .ThenBy(row => row.Team.DrawLot ?? int.MaxValue)
            .ThenBy(row => row.Team.Id)
            .Take(count)
            .Select(row => row.Team.Id)
            .ToArray();
    }
}
