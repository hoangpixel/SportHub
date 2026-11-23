using SportHub.API.Enums;

namespace SportHub.API.Entities
{
    public class User
    {
        public int Id { get; set; }

        public string Username { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string? PasswordHash { get; set; }

        public ICollection<UserAuthProvider> AuthProviders { get; set; } = new List<UserAuthProvider>();

        public UserStatus Status { get; set; } = UserStatus.Active;

        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public DateTime? UpdatedAt { get; set; }


        // User 1 - 1 UserProfile
        public UserProfile? Profile { get; set; }


        // User N - N Role
        public ICollection<UserRole> UserRoles { get; set; }
            = new List<UserRole>();
        
        // User N - 1 UserSportRank
        public ICollection<UserSportRank> SportRanks { get; set; }
            = new List<UserSportRank>();
    }
}
