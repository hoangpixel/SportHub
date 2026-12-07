using SportHub.API.Entities;
using SportHub.API.Services;

namespace SportHub.API.Repositories.Interfaces
{
    public interface ISportRepository
    {
        Task<List<Sport>> GetAllAsync();

        Task<(List<Sport> Sports, int TotalCount)> GetPagedAsync(
            int page,
            int size,
            string? keyword = null,
            string? status = null
        );

        Task<Sport?> GetByIdAsync(int id);

        Task<bool> ExistsByNameAsync(
            string name,
            int? excludeId = null
        );

        Task AddAsync(Sport sport);

        void Remove(Sport sport);

        Task<RankInitializationResult?> SaveChangesAsync();
    }
}
