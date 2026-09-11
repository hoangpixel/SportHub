namespace SportHub.API.DTOs.User
{
    public class AdminUserResponse
    {
        public int Id { get; set; }

        public string Username { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string? FullName { get; set; }

        public string? AvatarUrl { get; set; }

        public string Status { get; set; } = string.Empty;

        public List<string> Roles { get; set; } = new();

        public DateTime CreatedAt { get; set; }
    }
}