using SportHub.API.DTOs.Elo;

namespace SportHub.API.Services.Interfaces
{
    public interface IEloRatingService
    {
        EloCalculationResult Calculate(
            double teamARating,
            double teamBRating,
            bool teamAWon);

        EloCalculationResult Calculate(double teamARating, double teamBRating, Enums.EloOutcome outcome);
    }
}
