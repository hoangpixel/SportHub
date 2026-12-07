using SportHub.API.DTOs.Role;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Exceptions;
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
            if (role == null)
            {
                return null;
            }
            return MapRole(role);
        }

        public async Task<RoleResponse> CreateRoleAsync(CreateRoleRequest request)
        {
            RequestValidation.Validate(request);
            var permissions = await ResolvePermissionsAsync(request.Permissions);
            string name = request.Name.Trim().ToUpperInvariant();
            bool exists = await _roleRepository.ExistsByNameAsync(name);
            if (exists)
            {
                throw new ConflictException($"Role '{name}' đã tồn tại.");
            }

            var role = new Role
            {
                Name = name,
                Description = request.Description?.Trim(),
                CreatedAt = DateTime.Now
            };

            foreach (var permission in permissions)
            {
                role.RolePermissions.Add(new RolePermission
                {
                    Role = role,
                    Permission = permission,
                    PermissionId = permission.Id,
                    CreatedAt = DateTime.Now
                });
            }
            await _roleRepository.AddAsync(role);
            await _roleRepository.SaveChangesAsync();

            var createdRole = await _roleRepository.GetByIdWithPermissionsAsync(role.Id);
            return MapRole(createdRole!);
        }

        public async Task<RoleResponse?> UpdateRolePermissionsAsync(
            int roleId,
            UpdateRolePermissionsRequest request)
        {
            RequestValidation.Validate(request);
            var role = await _roleRepository.GetByIdWithPermissionsAsync(roleId);
            if (role == null)
            {
                return null;
            }
            var permissions = await ResolvePermissionsAsync(request.Permissions);
            if (request.ExpectedPermissions != null
                && !RequestValidation.Names(request.ExpectedPermissions, allowEmpty: true).ToHashSet().SetEquals(role.RolePermissions.Select(rp => rp.Permission.Name)))
            {
                throw new ConflictException("Quyền của vai trò đã thay đổi. Hãy tải lại trước khi lưu.");
            }
            await _roleRepository.ReplacePermissionsAsync(role, permissions);
            await _roleRepository.SaveChangesAsync();

            var updatedRole = await _roleRepository.GetByIdWithPermissionsAsync(roleId);
            return MapRole(updatedRole!);
        }

        private async Task<List<Permission>> ResolvePermissionsAsync(IEnumerable<string>? requested)
        {
            var names = RequestValidation.Names(requested, allowEmpty: true);
            var permissions = await _permissionRepository.GetByNamesAsync(names);
            if (permissions.Count != names.Count)
            {
                throw new ArgumentException("Có permission không tồn tại trong hệ thống.");
            }
            return permissions;
        }

        public async Task<List<PermissionResponse>> GetAllPermissionsAsync()
        {
            var permissions = await _permissionRepository.GetAllAsync();
            return permissions.Select(p => new PermissionResponse
            {
                Id = p.Id,
                Name = p.Name,
                Description = PermissionCatalog.Description(p.Name, p.Description),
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
