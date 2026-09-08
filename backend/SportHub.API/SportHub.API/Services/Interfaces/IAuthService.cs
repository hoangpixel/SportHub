using SportHub.API.DTOs.Auth;

namespace SportHub.API.Services.Interfaces
{
    public interface IAuthService
    {
        Task<RegisterResponse> RegisterAsync(
            RegisterRequest request
        );

        Task<LoginResponse> LoginAsync(
            LoginRequest request
        );
    }
}