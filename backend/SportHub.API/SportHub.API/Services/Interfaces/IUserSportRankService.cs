using SportHub.API.DTOs.Rank;

namespace SportHub.API.Services.Interfaces;

public interface IUserSportRankService
{
    Task<UserSportRankDto?> GetByUserAndSportAsync(
        int userId,
        int sportId);

    Task<bool> CreateUserSportRankAsync(
        int userId,
        int sportId);

    Task ApplyEloChangeAsync(
        int userId,
        int sportId,
        int delta);

    Task<List<UserSportRankDto>> GetByUserIdAsync(int userId);
    Task<List<UserSportRankDto>> GetBySportIdAsync(int sportId);
}
