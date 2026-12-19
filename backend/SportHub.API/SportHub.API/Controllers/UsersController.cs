using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.User;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;
using System.Security.Claims;

namespace SportHub.API.Controllers
{
    [ApiController]
    [ServiceFilter(typeof(ApiExceptionFilter))]
    [Route("api/users")]
    public class UsersController : ControllerBase
    {
        private readonly IUserService _userService;
        private readonly IImageStorageService _imageStorageService;
        private readonly ILogger<UsersController> _logger;

        // Inject UserService để xử lý nghiệp vụ liên quan đến người dùng
        public UsersController(
            IUserService userService,
            IImageStorageService imageStorageService,
            ILogger<UsersController> logger)
        {
            _userService = userService;
            _imageStorageService = imageStorageService;
            _logger = logger;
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

        // Upload và cập nhật avatar người dùng
        [Authorize]
        [HttpPut("me/avatar")]
        [Consumes("multipart/form-data")]
        [RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> UpdateAvatar(IFormFile file)
        {
            string? userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(
                    userIdClaim,
                    out int userId))
            {
                return Unauthorized();
            }

            try
            {
                var currentUser =
                    await _userService
                        .GetCurrentUserAsync(userId);

                if (currentUser == null)
                {
                    return NotFound(new
                    {
                        message =
                            "Không tìm thấy người dùng."
                    });
                }

                string oldAvatar =
                    currentUser.AvatarUrl ?? "";

                var result = await ImageReplacement.ReplaceAsync(_imageStorageService, file,
                    $"avatars/{userId}", oldAvatar,
                    url => _userService.UpdateAvatarAsync(userId, url), _logger);
                if (result == null)
                {
                    return NotFound(new { message = "Không tìm thấy người dùng." });
                }
                return Ok(result);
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
