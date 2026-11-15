namespace SportHub.API.DTOs;

public class TournamentDto
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int SportId { get; set; }
    public string SportName { get; set; } = string.Empty;
    public int? VenueId { get; set; }
    public string? VenueName { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string Status { get; set; } = "UPCOMING";
    public string BracketType { get; set; } = "SINGLE_ELIMINATION";
    public int MatchDurationMinutes { get; set; } = 90;
    public decimal EntryFee { get; set; }
    public int MaxTeams { get; set; } = 8;
    public int RegisteredTeamsCount { get; set; }
    public int MatchesCount { get; set; }
}

public class TournamentRoundDto
{
    public int Id { get; set; }
    public int TournamentId { get; set; }
    public int RoundNumber { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = "PENDING";
    public List<TournamentMatchDto> Matches { get; set; } = new();
}

public class TournamentMatchDto
{
    public int? RankSeasonId { get; set; }
    public DateTime? RatingProcessedAt { get; set; }
    public int Id { get; set; }
    public int TournamentId { get; set; }
    public int RoundId { get; set; }
    public string RoundName { get; set; } = string.Empty;
    public int MatchNumber { get; set; }
    public int? CourtId { get; set; }
    public string? CourtName { get; set; }
    public int? Team1Id { get; set; }
    public string? Team1Name { get; set; }
    public int? Team2Id { get; set; }
    public string? Team2Name { get; set; }
    public int Team1Score { get; set; }
    public int Team2Score { get; set; }
    public int? WinnerTeamId { get; set; }
    public string? WinnerTeamName { get; set; }
    public int? NextMatchId { get; set; }
    public string? NextMatchSlot { get; set; }
    public string Status { get; set; } = "SCHEDULED";
    public DateTime? ScheduledStartAt { get; set; }
    public DateTime? ScheduledEndAt { get; set; }
    public DateTime? ActualStartAt { get; set; }
    public DateTime? ActualEndAt { get; set; }
}

public class ScheduleMatchRequest
{
    public int CourtId { get; set; }
    public DateTime ScheduledStartAt { get; set; }
    public DateTime ScheduledEndAt { get; set; }
}

public class RecordMatchResultRequest
{
    public int Team1Score { get; set; }
    public int Team2Score { get; set; }
    public int? WinnerTeamId { get; set; }
}

public sealed class StartMatchRequest
{
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.MinLength(2)]
    public List<int> UserIds { get; set; } = [];
}
