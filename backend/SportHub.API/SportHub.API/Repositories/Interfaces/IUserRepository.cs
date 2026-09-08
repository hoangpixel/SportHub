using SportHub.API.Entities;

namespace SportHub.API.Repositories.Interfaces
{
    public interface IUserRepository
    {
        Task<bool> ExistsByUsernameAsync(string username);

        Task<bool> ExistsByEmailAsync(string email);

        Task<User?> GetByUsernameOrEmailAsync(string usernameOrEmail);

        Task AddAsync(User user);

        Task SaveChangesAsync();

        Task<User?> GetByIdAsync(int id);
    }
}