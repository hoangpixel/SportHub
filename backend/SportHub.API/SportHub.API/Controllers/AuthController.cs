using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Auth;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Services.Interfaces;
using SportHub.API.Services;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

namespace SportHub.API.Controllers
{
    [ApiController]
    [ServiceFilter(typeof(ApiExceptionFilter))]
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;
        private readonly GoogleAuthService? _googleAuth;

        public AuthController(IAuthService authService, GoogleAuthService? googleAuth = null)
        {
            _authService = authService;
            _googleAuth = googleAuth;
        }

        [AllowAnonymous]
        [HttpPost("google")]
        public async Task<ActionResult<LoginResponse>> Google(
            GoogleLoginRequest request,
            CancellationToken token)
        {
            try
            {
                return Ok(await (_googleAuth ?? throw GoogleAuthException.Unavailable()).LoginAsync(request, token));
            }
            catch (GoogleAuthException ex)
            {
                return StatusCode(ex.StatusCode, new
                {
                    code = ex.Code,
                    message = ex.Message
                });
            }
        }

        [Authorize]
        [HttpPost("google/link")]
        public async Task<IActionResult> LinkGoogle(GoogleLinkRequest request, CancellationToken token)
        {
            if (User.Identity?.IsAuthenticated != true
                || !int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actor)
                || actor <= 0)
            {
                return Unauthorized();
            }
            try
            {
                await (_googleAuth ?? throw GoogleAuthException.Unavailable()).LinkAsync(actor, request, token);
                return NoContent();
            }
            catch (GoogleAuthException ex)
            {
                return StatusCode(ex.StatusCode, new
                {
                    code = ex.Code,
                    message = ex.Message
                });
            }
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
