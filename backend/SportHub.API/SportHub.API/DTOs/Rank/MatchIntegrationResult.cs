namespace SportHub.API.DTOs.Rank;

public sealed record MatchIntegrationResult(bool Success, string Code, int? SeasonId = null);
