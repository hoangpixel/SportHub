using SportHub.API.DTOs.User;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services
{
    public class UserService : IUserService
    {
        private readonly IUserRepository _userRepository;

        public UserService(IUserRepository userRepository)
        {
            _userRepository = userRepository;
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
    }
}