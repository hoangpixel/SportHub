using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs;

public sealed class TournamentWriteRequest
{
    [Required, StringLength(200)] public string Name { get; set; } = string.Empty;
    [StringLength(10000)] public string? Description { get; set; }
    [Range(1, int.MaxValue)] public int SportId { get; set; }
    [Range(1, int.MaxValue)] public int? VenueId { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime RegistrationStart { get; set; }
    public DateTime RegistrationEnd { get; set; }
    [Range(2, 1024)] public int MaxTeams { get; set; } = 8;
    [Range(typeof(decimal), "0", "9999999999.99", ParseLimitsInInvariantCulture = true)] public decimal EntryFee { get; set; }
    public string Status { get; set; } = "UPCOMING";
    [Range(1, 1440)] public int? MatchDurationMinutes { get; set; }
}

public sealed class TournamentRegistrationRequest
{
    [Range(1, int.MaxValue)] public int TeamId { get; set; }
}

public sealed class TournamentReviewRequest
{
    [Required, RegularExpression("^(APPROVED|REJECTED)$")] public string Status { get; set; } = string.Empty;
}

public sealed class TournamentRegistrationDto
{
    public int Id { get; init; }
    public int TournamentId { get; init; }
    public int TeamId { get; init; }
    public string TeamName { get; init; } = string.Empty;
    public string RegistrationStatus { get; init; } = string.Empty;
    public int? SeedNumber { get; init; }
    public DateTime RegisteredAt { get; init; }
}
