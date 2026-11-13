using SportHub.API.Enums;

namespace SportHub.API.DTOs.Rank;

public record UserSportRankDto(
    int Id,
    int UserId,
    int SportId,
    int RatingPoints,
    RankTier RankTier,
    int RankedMatches,
    int Wins,
    int Losses,
    int Draws,
    DateTime UpdatedAt
);