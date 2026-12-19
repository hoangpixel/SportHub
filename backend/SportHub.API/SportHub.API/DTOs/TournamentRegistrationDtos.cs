using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs;

public sealed class CreateTournamentRequest
{
    [Range(1, int.MaxValue)] public int SportId { get; set; }
    [Required, MaxLength(200)] public string Name { get; set; } = "";
    [MaxLength(10000)] public string? Description { get; set; }
    [MaxLength(2048)] public string? ImageUrl { get; set; }
    [Range(1, int.MaxValue)] public int? VenueId { get; set; }
    [Range(typeof(decimal), "0", "9999999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] public decimal EntryFee { get; set; }
    [Range(1, 1440)] public int? MatchDurationMinutes { get; set; }
    [Required] public DateTime? StartDate { get; set; }
    [Required] public DateTime? EndDate { get; set; }
    [Required] public DateTime? RegistrationStart { get; set; }
    [Required] public DateTime? RegistrationEnd { get; set; }
    public SportHub.API.Domain.Tournament.TournamentOptions Options { get; set; } = new();
    public bool IsRanked { get; set; } = true;
    [Range(3, 32)] public int MaxTeams { get; set; } = 8;
    public string BracketType { get; set; } = "SINGLE_ELIMINATION";
}

public sealed class UpdateTournamentImageRequest
{
    [Required(AllowEmptyStrings = true), MaxLength(2048)] public string? ImageUrl { get; set; }
}

public sealed class TournamentStatusRequest
{
    [Required] public string Status { get; set; } = "";
    [MaxLength(500)] public string? Reason { get; set; }
}

public sealed class ExtendTournamentRequest
{
    [Required] public DateTime? EndDate { get; set; }
}

public sealed class UpdateTournamentMatchDurationRequest
{
    [Range(1, 1440)] public int MatchDurationMinutes { get; set; }
}

public sealed class TournamentRegistrationRequest
{
    [Range(1, int.MaxValue)] public int TeamId { get; set; }
    [Required, MinLength(1), MaxLength(100)] public List<int> UserIds { get; set; } = [];
}

public sealed class TournamentRosterRequest
{
    [Required, MinLength(1), MaxLength(100)] public List<int> UserIds { get; set; } = [];
}

public sealed class TournamentReviewRequest
{
    public bool Approve { get; set; }
}
