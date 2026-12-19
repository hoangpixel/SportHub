namespace SportHub.API.DTOs.Rank;

public sealed record MatchResultCommand(
    int? Team1Score = null, int? Team2Score = null, int? WinnerTeamId = null,
    string Kind = "NORMAL", int? TieBreakWinnerTeamId = null, string? TieBreakType = null,
    int? ForfeitingTeamId = null, string? Reason = null, CompetitiveMatchScore? CompetitiveScore = null);
