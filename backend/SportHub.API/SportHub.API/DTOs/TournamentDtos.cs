using SportHub.API.Domain.Tournament;

namespace SportHub.API.DTOs;

public sealed record TournamentStandingDto(
    int TeamId,
    string? TeamName,
    int Played,
    int Wins,
    int Draws,
    int Losses,
    int GoalDifference,
    int Points,
    int Rank,
    int GoalsFor,
    int GoalsAgainst,
    int FairPlay,
    string Group,
    int? DrawLot);

public class TournamentDto
{
    public string? CancellationReason { get; set; }
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? ImageUrl { get; set; }
    public string? ImageDisplayUrl { get; set; }
    public int SportId { get; set; }
    public string SportName { get; set; } = string.Empty;
    public int? VenueId { get; set; }
    public string? VenueName { get; set; }
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public string Status { get; set; } = "UPCOMING";
    public string BracketType { get; set; } = "SINGLE_ELIMINATION";
    public int? MatchDurationMinutes { get; set; }
    public bool CanEditMatchDuration { get; set; }
    public decimal EntryFee { get; set; }
    public int MaxTeams { get; set; } = 8;
    public int RegisteredTeamsCount { get; set; }
    public int MatchesCount { get; set; }
    public TournamentOptions? Options { get; set; }
    public int CreatedBy { get; set; }
    public DateTime? RegistrationStart { get; set; }
    public DateTime? RegistrationEnd { get; set; }
    public int ApprovedTeamsCount { get; set; }
    public bool CanManage { get; set; }
    public bool RegistrationLocked { get; set; }
    public bool IsRanked { get; set; }
    public int? MinRatingPoints { get; set; }
    public int? MaxRatingPoints { get; set; }
    public string RankEligibilityRule { get; set; } = "ALL_MEMBERS";
    public int BreakDurationMinutes { get; set; }
    public bool AutoGenerateBracket { get; set; }
}

public sealed record CompetitiveMatchScore(
    int? PenaltiesHome,
    int? PenaltiesAway,
    Cards? HomeCards,
    Cards? AwayCards);

public class TournamentRoundDto
{
    public int Id { get; set; }
    public int TournamentId { get; set; }
    public string? GroupName { get; set; }
    public int RoundNumber { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = "PENDING";
    public List<TournamentMatchDto> Matches { get; set; } = new();
}

public class TournamentMatchDto
{
    public CompetitiveMatchScore? CompetitiveScore { get; set; }
    public bool IsThirdPlace { get; set; }
    public int? RankSeasonId { get; set; }
    public DateTime? RatingProcessedAt { get; set; }
    public long? ResultSequence { get; set; }
    public int Id { get; set; }
    public int TournamentId { get; set; }
    public int RoundId { get; set; }
    public string RoundName { get; set; } = string.Empty;
    public int MatchNumber { get; set; }
    public int? CourtId { get; set; }
    public string? CourtName { get; set; }
    public int? Team1Id { get; set; }
    public string? Team1Name { get; set; }
    public string? Team1LogoUrl { get; set; }
    public int? Team2Id { get; set; }
    public string? Team2Name { get; set; }
    public string? Team2LogoUrl { get; set; }
    public int? Team1Score { get; set; }
    public int? Team2Score { get; set; }
    public string? ResultKind { get; set; }
    public string? RatingOutcome { get; set; }
    public DateTime? ResultAuditedAt { get; set; }
    public string? RatingPolicy { get; set; }
    public int? ForfeitingTeamId { get; set; }
    public string? Reason { get; set; }
    public string? TieBreakType { get; set; }
    public int? TieBreakWinnerTeamId { get; set; }
    public int? TieBreakRecordedBy { get; set; }
    public DateTime? TieBreakRecordedAt { get; set; }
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
    // Timestamps without an offset are interpreted in Vietnam time (UTC+07:00).
    public DateTime ScheduledStartAt { get; set; }
    public DateTime ScheduledEndAt { get; set; }
}

public class RecordMatchResultRequest
{
    public int? Team1Score { get; set; }
    public int? Team2Score { get; set; }
    public int? WinnerTeamId { get; set; }
    public string Kind { get; set; } = "NORMAL";
    public int? ForfeitingTeamId { get; set; }
    public string? Reason { get; set; }
    public string? TieBreakType { get; set; }
    public int? TieBreakWinnerTeamId { get; set; }
    public int? PenaltiesHome { get; set; }
    public int? PenaltiesAway { get; set; }
    public Cards? HomeCards { get; set; }
    public Cards? AwayCards { get; set; }
    public Rank.MatchResultCommand ToCommand() =>
        new(
        Team1Score,
        Team2Score,
        WinnerTeamId,
        Kind,
        TieBreakWinnerTeamId,
        TieBreakType,
        ForfeitingTeamId,
        Reason,
        PenaltiesHome is null
            && PenaltiesAway is null
            && HomeCards is null
            && AwayCards is null ? null : new(
            PenaltiesHome,
            PenaltiesAway,
            HomeCards,
            AwayCards));
}

public sealed class StartMatchRequest
{
    [System.ComponentModel.DataAnnotations.Required]
    [System.ComponentModel.DataAnnotations.MinLength(2)]
    public List<int> UserIds { get; set; } = [];
}

/// <summary>Confirms the additional Fair Play penalties for both teams in a group-stage match.</summary>
public sealed record MatchSportsmanshipRequest
{
    [System.ComponentModel.DataAnnotations.Range(0, int.MaxValue)]
    public required int Team1Penalty { get; init; }

    [System.ComponentModel.DataAnnotations.Range(0, int.MaxValue)]
    public required int Team2Penalty { get; init; }
}

/// <summary>Reports the immutable Fair Play confirmation saved for a match.</summary>
public sealed record MatchSportsmanshipConfirmationResponse(
    int MatchId, int Team1Penalty, int Team2Penalty, string Status);
