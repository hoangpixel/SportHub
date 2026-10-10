using Microsoft.AspNetCore.Identity;
using SportHub.API.DTOs.Common;
using SportHub.API.DTOs.User;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services
{
    public class UserService : IUserService
    {
        private readonly IUserRepository _userRepository;
        private readonly IRoleRepository _roleRepository;
        private readonly IPasswordHasher<User> _passwordHasher;

        public UserService(
            IUserRepository userRepository,
            IRoleRepository roleRepository,
            IPasswordHasher<User> passwordHasher)
        {
            _userRepository = userRepository;
            _roleRepository = roleRepository;
            _passwordHasher = passwordHasher;
        }

        // Lấy danh sách người dùng có tìm kiếm, lọc role/status và phân trang cho Admin
        public async Task<PagedResponse<AdminUserResponse>> GetUsersAsync(
            int page,
            int size,
            string? keyword = null,
            string? role = null,
            string? status = null)
        {
            var result = await _userRepository.GetPagedAsync(
                page,
                size,
                keyword,
                role,
                status
            );

            return new PagedResponse<AdminUserResponse>
            {
                Page = page,
                Size = size,
                TotalItems = result.TotalCount,
                TotalPages = (int)Math.Ceiling(result.TotalCount / (double)size),
                Items = result.Users.Select(MapAdminUser).ToList()
            };
        }

        // Lấy chi tiết một người dùng theo ID cho Admin
        public async Task<AdminUserResponse?> GetUserByIdAsync(int id)
        {
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null) return null;
            return MapAdminUser(user);
        }

        // Admin tạo người dùng mới
        public async Task<AdminUserResponse> CreateUserAsync(AdminCreateUserRequest request)
        {
            string username = request.Username.Trim();
            string email = request.Email.Trim().ToLowerInvariant();

            if (await _userRepository.ExistsByUsernameAsync(username))
            {
                throw new ConflictException("Username đã tồn tại.");
            }

            if (await _userRepository.ExistsByEmailAsync(email))
            {
                throw new ConflictException("Email đã tồn tại.");
            }

            if (!Enum.TryParse<UserStatus>(request.Status, true, out var userStatus))
            {
                userStatus = UserStatus.Active;
            }

            var user = new User
            {
                Username = username,
                Email = email,
                Status = userStatus,
                CreatedAt = DateTime.Now,
                Profile = new UserProfile
                {
                    FullName = request.FullName?.Trim(),
                    Phone = request.Phone?.Trim(),
                    Gender = request.Gender?.Trim(),
                    DateOfBirth = request.DateOfBirth,
                    AvatarUrl = request.AvatarUrl?.Trim(),
                    Address = request.Address?.Trim(),
                    City = request.City?.Trim(),
                    CreatedAt = DateTime.Now
                }
            };

            user.PasswordHash = _passwordHasher.HashPassword(user, request.Password);

            // Gán role
            var roleNames = request.Roles != null && request.Roles.Count > 0
                ? request.Roles.Select(r => r.Trim().ToUpperInvariant()).Distinct().ToList()
                : new List<string> { "USER" };

            var existingRoles = await _roleRepository.GetByNamesAsync(roleNames);
            if (existingRoles.Count == 0)
            {
                var defaultRole = await _roleRepository.GetByNameAsync("USER");
                if (defaultRole != null)
                {
                    existingRoles.Add(defaultRole);
                }
            }

            foreach (var r in existingRoles)
            {
                user.UserRoles.Add(new UserRole
                {
                    User = user,
                    RoleId = r.Id,
                    Role = r,
                    CreatedAt = DateTime.Now
                });
            }

            await _userRepository.AddAsync(user);
            await _userRepository.SaveChangesAsync();

            var createdUser = await _userRepository.GetByIdAsync(user.Id);
            return MapAdminUser(createdUser ?? user);
        }

        // Admin cập nhật thông tin người dùng
        public async Task<AdminUserResponse?> UpdateUserAsync(int id, AdminUpdateUserRequest request)
        {
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null) return null;

            if (user.Profile == null)
            {
                user.Profile = new UserProfile
                {
                    UserId = user.Id,
                    CreatedAt = DateTime.Now
                };
            }

            if (request.FullName != null) user.Profile.FullName = request.FullName.Trim();
            if (request.Phone != null) user.Profile.Phone = request.Phone.Trim();
            if (request.Gender != null) user.Profile.Gender = request.Gender.Trim();
            if (request.DateOfBirth.HasValue) user.Profile.DateOfBirth = request.DateOfBirth;
            if (request.AvatarUrl != null) user.Profile.AvatarUrl = request.AvatarUrl.Trim();
            if (request.Address != null) user.Profile.Address = request.Address.Trim();
            if (request.City != null) user.Profile.City = request.City.Trim();
            user.Profile.UpdatedAt = DateTime.Now;

            if (!string.IsNullOrWhiteSpace(request.Status))
            {
                if (Enum.TryParse<UserStatus>(request.Status, true, out var newStatus))
                {
                    user.Status = newStatus;
                }
                else
                {
                    throw new ArgumentException("Status không hợp lệ. Chỉ chấp nhận Active, Inactive hoặc Banned.");
                }
            }

            if (request.Roles != null && request.Roles.Count > 0)
            {
                var roleNames = request.Roles.Select(r => r.Trim().ToUpperInvariant()).Distinct().ToList();
                var existingRoles = await _roleRepository.GetByNamesAsync(roleNames);
                if (existingRoles.Count != roleNames.Count)
                {
                    throw new ArgumentException("Có role không tồn tại trong hệ thống.");
                }
                await _userRepository.ReplaceRolesAsync(user, existingRoles);
            }

            user.UpdatedAt = DateTime.Now;
            await _userRepository.SaveChangesAsync();

            var updatedUser = await _userRepository.GetByIdAsync(id);
            return MapAdminUser(updatedUser ?? user);
        }

        // Cập nhật trạng thái tài khoản của người dùng
        public async Task<AdminUserResponse?> UpdateStatusAsync(int id, string status)
        {
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null) return null;

            bool validStatus = Enum.TryParse<UserStatus>(
                status,
                true,
                out UserStatus newStatus
            );

            if (!validStatus)
            {
                throw new ArgumentException("Status không hợp lệ. Chỉ chấp nhận Active, Inactive hoặc Banned.");
            }

            user.Status = newStatus;
            user.UpdatedAt = DateTime.Now;

            await _userRepository.SaveChangesAsync();
            return MapAdminUser(user);
        }

        // Cập nhật danh sách Role của người dùng
        public async Task<AdminUserResponse?> UpdateRolesAsync(int id, List<string> roles)
        {
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null) return null;

            var normalizedRoles = roles
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Select(r => r.Trim().ToUpperInvariant())
                .Distinct()
                .ToList();

            if (normalizedRoles.Count == 0)
            {
                throw new ArgumentException("User phải có ít nhất một role.");
            }

            var existingRoles = await _roleRepository.GetByNamesAsync(normalizedRoles);
            if (existingRoles.Count != normalizedRoles.Count)
            {
                throw new ArgumentException("Có role không tồn tại trong hệ thống.");
            }

            await _userRepository.ReplaceRolesAsync(user, existingRoles);
            user.UpdatedAt = DateTime.Now;
            await _userRepository.SaveChangesAsync();

            var updatedUser = await _userRepository.GetByIdAsync(id);
            return MapAdminUser(updatedUser ?? user);
        }

        // Admin xóa người dùng
        public async Task<bool> DeleteUserAsync(int id)
        {
            var user = await _userRepository.GetByIdAsync(id);
            if (user == null) return false;

            _userRepository.Remove(user);
            await _userRepository.SaveChangesAsync();
            return true;
        }

        // Lấy thông tin tài khoản và hồ sơ của người dùng hiện tại
        public async Task<UserMeResponse?> GetCurrentUserAsync(int userId)
        {
            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null) return null;

            var permissions = user.UserRoles
                .SelectMany(ur => ur.Role.RolePermissions.Select(rp => rp.Permission.Name))
                .Distinct()
                .OrderBy(p => p)
                .ToList();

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
                Status = user.Status.ToString().ToUpperInvariant(),
                Roles = user.UserRoles
                    .Select(ur => ur.Role.Name)
                    .Distinct()
                    .ToList(),
                Permissions = permissions,
                CreatedAt = user.CreatedAt
            };
        }

        // Lấy UserSummaryDto dùng làm hợp đồng liên kết với các module khác (Huy, Đạt, Thắng, Nghĩa)
        public async Task<UserSummaryDto?> GetUserSummaryByIdAsync(int userId)
        {
            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null) return null;

            return new UserSummaryDto
            {
                Id = user.Id,
                FullName = user.Profile?.FullName ?? user.Username,
                AvatarUrl = user.Profile?.AvatarUrl,
                Roles = user.UserRoles.Select(ur => ur.Role.Name).Distinct().ToList()
            };
        }

        // Cập nhật thông tin hồ sơ cá nhân của người dùng
        public async Task<UserMeResponse?> UpdateProfileAsync(int userId, UpdateProfileRequest request)
        {
            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null) return null;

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
            if (!string.IsNullOrWhiteSpace(request.AvatarUrl))
            {
                user.Profile.AvatarUrl = request.AvatarUrl.Trim();
            }
            user.Profile.Address = request.Address?.Trim();
            user.Profile.City = request.City?.Trim();

            user.Profile.UpdatedAt = DateTime.Now;
            user.UpdatedAt = DateTime.Now;

            await _userRepository.SaveChangesAsync();

            return await GetCurrentUserAsync(userId);
        }

        // Xác thực mật khẩu cũ và cập nhật mật khẩu mới dưới dạng hash
        public async Task<bool> ChangePasswordAsync(int userId, ChangePasswordRequest request)
        {
            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null) return false;

            var verifyResult = _passwordHasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                request.OldPassword
            );

            if (verifyResult == PasswordVerificationResult.Failed)
            {
                throw new ArgumentException("Mật khẩu hiện tại không chính xác.");
            }

            if (request.OldPassword == request.NewPassword)
            {
                throw new ArgumentException("Mật khẩu mới phải khác mật khẩu hiện tại.");
            }

            user.PasswordHash = _passwordHasher.HashPassword(
                user,
                request.NewPassword
            );

            user.UpdatedAt = DateTime.Now;
            await _userRepository.SaveChangesAsync();
            return true;
        }

        // Cập nhật URL ảnh đại diện của người dùng
        public async Task<UserMeResponse?> UpdateAvatarAsync(int userId, string avatarUrl)
        {
            var user = await _userRepository.GetByIdAsync(userId);
            if (user == null) return null;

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

        // Chuyển Entity User thành DTO AdminUserResponse
        private static AdminUserResponse MapAdminUser(User user)
        {
            return new AdminUserResponse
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
                Status = user.Status.ToString().ToUpperInvariant(),
                Roles = user.UserRoles
                    .Select(ur => ur.Role.Name)
                    .Distinct()
                    .ToList(),
                CreatedAt = user.CreatedAt,
                UpdatedAt = user.UpdatedAt
            };
        }
    }
}