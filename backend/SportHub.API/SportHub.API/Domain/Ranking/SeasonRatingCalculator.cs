namespace SportHub.API.Domain.Ranking;

public static class SeasonRatingCalculator
{
    public const decimal ResetRatio = 0.50m;
    // Decimal floor preserves the rule even for negative legacy Elo values.
    public static int Calculate(int finalRating) => (int)decimal.Floor(finalRating * ResetRatio);
}
