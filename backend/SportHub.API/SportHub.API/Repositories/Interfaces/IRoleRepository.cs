using SportHub.API.Entities;

namespace SportHub.API.Repositories.Interfaces
{
    public interface IRoleRepository
    {
        Task<Role?> GetByNameAsync(string name);
        Task<List<Role>> GetByNamesAsync(IEnumerable<string> names);
    }
}