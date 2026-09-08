using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Auth;
using SportHub.API.Exceptions;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers
{
    [ApiController]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;

        public AuthController(IAuthService authService)
        {
            _authService = authService;
        }

        [HttpPost("register")]
        public async Task<ActionResult<RegisterResponse>> Register(
            RegisterRequest request)
        {
            try
            {
                RegisterResponse result =
                    await _authService.RegisterAsync(request);

                return StatusCode(
                    StatusCodes.Status201Created,
                    result
                );
            }
            catch (ConflictException ex)
            {
                return Conflict(new
                {
                    message = ex.Message
                });
            }
        }
    }
}