using SportHub.API.DTOs.Elo;
using SportHub.API.Services.Interfaces;

public class EloRatingService : IEloRatingService
{
    private const double KFactor = 32;

    public EloCalculationResult Calculate(
        double teamARating,
        double teamBRating,
        bool teamAWon)
        =>
            Calculate(
            teamARating,
            teamBRating,
            teamAWon ? SportHub.API.Enums.EloOutcome.TeamAWin : SportHub.API.Enums.EloOutcome.TeamBWin);

    public EloCalculationResult Calculate(
        double teamARating,
        double teamBRating,
        SportHub.API.Enums.EloOutcome outcome)
    {
        if (!double.IsFinite(teamARating) || !double.IsFinite(teamBRating) || !Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome));
        }
        double expectedA = 1.0 /
            (1.0 + Math.Pow(
                10,
                (teamBRating - teamARating) / 400.0));

        double expectedB = 1.0 - expectedA;

        double actualA = outcome switch
        {
            SportHub.API.Enums.EloOutcome.TeamAWin => 1.0,
            SportHub.API.Enums.EloOutcome.Draw => 0.5,
            _ => 0.0
        };
        double actualB = 1.0 - actualA;

        int deltaA = (int)Math.Round(
            KFactor * (actualA - expectedA),
            MidpointRounding.AwayFromZero);

        int deltaB = (int)Math.Round(
            KFactor * (actualB - expectedB),
            MidpointRounding.AwayFromZero);

        return new EloCalculationResult(
            deltaA, deltaB, expectedA, expectedB);
    }
}
