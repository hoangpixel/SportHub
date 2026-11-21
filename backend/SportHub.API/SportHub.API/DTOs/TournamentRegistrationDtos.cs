using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs;

public sealed class CreateTournamentRequest
{
    [Range(1, int.MaxValue)] public int SportId { get; set; }
    [Required, MaxLength(200)] public string Name { get; set; } = "";
    [Required] public DateTime? StartDate { get; set; }
    [Required] public DateTime? EndDate { get; set; }
    [Required] public DateTime? RegistrationStart { get; set; }
    [Required] public DateTime? RegistrationEnd { get; set; }
    public bool IsRanked { get; set; } = true;
    [Range(8, 8)] public int MaxTeams { get; set; } = 8;
    public string BracketType { get; set; } = "SINGLE_ELIMINATION";
}

public sealed class TournamentStatusRequest
{
    [Required] public string Status { get; set; } = "";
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
