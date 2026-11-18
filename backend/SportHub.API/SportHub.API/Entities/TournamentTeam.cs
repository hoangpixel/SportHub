namespace SportHub.API.Entities;

public sealed class TournamentTeam
{
    public int Id { get; set; }
    public int TournamentId { get; set; }
    public int TeamId { get; set; }
    public string RegistrationStatus { get; set; } = "PENDING";
    public int? SeedNumber { get; set; }
    public DateTime RegisteredAt { get; set; } = DateTime.UtcNow;
    public Tournament Tournament { get; set; } = null!;
    public Team Team { get; set; } = null!;
}
