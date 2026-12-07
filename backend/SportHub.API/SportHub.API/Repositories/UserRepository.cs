using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Exceptions;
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

        public Task<bool> ChangeCredentialAsync(int id, Action<User> change) =>
            Services.CredentialTransaction.RunAsync(_context, async () =>
            {
                var user = await Services.CredentialTransaction.LockUserAsync(_context, id);
                if (user is null)
                {
                    return false;
                }
                change(user);
                return true;
            });

        public async Task<(List<User> Users, int TotalCount)> GetPagedAsync(
            int page,
            int size,
            string? keyword,
            string? role = null,
            string? status = null)
        {
            var query = _context.Users
                .AsNoTracking()
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                string value = keyword.Trim().ToLower();
                query = query.Where(u =>
                    u.Username.ToLower().Contains(value) ||
                    u.Email.ToLower().Contains(value) ||
                    (u.Profile != null && u.Profile.FullName != null && u.Profile.FullName.ToLower().Contains(value)) ||
                    (u.Profile != null && u.Profile.Phone != null && u.Profile.Phone.Contains(value))
                );
            }

            if (!string.IsNullOrWhiteSpace(role))
            {
                string roleVal = role.Trim().ToUpperInvariant();
                query = query.Where(u => u.UserRoles.Any(ur => ur.Role.Name.ToUpper() == roleVal));
            }

            if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<UserStatus>(status, true, out var userStatus))
            {
                query = query.Where(u => u.Status == userStatus);
            }

            int totalCount = await query.CountAsync();

            var users = await query
                .Include(u => u.Profile)
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                        .ThenInclude(r => r.RolePermissions)
                            .ThenInclude(rp => rp.Permission)
                .OrderByDescending(u => u.CreatedAt)
                .ThenByDescending(u => u.Id)
                .Skip((page - 1) * size)
                .Take(size)
                .ToListAsync();

            return (users, totalCount);
        }

        public async Task<bool> ExistsByUsernameAsync(string username, int? excludeId = null)
        {
            string normalized = username.Trim().ToLower();
            return await _context.Users
                .AnyAsync(u => u.Username.ToLower() == normalized && (!excludeId.HasValue || u.Id != excludeId.Value));
        }

        public async Task<bool> ExistsByEmailAsync(string email, int? excludeId = null)
        {
            string normalized = email.Trim().ToLower();
            return await _context.Users
                .AnyAsync(u => u.Email.ToLower() == normalized && (!excludeId.HasValue || u.Id != excludeId.Value));
        }

        public async Task AddAsync(User user)
        {
            await _context.Users.AddAsync(user);
        }

        public void Remove(User user)
        {
            _context.Users.Remove(user);
        }

        public async Task<bool> DeleteIfUnreferencedAsync(int id)
        {
            // AccessAdministrationGuard may already own the request transaction.
            // Retain its lock/authorization boundary and commit only our own scope.
            await using var transaction = _context.Database.CurrentTransaction == null
                ? await _context.Database.BeginTransactionAsync() : null;
            // Lock the parent before checking FKs; concurrent child inserts cannot slip
            // between the reference checks and a cascading delete.
            var locked = await _context.Users.FromSqlInterpolated(
                $"SELECT * FROM `Users` WHERE `Id` = {id} FOR UPDATE").ToListAsync();
            var user = locked.SingleOrDefault();
            if (user == null)
            {
                return false;
            }
            if (await _context.UserSportRanks.AnyAsync(r => r.UserId == id) ||
                await _context.Conversations.AnyAsync(c => c.CustomerId == id || c.AssignedStaffId == id) ||
                await _context.Messages.AnyAsync(m => m.SenderId == id))
            {
                throw new ConflictException("Người dùng đang được dữ liệu khác tham chiếu. Hãy đổi trạng thái tài khoản thay vì xóa.");
            }
            _context.Users.Remove(user);
            await DatabaseErrors.SaveAsync(_context);
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
            return true;
        }

        public async Task SaveChangesAsync()
        {
            var added = _context.ChangeTracker.Entries<User>()
                .Where(e => e.State == EntityState.Added)
                .Select(e => e.Entity)
                .ToArray();
            if (added.Length == 0)
            {
                await DatabaseErrors.SaveAsync(_context);
            }
            else
            {
                await new Services.RankInitializationService(_context, TimeProvider.System).PersistUsersAsync(added);
            }
        }

        public async Task<User?> GetByUsernameOrEmailAsync(string usernameOrEmail)
        {
            string value = usernameOrEmail.Trim().ToLower();

            return await _context.Users
                .Include(u => u.AuthProviders)
                .Include(u => u.Profile)
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                        .ThenInclude(r => r.RolePermissions)
                            .ThenInclude(rp => rp.Permission)
                .FirstOrDefaultAsync(u =>
                    u.Username.ToLower() == value ||
                    u.Email.ToLower() == value
                );
        }

        public async Task<User?> GetByIdAsync(int id)
        {
            return await _context.Users
                .Include(u => u.AuthProviders)
                .Include(u => u.Profile)
                .Include(u => u.UserRoles)
                    .ThenInclude(ur => ur.Role)
                        .ThenInclude(r => r.RolePermissions)
                            .ThenInclude(rp => rp.Permission)
                .FirstOrDefaultAsync(u => u.Id == id);
        }

        public async Task ReplaceRolesAsync(User user, IEnumerable<Role> roles)
        {
            var oldUserRoles = await _context.UserRoles
                .Where(ur => ur.UserId == user.Id)
                .ToListAsync();

            var desired = roles.DistinctBy(r => r.Id).ToList();
            var ids = desired.Select(r => r.Id).ToHashSet();
            _context.UserRoles.RemoveRange(oldUserRoles.Where(r => !ids.Contains(r.RoleId)));

            foreach (var role in desired.Where(r => oldUserRoles.All(old => old.RoleId != r.Id)))
            {
                await _context.UserRoles.AddAsync(new UserRole
                {
                    UserId = user.Id,
                    RoleId = role.Id,
                    CreatedAt = DateTime.Now
                });
            }
        }
    }
}
