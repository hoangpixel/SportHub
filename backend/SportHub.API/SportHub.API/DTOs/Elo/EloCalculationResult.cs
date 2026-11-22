namespace SportHub.API.DTOs.Elo
{
    public record EloCalculationResult(
        int DeltaA,
        int DeltaB,
        double ExpectedScoreA,
        double ExpectedScoreB);
}