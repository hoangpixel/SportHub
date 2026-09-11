using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Repositories.Interfaces;

namespace SportHub.API.Repositories
{
    public class UserRepository : IUserRepository
    {
        private readonly AppDbContext _context;

        public UserRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<(List<User> Users, int TotalCount)> GetPagedAsync(int page,int size, string? keyword)
        {
            var query = _context.Users
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                string value = keyword.Trim().ToLower();

                query = query.Where(u =>
                    u.Username.ToLower().Contains(value) ||
                    u.Email.ToLower().Contains(value)
                );
            }

            int totalCount = await query.CountAsync();

            var users = await query
                .Include(u => u.Profile)
                .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                    .ThenInclude(r => r.RolePermissions)
                        .ThenInclude(rp => rp.Permission)
                .OrderByDescending(u => u.CreatedAt)
                .Skip((page - 1) * size)
                .Take(size)
                .ToListAsync();

            return (users, totalCount);
        }

        public async Task<bool> ExistsByUsernameAsync(string username)
        {
            return await _context.Users
                .AnyAsync(u => u.Username == username);
        }

        public async Task<bool> ExistsByEmailAsync(string email)
        {
            return await _context.Users
                .AnyAsync(u => u.Email == email);
        }

        public async Task AddAsync(User user)
        {
            await _context.Users.AddAsync(user);
        }

        public async Task SaveChangesAsync()
        {
            await _context.SaveChangesAsync();
        }

        public async Task<User?> GetByUsernameOrEmailAsync(string usernameOrEmail)
        {
            string value = usernameOrEmail.Trim();

            return await _context.Users
                .Include(u => u.Profile)
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                        .ThenInclude(r => r.RolePermissions)
                            .ThenInclude(rp => rp.Permission)
                .FirstOrDefaultAsync(u =>
                    u.Username == value ||
                    u.Email == value.ToLowerInvariant()
                );
        }

        public async Task<User?> GetByIdAsync(int id)
        {
            return await _context.Users
                .Include(u => u.Profile)
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                        .ThenInclude(r => r.RolePermissions)
                            .ThenInclude(rp => rp.Permission)
                .FirstOrDefaultAsync(u => u.Id == id);
        }

    public Task ReplaceRolesAsync(User user, IEnumerable<Role> roles)
    {
        var oldUserRoles = user.UserRoles.ToList();

        _context.UserRoles.RemoveRange(oldUserRoles);

        user.UserRoles.Clear();

        foreach (var role in roles)
        {
            var userRole = new UserRole
            {
                UserId = user.Id,
                RoleId = role.Id,

                User = user,
                Role = role,

                CreatedAt = DateTime.Now
            };

            _context.UserRoles.Add(userRole);

            // user.UserRoles.Add(userRole);
        }

        return Task.CompletedTask;
    }
    }
}