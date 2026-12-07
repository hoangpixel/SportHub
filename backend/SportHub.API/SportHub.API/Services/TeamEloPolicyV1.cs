using SportHub.API.Enums;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed class TeamEloPolicyV1(IEloRatingService elo) : IRankedMatchRatingPolicy
{
    public const string Identity = "TEAM_ELO_AVG_FULL_DELTA_V1";
    public string PolicyId => Identity;

    public Task<IReadOnlyDictionary<int, int>?> CalculateAsync(
        MatchRatingInput input,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if ((input.WinnerId != input.Team1Id
            && input.WinnerId != input.Team2Id
            && (input.WinnerId.HasValue
            || input.Outcome != EloOutcome.Draw))
            || input.Team1Id == input.Team2Id
            || input.Players.Count == 0
            ||
            input.Players.Select(p => p.UserId).Distinct().Count() != input.Players.Count
            ||
            input.Players.Any(p => p.TournamentTeamId != input.Team1Id && p.TournamentTeamId != input.Team2Id))
        {
            throw new ArgumentException("Each selected participant must belong to exactly one match side.");
        }
        var a = input.Players.Where(p => p.TournamentTeamId == input.Team1Id).ToArray();
        var b = input.Players.Where(p => p.TournamentTeamId == input.Team2Id).ToArray();
        if (a.Length == 0 || b.Length == 0)
        {
            throw new ArgumentException("Both sides require selected participants.");
        }        // Decimal accumulation avoids int overflow and premature integer averaging.
        var averageA = a.Aggregate(0m, (sum, p) => sum + p.Rating) / a.Length;
        var averageB = b.Aggregate(0m, (sum, p) => sum + p.Rating) / b.Length;
        var outcome = input.Outcome ?? (input.WinnerId == input.Team1Id ? EloOutcome.TeamAWin : EloOutcome.TeamBWin);
        var result = elo.Calculate((double)averageA, (double)averageB, outcome);
        IReadOnlyDictionary<int, int> allocation = input.Players.ToDictionary(p => p.UserId,
            p => p.TournamentTeamId == input.Team1Id ? result.DeltaA : result.DeltaB);
        return Task.FromResult<IReadOnlyDictionary<int, int>?>(allocation);
    }
}
