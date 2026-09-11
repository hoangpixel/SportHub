using SportHub.API.Entities;

namespace SportHub.API.Repositories.Interfaces
{
    public interface ISportRepository
    {
        Task<List<Sport>> GetAllAsync();

        Task<Sport?> GetByIdAsync(int id);

        Task<bool> ExistsByNameAsync(
            string name,
            int? excludeId = null
        );

        Task AddAsync(Sport sport);

        void Remove(Sport sport);

        Task SaveChangesAsync();
    }
}