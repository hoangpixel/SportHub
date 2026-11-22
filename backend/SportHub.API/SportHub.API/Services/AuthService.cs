using Microsoft.AspNetCore.Identity;
using SportHub.API.DTOs.Auth;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;
using SportHub.API.Helpers;

namespace SportHub.API.Services
{
    public class AuthService : IAuthService
    {
        private readonly IUserRepository _userRepository;
        private readonly IRoleRepository _roleRepository;
        private readonly IPasswordHasher<User> _passwordHasher;
        private readonly JwtHelper _jwtHelper;

        public AuthService(
            IUserRepository userRepository,
            IRoleRepository roleRepository,
            IPasswordHasher<User> passwordHasher,
            JwtHelper jwtHelper)
        {
            _userRepository = userRepository;
            _roleRepository = roleRepository;
            _passwordHasher = passwordHasher;
            _jwtHelper = jwtHelper;
        }

        public async Task<RegisterResponse> RegisterAsync(RegisterRequest request)
        {
            RequestValidation.Validate(request);
            string username = RequestValidation.Username(request.Username);
            string email = request.Email.Trim().ToLowerInvariant();

            // 1. Kiểm tra username
            bool usernameExists =
                await _userRepository.ExistsByUsernameAsync(username);

            if (usernameExists)
            {
                throw new ConflictException(
                    "Username đã tồn tại."
                );
            }

            // 2. Kiểm tra email
            bool emailExists =
                await _userRepository.ExistsByEmailAsync(email);

            if (emailExists)
            {
                throw new ConflictException(
                    "Email đã tồn tại."
                );
            }

            // 3. Tìm role mặc định USER
            Role? userRole =
                await _roleRepository.GetByNameAsync("USER");

            if (userRole == null)
            {
                throw new InvalidOperationException(
                    "Không tìm thấy role USER trong hệ thống."
                );
            }

            // 4. Tạo User
            var user = new User
            {
                Username = username,
                Email = email,
                Status = UserStatus.Active,
                CreatedAt = DateTime.Now
            };

            // 5. Hash password
            user.PasswordHash =
                _passwordHasher.HashPassword(
                    user,
                    request.Password
                );

            // 6. Tạo profile
            user.Profile = new UserProfile
            {
                FullName = request.FullName?.Trim(),
                CreatedAt = DateTime.Now,
                User = user
            };

            // 7. Gán role USER
            user.UserRoles.Add(new UserRole
            {
                User = user,
                Role = userRole,
                CreatedAt = DateTime.Now
            });

            // 8. Add User
            await _userRepository.AddAsync(user);

            // 9. Save xuống database
            await _userRepository.SaveChangesAsync();

            // 10. Trả DTO
            return new RegisterResponse
            {
                Id = user.Id,
                Username = user.Username,
                Email = user.Email,
                Role = userRole.Name
            };
        }

        public async Task<LoginResponse> LoginAsync(LoginRequest request)
        {
            RequestValidation.Validate(request);
            User? user =
                await _userRepository.GetByUsernameOrEmailAsync(
                    request.UsernameOrEmail
                );

            if (user == null)
            {
                throw new UnauthorizedAccessException(
                    "Tên đăng nhập/email hoặc mật khẩu không chính xác."
                );
            }

            var passwordResult =
                _passwordHasher.VerifyHashedPassword(
                    user,
                    user.PasswordHash,
                    request.Password
                );

            if (passwordResult ==
                PasswordVerificationResult.Failed)
            {
                throw new UnauthorizedAccessException(
                    "Tên đăng nhập/email hoặc mật khẩu không chính xác."
                );
            }

            if (user.Status != UserStatus.Active)
            {
                throw new UnauthorizedAccessException(
                    "Tài khoản hiện không hoạt động."
                );
            }

            var permissionNames = user.UserRoles
            .SelectMany(ur =>
                ur.Role.RolePermissions
                    .Select(rp => rp.Permission.Name)
            )
            .Distinct()
            .ToList();

            string token =
                _jwtHelper.GenerateToken(user);

            return new LoginResponse
            {
                AccessToken = token,

                UserId = user.Id,

                Username = user.Username,

                Email = user.Email,

                AvatarUrl = user.Profile?.AvatarUrl,

                Roles = user.UserRoles
                    .Select(ur => ur.Role.Name)
                    .ToList(),

                Permissions = permissionNames
            };
        }
    }
}
