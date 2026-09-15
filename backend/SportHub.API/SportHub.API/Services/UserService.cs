using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.User;
using SportHub.API.Enums;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;
using Microsoft.AspNetCore.Identity;
using SportHub.API.Entities;

namespace SportHub.API.Services
{
    public class UserService : IUserService
    {
        private readonly IUserRepository _userRepository;
        private readonly IRoleRepository _roleRepository;
        private readonly IPasswordHasher<User> _passwordHasher;

        // Inject Repository và PasswordHasher phục vụ nghiệp vụ User
        public UserService(IUserRepository userRepository, IRoleRepository roleRepository, IPasswordHasher<User> passwordHasher)
        {
            _userRepository = userRepository;
            _roleRepository = roleRepository;
            _passwordHasher = passwordHasher;
        }

        // Lấy danh sách người dùng có tìm kiếm và phân trang cho Admin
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

        // Lấy chi tiết một người dùng theo ID cho Admin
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

        // Cập nhật trạng thái tài khoản của người dùng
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

        // Cập nhật danh sách Role của người dùng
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

        // Lấy thông tin tài khoản và hồ sơ của người dùng hiện tại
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

        // Chuyển Entity User thành DTO AdminUserResponse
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

        // Cập nhật thông tin hồ sơ cá nhân của người dùng
        public async Task<UserMeResponse?> UpdateProfileAsync(int userId, UpdateProfileRequest request)
        {
            var user = await _userRepository.GetByIdAsync(userId);

            if (user == null)
            {
                return null;
            }

            if (user.Profile == null)
            {
                user.Profile = new UserProfile
                {
                    UserId = user.Id,
                    CreatedAt = DateTime.Now
                };
            }

            user.Profile.FullName = request.FullName?.Trim();
            user.Profile.Phone = request.Phone?.Trim();
            user.Profile.Gender = request.Gender?.Trim();
            user.Profile.DateOfBirth = request.DateOfBirth;
            user.Profile.AvatarUrl = request.AvatarUrl?.Trim();
            user.Profile.Address = request.Address?.Trim();
            user.Profile.City = request.City?.Trim();

            user.Profile.UpdatedAt = DateTime.Now;
            user.UpdatedAt = DateTime.Now;

            await _userRepository.SaveChangesAsync();

            return new UserMeResponse
            {
                Id = user.Id,
                Username = user.Username,
                Email = user.Email,

                FullName = user.Profile.FullName,
                Phone = user.Profile.Phone,
                Gender = user.Profile.Gender,
                DateOfBirth = user.Profile.DateOfBirth,
                AvatarUrl = user.Profile.AvatarUrl,
                Address = user.Profile.Address,
                City = user.Profile.City,

                Roles = user.UserRoles
                    .Select(ur => ur.Role.Name)
                    .Distinct()
                    .ToList()
            };
        }

        // Xác thực mật khẩu cũ và cập nhật mật khẩu mới dưới dạng hash
        public async Task<bool> ChangePasswordAsync(int userId, ChangePasswordRequest request)
        {
            var user = await _userRepository.GetByIdAsync(userId);

            if (user == null)
            {
                return false;
            }

            var verifyResult =
                _passwordHasher.VerifyHashedPassword(
                    user,
                    user.PasswordHash,
                    request.OldPassword
                );

            if (verifyResult ==
                PasswordVerificationResult.Failed)
            {
                throw new ArgumentException(
                    "Mật khẩu hiện tại không chính xác."
                );
            }

            if (request.OldPassword == request.NewPassword)
            {
                throw new ArgumentException(
                    "Mật khẩu mới phải khác mật khẩu hiện tại."
                );
            }

            user.PasswordHash =
                _passwordHasher.HashPassword(
                    user,
                    request.NewPassword
                );

            user.UpdatedAt = DateTime.Now;

            await _userRepository.SaveChangesAsync();

            return true;
        }

        // Cập nhật URL ảnh đại diện của người dùng
        public async Task<UserMeResponse?> UpdateAvatarAsync(
            int userId,
            string avatarUrl)
        {
            var user =
                await _userRepository.GetByIdAsync(userId);

            if (user == null)
            {
                return null;
            }

            if (user.Profile == null)
            {
                user.Profile = new UserProfile
                {
                    UserId = user.Id,
                    CreatedAt = DateTime.Now
                };
            }

            user.Profile.AvatarUrl = avatarUrl;
            user.Profile.UpdatedAt = DateTime.Now;

            user.UpdatedAt = DateTime.Now;

            await _userRepository.SaveChangesAsync();

            return await GetCurrentUserAsync(userId);
        }
    }
}