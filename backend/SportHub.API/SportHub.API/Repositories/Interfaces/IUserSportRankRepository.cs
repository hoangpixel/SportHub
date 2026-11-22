using SportHub.API.Entities;

namespace SportHub.API.Repositories.Interfaces;

public interface IUserSportRankRepository
{
    Task<UserSportRank?> GetByIdAsync(int id);
    Task<UserSportRank?> GetByUserAndSportAsync(int userId, int sportId);
    Task<List<UserSportRank>> GetByUserIdAsync(int userId);
    Task<List<UserSportRank>> GetBySportIdAsync(int sportId, int limit = 50);
    
    Task AddAsync(UserSportRank userSportRank);
    Task SaveChangesAsync();
    Task ValidateCurrentEnrollmentAsync(UserSportRank rank);
    Task WithSeasonBarrierAsync(int sportId, bool manualElo, Func<Task> action);
}
