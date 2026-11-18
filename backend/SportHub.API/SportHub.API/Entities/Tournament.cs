namespace SportHub.API.Entities;

public sealed class Tournament
{
    public int Id { get; set; }
    public int SportId { get; set; }
    public int? VenueId { get; set; }
    public int CreatedBy { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime? RegistrationStart { get; set; }
    public DateTime? RegistrationEnd { get; set; }
    public int MaxTeams { get; set; } = 8;
    public decimal EntryFee { get; set; }
    public string BracketType { get; set; } = "SINGLE_ELIMINATION";
    public bool AutoGenerateBracket { get; set; } = true;
    public int? MatchDurationMinutes { get; set; }
    public int BreakDurationMinutes { get; set; } = 5;
    public bool IsRanked { get; set; } = true;
    public int? MinRatingPoints { get; set; }
    public int? MaxRatingPoints { get; set; }
    public string RankEligibilityRule { get; set; } = "ALL_MEMBERS";
    public string Status { get; set; } = "UPCOMING";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public Sport Sport { get; set; } = null!;
    public Venue? Venue { get; set; }
    public User Creator { get; set; } = null!;
    public ICollection<TournamentTeam> Teams { get; set; } = new List<TournamentTeam>();
}
