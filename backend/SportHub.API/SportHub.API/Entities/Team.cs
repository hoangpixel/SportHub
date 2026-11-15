namespace SportHub.API.Entities;

public class Team
{
    public int Id { get; set; }
    public int OwnerUserId { get; set; }
    public int SportId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? LogoUrl { get; set; }
    public string Status { get; set; } = "ACTIVE";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public User Owner { get; set; } = null!;
    public Sport Sport { get; set; } = null!;
    public ICollection<TeamMember> Members { get; set; } = new List<TeamMember>();
}
