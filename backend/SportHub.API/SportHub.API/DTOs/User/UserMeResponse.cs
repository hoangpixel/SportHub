namespace SportHub.API.DTOs.User
{
    public class UserMeResponse
    {
        public int Id { get; set; }

        public string Username { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;
        public bool HasPassword { get; set; }
        public bool GoogleLinked { get; set; }

        public string? FullName { get; set; }

        public string? Phone { get; set; }

        public string? Gender { get; set; }

        public DateTime? DateOfBirth { get; set; }

        public string? AvatarUrl { get; set; }

        public string? Address { get; set; }

        public string? City { get; set; }

        public string Status { get; set; } = string.Empty;

        public List<string> Roles { get; set; } = new();

        public List<string> Permissions { get; set; } = new();

        public DateTime CreatedAt { get; set; }
    }
}
