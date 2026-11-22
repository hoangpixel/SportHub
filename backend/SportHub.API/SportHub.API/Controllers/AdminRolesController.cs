using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Role;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers
{
    [ApiController]
    [ServiceFilter(typeof(ApiExceptionFilter))]
    [ServiceFilter(typeof(AccessAdministrationGuard))]
    [Route("api/admin")]
    public class AdminRolesController : ControllerBase
    {
        private readonly IRoleService _roleService;

        public AdminRolesController(IRoleService roleService)
        {
            _roleService = roleService;
        }

        // Lấy danh sách tất cả các Role cùng quyền hạn chi tiết
        [Authorize(Policy = Permissions.ViewRoles)]
        [HttpGet("roles")]
        public async Task<IActionResult> GetRoles()
        {
            var roles = await _roleService.GetAllRolesAsync();
            return Ok(roles);
        }

        // Lấy thông tin một Role theo ID
        [Authorize(Policy = Permissions.ViewRoles)]
        [HttpGet("roles/{id:int}")]
        public async Task<IActionResult> GetRoleById(int id)
        {
            var role = await _roleService.GetRoleByIdAsync(id);
            if (role == null)
            {
                return NotFound(new { message = "Không tìm thấy vai trò (Role)." });
            }
            return Ok(role);
        }

        // Tạo vai trò (Role) mới
        [Authorize(Policy = Permissions.ManageRolePermissions)]
        [HttpPost("roles")]
        public async Task<IActionResult> CreateRole([FromBody] CreateRoleRequest request)
        {
            try
            {
                var result = await _roleService.CreateRoleAsync(request);
                return CreatedAtAction(nameof(GetRoleById), new { id = result.Id }, result);
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }

        // Gán / Cập nhật danh sách Permission cho một Role
        [Authorize(Policy = Permissions.ManageRolePermissions)]
        [HttpPut("roles/{id:int}/permissions")]
        public async Task<IActionResult> UpdateRolePermissions(
            int id,
            [FromBody] UpdateRolePermissionsRequest request)
        {
            var result = await _roleService.UpdateRolePermissionsAsync(id, request);
            if (result == null)
            {
                return NotFound(new { message = "Không tìm thấy vai trò (Role)." });
            }
            return Ok(result);
        }

        // Lấy toàn bộ danh mục Permissions có trong hệ thống
        [Authorize(Policy = Permissions.ViewPermissions)]
        [HttpGet("permissions")]
        public async Task<IActionResult> GetPermissions()
        {
            var permissions = await _roleService.GetAllPermissionsAsync();
            return Ok(permissions);
        }
    }
}
