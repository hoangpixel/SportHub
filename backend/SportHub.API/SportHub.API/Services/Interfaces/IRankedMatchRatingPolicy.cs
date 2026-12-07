using SportHub.API.Enums;

namespace SportHub.API.Services.Interfaces;

public sealed record MatchRatingPlayer(int UserId, int TournamentTeamId, int Rating, RankTier Tier);
public sealed record MatchRatingInput(int MatchId, int SportId, int Team1Id, int Team2Id, int? WinnerId,
    IReadOnlyList<MatchRatingPlayer> Players, EloOutcome? Outcome = null);

// Team aggregation, allocation and draws require an approved business policy.
// A null decision blocks the complete result transaction, never returns partial success.
public interface IRankedMatchRatingPolicy
{
    string? PolicyId { get; }
    Task<IReadOnlyDictionary<int, int>?> CalculateAsync(
        MatchRatingInput input,
        CancellationToken cancellationToken = default);
}
