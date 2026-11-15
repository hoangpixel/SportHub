using SportHub.API.Enums;

namespace SportHub.API.Domain.Ranking;

public static class RankTierCalculator
{
    // Shared with the live ranking service; thresholds are unchanged.
    public static RankTier Calculate(int rating) => rating switch
    {
        < 100 => RankTier.IRON,
        < 200 => RankTier.BRONZE,
        < 300 => RankTier.SILVER,
        < 400 => RankTier.GOLD,
        < 500 => RankTier.PLATINUM,
        < 600 => RankTier.EMERALD,
        < 700 => RankTier.DIAMOND,
        < 800 => RankTier.MASTER,
        < 900 => RankTier.GRANDMASTER,
        _ => RankTier.CHALLENGER
    };
}
