using SportHub.API.DTOs.Role;
using SportHub.API.Entities;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services
{
    public class RoleService : IRoleService
    {
        private readonly IRoleRepository _roleRepository;
        private readonly IPermissionRepository _permissionRepository;

        public RoleService(
            IRoleRepository roleRepository,
            IPermissionRepository permissionRepository)
        {
            _roleRepository = roleRepository;
            _permissionRepository = permissionRepository;
        }

        public async Task<List<RoleResponse>> GetAllRolesAsync()
        {
            var roles = await _roleRepository.GetAllWithPermissionsAsync();
            return roles.Select(MapRole).ToList();
        }

        public async Task<RoleResponse?> GetRoleByIdAsync(int id)
        {
            var role = await _roleRepository.GetByIdWithPermissionsAsync(id);
            if (role == null) return null;
            return MapRole(role);
        }

        public async Task<RoleResponse> CreateRoleAsync(CreateRoleRequest request)
        {
            string name = request.Name.Trim().ToUpperInvariant();
            bool exists = await _roleRepository.ExistsByNameAsync(name);
            if (exists)
            {
                throw new InvalidOperationException($"Role '{name}' đã tồn tại.");
            }

            var role = new Role
            {
                Name = name,
                Description = request.Description?.Trim(),
                CreatedAt = DateTime.Now
            };

            await _roleRepository.AddAsync(role);
            await _roleRepository.SaveChangesAsync();

            if (request.Permissions != null && request.Permissions.Count > 0)
            {
                var permissions = await _permissionRepository.GetByNamesAsync(request.Permissions);
                await _roleRepository.ReplacePermissionsAsync(role, permissions);
                await _roleRepository.SaveChangesAsync();
            }

            var createdRole = await _roleRepository.GetByIdWithPermissionsAsync(role.Id);
            return MapRole(createdRole!);
        }

        public async Task<RoleResponse?> UpdateRolePermissionsAsync(int roleId, UpdateRolePermissionsRequest request)
        {
            var role = await _roleRepository.GetByIdWithPermissionsAsync(roleId);
            if (role == null) return null;

            var permissions = await _permissionRepository.GetByNamesAsync(request.Permissions);
            await _roleRepository.ReplacePermissionsAsync(role, permissions);
            await _roleRepository.SaveChangesAsync();

            var updatedRole = await _roleRepository.GetByIdWithPermissionsAsync(roleId);
            return MapRole(updatedRole!);
        }

        public async Task<List<PermissionResponse>> GetAllPermissionsAsync()
        {
            var permissions = await _permissionRepository.GetAllAsync();
            return permissions.Select(p => new PermissionResponse
            {
                Id = p.Id,
                Name = p.Name,
                Description = p.Description,
                CreatedAt = p.CreatedAt
            }).ToList();
        }

        private static RoleResponse MapRole(Role role)
        {
            return new RoleResponse
            {
                Id = role.Id,
                Name = role.Name,
                Description = role.Description,
                Permissions = role.RolePermissions
                    .Select(rp => rp.Permission.Name)
                    .Distinct()
                    .OrderBy(p => p)
                    .ToList(),
                CreatedAt = role.CreatedAt
            };
        }
    }
}
