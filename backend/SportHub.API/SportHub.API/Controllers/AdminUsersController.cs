using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.User;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers
{
    [ApiController]
    [ServiceFilter(typeof(ApiExceptionFilter))]
    [ServiceFilter(typeof(AccessAdministrationGuard))]
    [Route("api/admin/users")]
    public class AdminUsersController : ControllerBase
    {
        private readonly IUserService _userService;
        private readonly IImageStorageService _images;
        private readonly ILogger<AdminUsersController> _logger;

        public AdminUsersController(
            IUserService userService,
            IImageStorageService images,
            ILogger<AdminUsersController> logger)
        {
            _userService = userService;
            _images = images;
            _logger = logger;
        }

        // Lấy danh sách người dùng có tìm kiếm, lọc và phân trang
        [Authorize(Policy = Permissions.ViewUsers)]
        [HttpGet]
        public async Task<IActionResult> GetUsers(
            [FromQuery] int page = 1,
            [FromQuery] int size = 10,
            [FromQuery] string? keyword = null,
            [FromQuery] string? role = null,
            [FromQuery] string? status = null)
        {
            if (page < 1)
            {
                return BadRequest(new { message = "Page phải >= 1." });
            }

            if (size < 1 || size > 100)
            {
                return BadRequest(new { message = "Size phải từ 1 đến 100." });
            }

            var result = await _userService.GetUsersAsync(
                page,
                size,
                keyword,
                role,
                status
            );

            return Ok(result);
        }

        // Lấy thông tin chi tiết một người dùng theo ID
        [Authorize(Policy = Permissions.ViewUsers)]
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            var result = await _userService.GetUserByIdAsync(id);

            if (result == null)
            {
                return NotFound(new { message = "Không tìm thấy người dùng." });
            }

            return Ok(result);
        }

        // Tạo người dùng mới từ trang quản trị Admin
        [Authorize(Policy = Permissions.CreateUser)]
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] AdminCreateUserRequest request)
        {
            if (request.Roles != null
                &&
                (request.Roles.Count != 1
                    || !string.Equals(
                    request.Roles[0]?.Trim(),
                    "USER",
                    StringComparison.OrdinalIgnoreCase))
                &&
                !User.HasClaim("permission", Permissions.UpdateUserRoles))
            {
                return Forbid();
            }
            if (!string.Equals(request.Status?.Trim(), "ACTIVE", StringComparison.OrdinalIgnoreCase) &&
                !User.HasClaim("permission", Permissions.UpdateUserStatus))
            {
                return Forbid();
            }
            try
            {
                var result = await _userService.CreateUserAsync(request);
                return CreatedAtAction(nameof(GetById), new { id = result.Id }, result);
            }
            catch (ConflictException ex)
            {
                return Conflict(new { message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        // Cập nhật thông tin người dùng từ trang Admin
        [Authorize(Policy = Permissions.UpdateUser)]
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(int id, [FromBody] AdminUpdateUserRequest request)
        {
            if (request.Roles != null && !User.HasClaim("permission", Permissions.UpdateUserRoles))
            {
                return Forbid();
            }
            if (request.Status != null && !User.HasClaim("permission", Permissions.UpdateUserStatus))
            {
                return Forbid();
            }
            try
            {
                var result = await _userService.UpdateUserAsync(id, request);

                if (result == null)
                {
                    return NotFound(new { message = "Không tìm thấy người dùng." });
                }

                return Ok(result);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        // Cập nhật trạng thái Active/Inactive/Banned của người dùng
        [Authorize(Policy = Permissions.UpdateUserStatus)]
        [HttpPut("{id:int}/status")]
        public async Task<IActionResult> UpdateStatus(
            int id,
            [FromBody] UpdateUserStatusRequest request)
        {
            try
            {
                var result = await _userService.UpdateStatusAsync(
                    id,
                    request.Status
                );

                if (result == null)
                {
                    return NotFound(new { message = "Không tìm thấy người dùng." });
                }

                return Ok(result);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        // Cập nhật các Role gán cho người dùng
        [Authorize(Policy = Permissions.UpdateUserRoles)]
        [HttpPut("{id:int}/roles")]
        public async Task<IActionResult> UpdateRoles(
            int id,
            [FromBody] UpdateUserRolesRequest request)
        {
            try
            {
                var result = await _userService.UpdateRolesAsync(
                    id,
                    request.Roles
                );

                if (result == null)
                {
                    return NotFound(new { message = "Không tìm thấy người dùng." });
                }

                return Ok(result);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        // Existing admin UI supplies the target ID; never route it to /users/me/avatar.
        [Authorize(Policy = Permissions.UpdateUser)]
        [HttpPut("{id:int}/avatar")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> UpdateAvatar(int id, IFormFile file)
        {
            var user = await _userService.GetUserByIdAsync(id);
            if (user == null)
            {
                return NotFound(new { message = "Không tìm thấy người dùng." });
            }
            var updated = await ImageReplacement.ReplaceAsync(_images, file, $"avatars/{id}", user.AvatarUrl,
                url => _userService.UpdateAvatarAsync(id, url), _logger);
            if (updated == null)
            {
                return NotFound(new { message = "Không tìm thấy người dùng." });
            }
            return Ok(await _userService.GetUserByIdAsync(id));
        }

        // Xóa tài khoản người dùng
        [Authorize(Policy = Permissions.DeleteUser)]
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            bool deleted = await _userService.DeleteUserAsync(id);

            if (!deleted)
            {
                return NotFound(new { message = "Không tìm thấy người dùng." });
            }

            return Ok(new { message = "Xóa người dùng thành công." });
        }
    }
}
