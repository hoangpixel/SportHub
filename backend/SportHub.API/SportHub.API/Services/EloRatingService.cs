using SportHub.API.DTOs.Elo;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services
{
    
}
public class EloRatingService : IEloRatingService
{
    private const double KFactor = 32;

    public EloCalculationResult Calculate(
        double teamARating,
        double teamBRating,
        bool teamAWon)
    {
        double expectedA = 1.0 /
            (1.0 + Math.Pow(
                10,
                (teamBRating - teamARating) / 400.0));

        double expectedB = 1.0 - expectedA;

        double actualA = teamAWon ? 1.0 : 0.0;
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
    