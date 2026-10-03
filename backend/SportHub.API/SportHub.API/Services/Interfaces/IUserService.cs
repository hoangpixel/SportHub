using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.User;

namespace SportHub.API.Services.Interfaces
{
    public interface IUserService
    {
        Task<UserMeResponse?> GetCurrentUserAsync(int userId);

        Task<UserMeResponse?> UpdateProfileAsync(
            int userId,
            UpdateProfileRequest request
        );

        Task<bool> ChangePasswordAsync(
            int userId,
            ChangePasswordRequest request
        );

        Task<UserMeResponse?> UpdateAvatarAsync(
            int userId,
            string avatarUrl
        );

        Task<PagedResponse<AdminUserResponse>> GetUsersAsync(
            int page,
            int size,
            string? keyword = null,
            string? role = null,
            string? status = null
        );

        Task<AdminUserResponse?> GetUserByIdAsync(int id);

        Task<AdminUserResponse> CreateUserAsync(AdminCreateUserRequest request);

        Task<AdminUserResponse?> UpdateUserAsync(int id, AdminUpdateUserRequest request);

        Task<AdminUserResponse?> UpdateStatusAsync(
            int id,
            string status
        );

        Task<AdminUserResponse?> UpdateRolesAsync(
            int id,
            List<string> roles
        );

        Task<bool> DeleteUserAsync(int id);

        Task<UserSummaryDto?> GetUserSummaryByIdAsync(int userId);
    }
}