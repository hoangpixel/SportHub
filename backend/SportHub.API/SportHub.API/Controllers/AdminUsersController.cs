using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.User;
using SportHub.API.Services.Interfaces;
using SportHub.API.Helpers;

namespace SportHub.API.Controllers
{
    [ApiController]
    [Route("api/admin/users")]
    public class AdminUsersController : ControllerBase
    {
        private readonly IUserService _userService;

        public AdminUsersController(
            IUserService userService)
        {
            _userService = userService;
        }


        [Authorize(Policy = Permissions.ViewUsers)]
        [HttpGet]
        public async Task<IActionResult> GetUsers(
            [FromQuery] int page = 1,
            [FromQuery] int size = 10,
            [FromQuery] string? keyword = null)
        {
            if (page < 1)
            {
                return BadRequest(new
                {
                    message = "Page phải >= 1."
                });
            }

            if (size < 1 || size > 100)
            {
                return BadRequest(new
                {
                    message = "Size phải từ 1 đến 100."
                });
            }

            var result =
                await _userService.GetUsersAsync(
                    page,
                    size,
                    keyword
                );

            return Ok(result);
        }


        [Authorize(Policy = Permissions.ViewUsers)]
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(int id)
        {
            var result =
                await _userService.GetUserByIdAsync(id);

            if (result == null)
            {
                return NotFound(new
                {
                    message = "Không tìm thấy user."
                });
            }

            return Ok(result);
        }


        [Authorize(Policy = Permissions.UpdateUserStatus)]
        [HttpPut("{id:int}/status")]
        public async Task<IActionResult> UpdateStatus(
            int id,
            UpdateUserStatusRequest request)
        {
            try
            {
                var result =
                    await _userService.UpdateStatusAsync(
                        id,
                        request.Status
                    );

                if (result == null)
                {
                    return NotFound(new
                    {
                        message = "Không tìm thấy user."
                    });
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


        [Authorize(Policy = Permissions.UpdateUserRoles)]
        [HttpPut("{id:int}/roles")]
        public async Task<IActionResult> UpdateRoles(
            int id,
            UpdateUserRolesRequest request)
        {
            try
            {
                var result =
                    await _userService.UpdateRolesAsync(
                        id,
                        request.Roles
                    );

                if (result == null)
                {
                    return NotFound(new
                    {
                        message = "Không tìm thấy user."
                    });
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