using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Enums;
using SportHub.API.Entities;
using SportHub.API.Repositories;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Candidate gate only. Runtime DI remains UnavailableSeasonMatchCompletionGate.
public sealed class MatchEvidenceCompletionGate(AppDbContext context, MatchIntegrationRepository store,
    RankedMatchService matches) : ISeasonMatchCompletionGate
{
    public async Task<bool> IsCompleteAsync(
        SeasonMatchCompletionRequest season,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.CurrentTransaction is null)
        {
            return false;
        }
        var current = await context.RankSeasons
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == season.SeasonId, cancellationToken);
        if (current is null
            || current.EnrollmentActivatedAt is null
            || current.SportId != season.SportId
            || current.Status != RankSeasonStatus.CLOSING
            || current.Version != season.Version)
        {
            return false;
        }
        var unbound = new List<int>();
        await using (var legacy = store.Command("""
            SELECT m.id FROM matches m JOIN tournaments t ON t.id=m.tournament_id
            WHERE t.sport_id=@sport AND t.is_ranked=1 AND m.rank_season_id IS NULL
                AND (m.actual_start_at IS NOT NULL OR m.status IN ('IN_PROGRESS','COMPLETED')
                    OR m.rating_processed_at IS NOT NULL OR m.result_recorded_at IS NOT NULL
                    OR EXISTS(SELECT 1 FROM match_participants p WHERE p.match_id=m.id))
            """, ("@sport", season.SportId)))
        await using (var reader = await legacy.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken))
            {
                unbound.Add(reader.GetInt32(0));
            }
        var ids = new List<int>();
        await using (var command = store.Command("SELECT id FROM matches WHERE rank_season_id=@season ORDER BY result_sequence,id", ("@season", season.SeasonId)))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
            while (await reader.ReadAsync(cancellationToken))
            {
                ids.Add(reader.GetInt32(0));
            }
        var graph = await store.EvidenceAsync(ids.Concat(unbound), cancellationToken);
        var ranks = await context.UserSportRanks
            .AsNoTracking()
            .Where(r => r.SportId == season.SportId)
            .ToListAsync(cancellationToken);
        var enrollments = await context.UserSeasonEnrollments
            .AsNoTracking()
            .Where(e => e.SeasonId == season.SeasonId)
            .ToListAsync(cancellationToken);
        return await CapturedAsync(current, graph, ranks, enrollments, cancellationToken);
    }

    internal async Task<bool> CapturedAsync(
        RankSeason current,
        IReadOnlyDictionary<int, MatchEvidenceRow> graph,
        IReadOnlyList<UserSportRank> ranks,
        IReadOnlyList<UserSeasonEnrollment> enrollments,
        CancellationToken cancellationToken)
    {
        if (context.Database.CurrentTransaction is null
            || current.EnrollmentActivatedAt is null
            || current.Status != RankSeasonStatus.CLOSING)
        {
            return false;
        }
        var season = current;
        foreach (var row in graph.Values.Where(r => r.Match.SeasonId is null))
        {
            if (row.Match.Kind != "WALKOVER" || !await matches.EvidenceCapturedAsync(row, true, cancellationToken))
            {
                return false;
            }
        }
        var ids = graph.Values
            .Where(r => r.Match.SeasonId == season.Id)
            .OrderBy(r => r.Match.ResultSequence)
            .ThenBy(r => r.Match.Id)
            .Select(r => r.Match.Id)
            .ToList();
        // An empty match set does not establish eligibility for automatic finalization.
        if (ids.Count == 0 || current.ResultSequence != ids.Count)
        {
            return false;
        }
        var receipts = new List<SequencedReceipt>();
        long sequence = 0;
        foreach (var id in ids)
        {
            var row = graph[id];
            var match = row.Match;
            var history = row.History;
            if (match is null
                || !match.Ranked
                || match.ResultSequence != ++sequence
                || !RankedMatchService.ValidSeason(match, current)
                ||
                !await matches.EvidenceCapturedAsync(row, true, cancellationToken))
            {
                return false;
            }
            receipts.AddRange(history.Select(item => new SequencedReceipt(sequence, match, item)));
        }
        if (enrollments.Count != ranks.Count
            || receipts.Any(receipt => ranks.All(rank => rank.UserId != receipt.History.UserId)))
        {
            return false;
        }
        var byUser = receipts
            .GroupBy(r => r.History.UserId)
            .ToDictionary(g => g.Key, g => g
            .OrderBy(r => r.Sequence)
            .ToArray());
        foreach (var rank in ranks)
        {
            var enrollment = enrollments.SingleOrDefault(e => e.UserId == rank.UserId);
            var player = byUser.GetValueOrDefault(rank.UserId) ?? [];
            if (RankReceiptEvidence.Assess(current, rank, enrollment, player).Any(f => f.BlocksEvidence))
            {
                return false;
            }
        }
        return true;
    }
}
