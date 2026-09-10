using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.User;
using SportHub.API.Services.Interfaces;
using System.Security.Claims;

namespace SportHub.API.Controllers
{
    [ApiController]
    [Route("api/users")]
    public class UsersController : ControllerBase
    {
        private readonly IUserService _userService;

        // Inject UserService để xử lý nghiệp vụ liên quan đến người dùng
        public UsersController(IUserService userService)
        {
            _userService = userService;
        }

        // Lấy thông tin người dùng hiện tại từ JWT
        [Authorize]
        [HttpGet("me")]
        public async Task<IActionResult> GetMe()
        {
            string? userIdClaim =
                User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (userIdClaim == null ||
                !int.TryParse(userIdClaim, out int userId))
            {
                return Unauthorized();
            }

            var result =
                await _userService.GetCurrentUserAsync(userId);

            if (result == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy người dùng."
                });
            }

            return Ok(result);
        }

        // Cập nhật thông tin hồ sơ của người dùng hiện tại
        [Authorize]
        [HttpPut("me")]
        public async Task<IActionResult> UpdateProfile([FromBody] UpdateProfileRequest request)
        {
            string? userIdValue =
                User.FindFirstValue(
                    ClaimTypes.NameIdentifier
                );

            if (!int.TryParse(userIdValue, out int userId))
            {
                return Unauthorized();
            }

            var result =
                await _userService.UpdateProfileAsync(
                    userId,
                    request
                );

            if (result == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy người dùng."
                });
            }

            return Ok(result);
        }

        // Đổi mật khẩu của người dùng hiện tại sau khi xác thực mật khẩu cũ
        [Authorize]
        [HttpPut("me/password")]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
        {
            string? userIdValue =
                User.FindFirstValue(
                    ClaimTypes.NameIdentifier
                );

            if (!int.TryParse(userIdValue, out int userId))
            {
                return Unauthorized();
            }

            try
            {
                bool result =
                    await _userService.ChangePasswordAsync(
                        userId,
                        request
                    );

                if (!result)
                {
                    return NotFound(new
                    {
                        message = "Không tìm thấy người dùng."
                    });
                }

                return Ok(new
                {
                    message = "Đổi mật khẩu thành công."
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new
                {
                    message = ex.Message
                });
            }
        }
    }
}