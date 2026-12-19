using SportHub.API.DTOs.Role;

namespace SportHub.API.Services.Interfaces
{
    public interface IRoleService
    {
        Task<List<RoleResponse>> GetAllRolesAsync();
        Task<RoleResponse?> GetRoleByIdAsync(int id);
        Task<RoleResponse> CreateRoleAsync(CreateRoleRequest request);
        Task<RoleResponse?> UpdateRolePermissionsAsync(int roleId, UpdateRolePermissionsRequest request);
        Task<List<PermissionResponse>> GetAllPermissionsAsync();
    }
}
