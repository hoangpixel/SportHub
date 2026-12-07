using SportHub.API.Entities;

namespace SportHub.API.Repositories.Interfaces
{
    public interface IUserRepository
    {
        Task<bool> ExistsByUsernameAsync(string username, int? excludeId = null);
        Task<bool> ExistsByEmailAsync(string email, int? excludeId = null);
        Task<User?> GetByUsernameOrEmailAsync(string usernameOrEmail);
        Task<User?> GetByIdAsync(int id);
        Task<(List<User> Users, int TotalCount)> GetPagedAsync(
            int page,
            int size,
            string? keyword,
            string? role = null,
            string? status = null);
        Task AddAsync(User user);
        void Remove(User user);
        Task<bool> DeleteIfUnreferencedAsync(int id);
        Task ReplaceRolesAsync(User user, IEnumerable<Role> roles);
        Task SaveChangesAsync();
        Task<bool> ChangeCredentialAsync(int id, Action<User> change) =>
            throw new NotSupportedException("Repository must provide a locked credential transaction.");
    }
}
