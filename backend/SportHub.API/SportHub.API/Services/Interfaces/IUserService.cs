using SportHub.API.DTOs.User;

namespace SportHub.API.Services.Interfaces
{
    public interface IUserService
    {
        Task<UserMeResponse?> GetCurrentUserAsync(int userId);
    }
}