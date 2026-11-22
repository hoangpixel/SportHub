namespace SportHub.API.DTOs.User
{
    public class UserSummaryDto
    {
        public int Id { get; set; }
        public string? FullName { get; set; }
        public string? AvatarUrl { get; set; }
        public List<string> Roles { get; set; } = new();
    }
}
