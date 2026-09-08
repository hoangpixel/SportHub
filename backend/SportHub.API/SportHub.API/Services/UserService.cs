using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.User;
using SportHub.API.Enums;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services
{
    public class UserService : IUserService
    {
        private readonly IUserRepository _userRepository;
        private readonly IRoleRepository _roleRepository;

        public UserService(IUserRepository userRepository, IRoleRepository roleRepository)
        {
            _userRepository = userRepository;
            _roleRepository = roleRepository;
        }

        public async Task<PagedResponse<AdminUserResponse>> GetUsersAsync(int page, int size, string? keyword)
        {
            var result =
                await _userRepository.GetPagedAsync(
                    page,
                    size,
                    keyword
                );

            return new PagedResponse<AdminUserResponse>
            {
                Page = page,

                Size = size,

                TotalItems = result.TotalCount,

                TotalPages = (int)Math.Ceiling(
                    result.TotalCount / (double)size
                ),

                Items = result.Users
                    .Select(MapAdminUser)
                    .ToList()
            };
        }

        public async Task<AdminUserResponse?> GetUserByIdAsync(int id)
        {
            var user =
                await _userRepository.GetByIdAsync(id);

            if (user == null)
            {
                return null;
            }

            return MapAdminUser(user);
        }

        public async Task<AdminUserResponse?> UpdateStatusAsync(int id, string status)
        {
            var user =
                await _userRepository.GetByIdAsync(id);

            if (user == null)
            {
                return null;
            }

            bool validStatus =
                Enum.TryParse<UserStatus>(
                    status,
                    true,
                    out UserStatus newStatus
                );

            if (!validStatus)
            {
                throw new ArgumentException(
                    "Status không hợp lệ. Chỉ chấp nhận Active, Inactive hoặc Banned."
                );
            }

            user.Status = newStatus;
            user.UpdatedAt = DateTime.Now;

            await _userRepository.SaveChangesAsync();

            return MapAdminUser(user);
        }

        public async Task<AdminUserResponse?> UpdateRolesAsync(int id, List<string> roles)
        {
            var user =
                await _userRepository.GetByIdAsync(id);

            if (user == null)
            {
                return null;
            }

            var normalizedRoles = roles
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Select(r => r.Trim().ToUpperInvariant())
                .Distinct()
                .ToList();

            if (normalizedRoles.Count == 0)
            {
                throw new ArgumentException(
                    "User phải có ít nhất một role."
                );
            }

            var existingRoles =
                await _roleRepository.GetByNamesAsync(
                    normalizedRoles
                );

            if (existingRoles.Count != normalizedRoles.Count)
            {
                throw new ArgumentException(
                    "Có role không tồn tại trong hệ thống."
                );
            }

            await _userRepository.ReplaceRolesAsync(
                user,
                existingRoles
            );

            user.UpdatedAt = DateTime.Now;

            await _userRepository.SaveChangesAsync();

            return MapAdminUser(user);
        }

        public async Task<UserMeResponse?> GetCurrentUserAsync(int userId)
        {
            var user = await _userRepository.GetByIdAsync(userId);

            if (user == null)
            {
                return null;
            }

            return new UserMeResponse
            {
                Id = user.Id,
                Username = user.Username,
                Email = user.Email,

                FullName = user.Profile?.FullName,
                Phone = user.Profile?.Phone,
                Gender = user.Profile?.Gender,
                DateOfBirth = user.Profile?.DateOfBirth,
                AvatarUrl = user.Profile?.AvatarUrl,
                Address = user.Profile?.Address,
                City = user.Profile?.City,

                Roles = user.UserRoles
                    .Select(ur => ur.Role.Name)
                    .ToList()
            };
        }

        // Hàm mapping
        private static AdminUserResponse MapAdminUser(SportHub.API.Entities.User user)
        {
            return new AdminUserResponse
            {
                Id = user.Id,
                Username = user.Username,
                Email = user.Email,
                FullName = user.Profile?.FullName,
                AvatarUrl = user.Profile?.AvatarUrl,

                Status = user.Status
                    .ToString()
                    .ToUpperInvariant(),

                Roles = user.UserRoles
                    .Select(ur => ur.Role.Name)
                    .ToList(),

                CreatedAt = user.CreatedAt
            };
        }
    }
}