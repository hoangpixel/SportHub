namespace SportHub.API.Entities;

public class TeamInvitation
{
    public int Id { get; set; }
    public int TeamId { get; set; }
    public int InviterUserId { get; set; }
    public int InviteeUserId { get; set; }
    public string Status { get; set; } = "PENDING";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? RespondedAt { get; set; }
    public Team Team { get; set; } = null!;
    public User Inviter { get; set; } = null!;
    public User Invitee { get; set; } = null!;
}
