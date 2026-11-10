using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Repositories.Interfaces;

namespace SportHub.API.Repositories
{
    public class RoleRepository : IRoleRepository
    {
        private readonly AppDbContext _context;

        public RoleRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<Role>> GetAllWithPermissionsAsync()
        {
            return await _context.Roles
                .AsNoTracking()
                .Include(r => r.RolePermissions)
                    .ThenInclude(rp => rp.Permission)
                .OrderBy(r => r.Id)
                .ToListAsync();
        }

        public async Task<Role?> GetByIdWithPermissionsAsync(int id)
        {
            return await _context.Roles
                .Include(r => r.RolePermissions)
                    .ThenInclude(rp => rp.Permission)
                .FirstOrDefaultAsync(r => r.Id == id);
        }

        public async Task<Role?> GetByNameAsync(string name)
        {
            string normalizedName = name.Trim().ToUpperInvariant();
            return await _context.Roles
                .Include(r => r.RolePermissions)
                    .ThenInclude(rp => rp.Permission)
                .FirstOrDefaultAsync(r => r.Name.ToUpper() == normalizedName);
        }

        public async Task<List<Role>> GetByNamesAsync(IEnumerable<string> names)
        {
            var normalizedNames = names
                .Select(name => name.Trim().ToUpperInvariant())
                .Distinct()
                .ToList();

            return await _context.Roles
                .Include(r => r.RolePermissions)
                    .ThenInclude(rp => rp.Permission)
                .Where(r => normalizedNames.Contains(r.Name.ToUpper()))
                .ToListAsync();
        }

        public async Task<bool> ExistsByNameAsync(string name, int? excludeId = null)
        {
            string normalizedName = name.Trim().ToUpperInvariant();
            return await _context.Roles
                .AnyAsync(r => r.Name.ToUpper() == normalizedName && (!excludeId.HasValue || r.Id != excludeId.Value));
        }

        public async Task AddAsync(Role role)
        {
            await _context.Roles.AddAsync(role);
        }

        public async Task ReplacePermissionsAsync(Role role, IEnumerable<Permission> permissions)
        {
            // Remove existing role permissions for this role
            var existingRolePermissions = await _context.RolePermissions
                .Where(rp => rp.RoleId == role.Id)
                .ToListAsync();

            var desired = permissions.DistinctBy(p => p.Id).ToList();
            var ids = desired.Select(p => p.Id).ToHashSet();
            _context.RolePermissions.RemoveRange(existingRolePermissions.Where(p => !ids.Contains(p.PermissionId)));

            // Add new permissions
            foreach (var perm in desired.Where(p => existingRolePermissions.All(old => old.PermissionId != p.Id)))
            {
                await _context.RolePermissions.AddAsync(new RolePermission
                {
                    RoleId = role.Id,
                    PermissionId = perm.Id,
                    CreatedAt = DateTime.Now
                });
            }
        }

        public async Task SaveChangesAsync()
        {
            await DatabaseErrors.SaveAsync(_context);
        }
    }
}
