namespace SportHub.API.DTOs.Team;

public sealed class TeamInvitationResponse
{
    public int Id { get; set; }
    public int TeamId { get; set; }
    public string TeamName { get; set; } = string.Empty;
    public string SportName { get; set; } = string.Empty;
    public string TeamStatus { get; set; } = string.Empty;
    public string? LogoDisplayUrl { get; set; }
    public string? LogoUrl { get; set; }
    public string InviterName { get; set; } = string.Empty;
    public int InviteeUserId { get; set; }
    public string InviteeName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? RespondedAt { get; set; }
    public bool CanAccept { get; set; }
}
