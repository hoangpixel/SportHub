using SportHub.API.Domain.Ranking;
using SportHub.API.Repositories;

namespace SportHub.API.Services;

public sealed record PersonalMatchItem(int MatchId, int TournamentId, int RankSeasonId, int SportId,
    string? RoundName, DateTime? PlayedAt, int OwnTeamId, string? OwnTeamName, int OpponentTeamId,
    string? OpponentTeamName, int? OwnScore, int? OpponentScore, string? Result, string? ResultKind,
    string? TieBreakType, bool? WonTieBreak, long? ResultSequence, string? RatingPolicy,
    int? EloBefore, int? EloDelta, int? EloAfter, string? TierAfter, string RatingEvidence,
    string? MatchDetailUrl);

// Projection of immutable participant receipts, never the player's current rank or final snapshot.
public sealed class PersonalMatchHistoryReader(IPersonalMatchHistoryRepository repository)
{
    public async Task<SeasonPage<PersonalMatchItem>> MineAsync(int actor, int? sportId, int? rankSeasonId,
        string? result, int page, int size, CancellationToken token)
    {
        if (actor <= 0)
        {
            throw new ArgumentException("A valid authenticated account is required.");
        }
        RankSeasonAdminReader.Page(page, size);
        if (sportId is <= 0 || rankSeasonId is <= 0)
        {
            throw new ArgumentException("SportId and RankSeasonId must be positive.");
        }
        if (result is not (null or "WIN" or "LOSS" or "DRAW" or "FORFEIT"))
        {
            throw new ArgumentException("Invalid match result filter.");
        }
        var data = await repository.ReadAsync(actor, sportId, rankSeasonId, result, page, size, token);
        if (data.Items.Any(r => r.UserId != actor || sportId.HasValue && r.SportId != sportId ||
            rankSeasonId.HasValue && r.RankSeasonId != rankSeasonId))
        {
            throw new InvalidOperationException("Personal history scope mismatch.");
        }
        return new(data.Total, page, size, data.Items.Select(Project).ToArray());
    }

    public static PersonalMatchItem Project(PersonalMatchRow r)
    {
        var ownFirst = r.OwnTeamId == r.Team1Id;
        var opponent = ownFirst ? r.Team2Id : r.Team1Id;
        var score = ownFirst ? r.Score1 : r.Score2;
        var otherScore = ownFirst ? r.Score2 : r.Score1;
        var sideValid = r.Team1Id != r.Team2Id && (ownFirst || r.OwnTeamId == r.Team2Id);
        var tieBreakDraw = r.ResultKind == "DRAW_WITH_TIEBREAK" && score is >= 0 && score == otherScore &&
            r.TieBreakWinnerId == r.WinnerId && (r.WinnerId == r.Team1Id || r.WinnerId == r.Team2Id) &&
            !string.IsNullOrWhiteSpace(r.TieBreakType);
        var draw = tieBreakDraw
            || (r.ResultKind == "DRAW"
            && score is >= 0
            && score == otherScore
            && r.WinnerId is null
            && r.TieBreakWinnerId is null);
        var decisive = r.ResultKind == "NORMAL_WIN_LOSS"
            && score is >= 0
            && otherScore is >= 0
            && score != otherScore
            &&
            r.WinnerId == (score > otherScore ? r.OwnTeamId : opponent);
        var forfeit = r.ResultKind == "FORFEIT" && r.Result == "FORFEIT";
        var expected = draw ? "DRAW" : decisive ? (r.WinnerId == r.OwnTeamId ? "WIN" : "LOSS") : forfeit ? "FORFEIT" : null;
        var outcome = sideValid && r.Result == expected ? expected : null;
        var audited = r.StartedAt.HasValue && r.EndedAt >= r.StartedAt && r.RecordedAt == r.EndedAt &&
            r.AuditedAt == r.RecordedAt && r.ResultSequence is > 0;
        var receipt = outcome != null && audited && r.Before.HasValue && r.After.HasValue &&
            (long)r.Before.Value + r.Delta == r.After.Value
            &&
            (forfeit ? r.RatingPolicy == RankedMatchService.AdministrativePolicy
                && r.ProcessedAt == null
                && r.Delta == 0 :
                r.RatingPolicy == TeamEloPolicyV1.Identity && r.ProcessedAt == r.RecordedAt);
        var tier = receipt ? RankTierCalculator.Calculate(r.After!.Value).ToString() : null;
        // A missing historical tier may be derived from the evidenced historical Elo using the existing calculator.
        if (r.AfterTier != null && r.AfterTier != tier)
        {
            tier = null;
        }
        return new(r.MatchId, r.TournamentId, r.RankSeasonId, r.SportId, r.RoundName, r.EndedAt,
            r.OwnTeamId, r.OwnTeamName, opponent, r.OpponentTeamName, score, otherScore, outcome, r.ResultKind,
            r.TieBreakType, tieBreakDraw ? r.TieBreakWinnerId == r.OwnTeamId : null, r.ResultSequence, r.RatingPolicy,
            receipt ? r.Before : null, receipt ? r.Delta : null, receipt ? r.After : null, tier,
            receipt ? "PERSISTED_RECEIPT" : "NOT_VERIFIED", null); // No supported personal match-detail route yet.
    }
}
