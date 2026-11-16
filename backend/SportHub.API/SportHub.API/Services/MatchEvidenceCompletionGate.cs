using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Not the runtime default: Season enrollment and historical counter baselines remain unproven.
public sealed class MatchEvidenceCompletionGate(AppDbContext context, MatchIntegrationRepository store,
    RankedMatchService matches) : ISeasonMatchCompletionGate
{
    public async Task<bool> IsCompleteAsync(SeasonMatchCompletionRequest season, CancellationToken cancellationToken = default)
    {
        if (context.Database.CurrentTransaction is null) return false;
        var current = await context.RankSeasons.AsNoTracking().SingleOrDefaultAsync(s => s.Id == season.SeasonId, cancellationToken);
        if (current is null || current.SportId != season.SportId || current.Status != RankSeasonStatus.CLOSING || current.Version != season.Version) return false;
        var unbound = new List<int>();
        await using (var legacy = store.Command("""
            SELECT m.id FROM matches m JOIN tournaments t ON t.id=m.tournament_id
            WHERE t.sport_id=@sport AND t.is_ranked=1 AND m.rank_season_id IS NULL
                AND (m.actual_start_at IS NOT NULL OR m.status IN ('IN_PROGRESS','COMPLETED')
                    OR m.rating_processed_at IS NOT NULL OR m.result_recorded_at IS NOT NULL
                    OR EXISTS(SELECT 1 FROM match_participants p WHERE p.match_id=m.id))
            """, ("@sport", season.SportId)))
        await using (var reader = await legacy.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken)) unbound.Add(reader.GetInt32(0));
        foreach (var id in unbound)
        {
            var match = await store.FindAsync(id, false, cancellationToken);
            if (match is null || match.Kind != "WALKOVER" || !await matches.EvidenceValidAsync(match, await store.HistoryAsync(id, cancellationToken), true, cancellationToken)) return false;
        }
        var ids = new List<int>();
        await using (var command = store.Command("SELECT id FROM matches WHERE rank_season_id=@season ORDER BY id", ("@season", season.SeasonId)))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken)) ids.Add(reader.GetInt32(0));
        // No positive provenance evidence is not evidence of completion.
        if (ids.Count == 0) return false;
        var receipts = new List<(DateTime At, int MatchId, MatchHistory History)>();
        foreach (var id in ids)
        {
            var match = await store.FindAsync(id, false, cancellationToken);
            var history = await store.HistoryAsync(id, cancellationToken);
            if (match is null || !match.Ranked || !RankedMatchService.ValidSeason(match, current) ||
                !await matches.EvidenceValidAsync(match, history, true, cancellationToken)) return false;
            receipts.AddRange(history.Select(item => (match.AuditedAt!.Value, match.Id, item)));
        }
        var ranks = await context.UserSportRanks.AsNoTracking().Where(r => r.SportId == season.SportId).ToListAsync(cancellationToken);
        if (receipts.Any(receipt => ranks.All(rank => rank.UserId != receipt.History.UserId))) return false;
        foreach (var rank in ranks)
        {
            var player = receipts.Where(receipt => receipt.History.UserId == rank.UserId)
                .OrderBy(receipt => receipt.At).ThenBy(receipt => receipt.MatchId).Select(receipt => receipt.History).ToArray();
            if (rank.RankedMatches != player.Count(p => p.Result is "WIN" or "LOSS" or "DRAW") || rank.Wins != player.Count(p => p.Result == "WIN") ||
                rank.Losses != player.Count(p => p.Result == "LOSS") || rank.Draws != player.Count(p => p.Result == "DRAW") ||
                rank.RankTier != Domain.Ranking.RankTierCalculator.Calculate(rank.RatingPoints)) return false;
            for (var index = 1; index < player.Length; index++)
                if (player[index].Before != player[index - 1].After) return false;
            if (player.Length > 0 && (player[^1].After != rank.RatingPoints || player[^1].AfterTier != rank.RankTier.ToString())) return false;
        }
        return true;
    }
}
