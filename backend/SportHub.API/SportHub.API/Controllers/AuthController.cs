using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Auth;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Controllers
{
    [ApiController]
    [ServiceFilter(typeof(ApiExceptionFilter))]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;

        public AuthController(IAuthService authService)
        {
            _authService = authService;
        }

        [HttpPost("login")]
        public async Task<ActionResult<LoginResponse>> Login(LoginRequest request)
        {
            try
            {
                LoginResponse result =
                    await _authService.LoginAsync(request);

                return Ok(result);
            }
            catch (UnauthorizedAccessException ex)
            {
                return Unauthorized(new
                {
                    message = ex.Message
                });
            }
        }

        [HttpPost("register")]
        public async Task<ActionResult<RegisterResponse>> Register(RegisterRequest request)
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
