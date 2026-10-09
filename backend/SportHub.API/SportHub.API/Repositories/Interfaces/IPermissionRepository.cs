using SportHub.API.Entities;

namespace SportHub.API.Repositories.Interfaces
{
    public interface IPermissionRepository
    {
        Task<List<Permission>> GetAllAsync();
        Task<Permission?> GetByIdAsync(int id);
        Task<Permission?> GetByNameAsync(string name);
        Task<List<Permission>> GetByNamesAsync(IEnumerable<string> names);
    }
}
