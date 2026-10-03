using SportHub.API.Entities;

namespace SportHub.API.Repositories.Interfaces
{
    public interface IRoleRepository
    {
        Task<List<Role>> GetAllWithPermissionsAsync();
        Task<Role?> GetByIdWithPermissionsAsync(int id);
        Task<Role?> GetByNameAsync(string name);
        Task<List<Role>> GetByNamesAsync(IEnumerable<string> names);
        Task<bool> ExistsByNameAsync(string name, int? excludeId = null);
        Task AddAsync(Role role);
        Task ReplacePermissionsAsync(Role role, IEnumerable<Permission> permissions);
        Task SaveChangesAsync();
    }
}