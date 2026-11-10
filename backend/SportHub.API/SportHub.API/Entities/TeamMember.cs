namespace SportHub.API.Entities;

public class TeamMember
{
    public int Id { get; set; }
    public int TeamId { get; set; }
    public int UserId { get; set; }
    public string TeamRole { get; set; } = "MEMBER";
    public string Status { get; set; } = "ACTIVE";
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
    public Team Team { get; set; } = null!;
    public User User { get; set; } = null!;
}
