using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Repositories;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Candidate gate only. Runtime DI remains UnavailableSeasonMatchCompletionGate.
public sealed class MatchEvidenceCompletionGate(AppDbContext context, MatchIntegrationRepository store,
    RankedMatchService matches) : ISeasonMatchCompletionGate
{
    public async Task<bool> IsCompleteAsync(SeasonMatchCompletionRequest season, CancellationToken cancellationToken = default)
    {
        if (context.Database.CurrentTransaction is null) return false;
        var current = await context.RankSeasons.AsNoTracking().SingleOrDefaultAsync(s => s.Id == season.SeasonId, cancellationToken);
        if (current is null || current.EnrollmentActivatedAt is null || current.SportId != season.SportId || current.Status != RankSeasonStatus.CLOSING || current.Version != season.Version) return false;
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
        await using (var command = store.Command("SELECT id FROM matches WHERE rank_season_id=@season ORDER BY result_sequence,id", ("@season", season.SeasonId)))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken)) ids.Add(reader.GetInt32(0));
        // An empty match set does not establish eligibility for automatic finalization.
        if (ids.Count == 0 || current.ResultSequence != ids.Count) return false;
        var receipts = new List<(long Sequence, MatchRecord Match, MatchHistory History)>();
        long sequence = 0;
        foreach (var id in ids)
        {
            var match = await store.FindAsync(id, false, cancellationToken);
            var history = await store.HistoryAsync(id, cancellationToken);
            if (match is null || !match.Ranked || match.ResultSequence != ++sequence || !RankedMatchService.ValidSeason(match, current) ||
                !await matches.EvidenceValidAsync(match, history, true, cancellationToken)) return false;
            receipts.AddRange(history.Select(item => (sequence, match, item)));
        }
        var ranks = await context.UserSportRanks.AsNoTracking().Where(r => r.SportId == season.SportId).ToListAsync(cancellationToken);
        var enrollments = await context.UserSeasonEnrollments.AsNoTracking().Where(e => e.SeasonId == season.SeasonId).ToListAsync(cancellationToken);
        if (enrollments.Count != ranks.Count || receipts.Any(receipt => ranks.All(rank => rank.UserId != receipt.History.UserId))) return false;
        foreach (var rank in ranks)
        {
            var enrollment = enrollments.SingleOrDefault(e => e.UserId == rank.UserId);
            if (enrollment is null || !enrollment.Matches(current, rank)) return false;
            var player = receipts.Where(r => r.History.UserId == rank.UserId).OrderBy(r => r.Sequence).ToArray();
            if (rank.RankedMatches - enrollment.BaselineRankedMatches != player.Count(p => p.History.Result is "WIN" or "LOSS" or "DRAW") ||
                rank.Wins - enrollment.BaselineWins != player.Count(p => p.History.Result == "WIN") ||
                rank.Losses - enrollment.BaselineLosses != player.Count(p => p.History.Result == "LOSS") ||
                rank.Draws - enrollment.BaselineDraws != player.Count(p => p.History.Result == "DRAW")) return false;
            var rating = enrollment.InitialRating;
            foreach (var receipt in player)
            {
                if (receipt.Match.StartedAt < enrollment.EnrolledAt || receipt.Match.StartVersion < enrollment.ActivationVersion ||
                    receipt.History.Before != rating) return false;
                rating = receipt.History.After!.Value;
            }
            if (rating != rank.RatingPoints) return false;
        }
        return true;
    }
}
