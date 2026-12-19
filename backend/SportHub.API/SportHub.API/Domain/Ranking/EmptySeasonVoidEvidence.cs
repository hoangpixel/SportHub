using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Repositories;
using SportHub.API.Services;

namespace SportHub.API.Domain.Ranking;

public sealed record EmptyVoidAssessment(
    bool Eligible,
    string Code,
    string? Classification = null,
    string? Fingerprint = null);

public static class EmptySeasonVoidEvidence
{
    public static bool HasActivity(
        MatchRecord m,
        int receiptCount) =>
        m.Status is "IN_PROGRESS" or "COMPLETED"
        || receiptCount > 0
        ||
        m.SeasonId is not null
        || m.StartVersion is not null
        || m.RosterCount is not null
        || m.StartedAt is not null
        || m.StartedBy is not null
        ||
        m.ProcessedAt is not null
        || m.RecordedAt is not null
        || m.RecordedBy is not null
        || m.EndedAt is not null
        || m.AuditedAt is not null
        ||
        m.PolicyId is not null
        || m.ResultSequence is not null
        || m.Kind is not null
        || m.Outcome is not null
        || m.Reason is not null
        ||
        m.Score1 is not null and not 0
        || m.Score2 is not null and not 0
        || m.Winner is not null
        || m.ForfeitingTeam is not null
        ||
        m.TieBreakType is not null
        || m.TieBreakWinner is not null
        || m.TieBreakActor is not null
        || m.TieBreakAt is not null;

    // Caller owns Sport -> Season barrier in READ COMMITTED; no stale readiness artifact is accepted.
    public static async Task<EmptyVoidAssessment> AssessAsync(
        AppDbContext c,
        RankSeason season,
        CancellationToken token = default)
    {
        if (c.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("VOID evidence requires the caller's Sport transaction.");
        }
        if (season.Status == Enums.RankSeasonStatus.UPCOMING)
        {
            if (season.Version != 1 || season.EnrollmentActivatedAt is not null || season.ResultSequence != 0 ||
                await c.UserSeasonEnrollments.AnyAsync(e => e.SeasonId == season.Id, token) ||
                await c.UserSeasonRankResults.AnyAsync(r => r.SeasonId == season.Id, token))
            {
                return new(false, "SeasonHasRankedActivity");
            }
            var repository = new MatchIntegrationRepository(c);
            await using var check = repository.Command("SELECT EXISTS(SELECT 1 FROM matches WHERE rank_season_id=@season)", ("@season", season.Id));
            if (Convert.ToInt32(await check.ExecuteScalarAsync(token)) != 0)
            {
                return new(false, "BoundMatchPreventsVoid");
            }
            return new(true, "Eligible", "B", SeasonFinalizationInspector.Hash(new
            {
                season.Id,
                season.SportId,
                season.Version,
                season.Status,
                season.StartAt,
                season.EndAt,
                NoBoundActivity = true
            }));
        }
        if (season.EnrollmentActivatedAt is null || season.Version < 3)
        {
            return new(false, "MissingActivationProof");
        }
        if (season.ResultSequence != 0 || await c.UserSeasonRankResults.AnyAsync(r => r.SeasonId == season.Id, token))
        {
            return new(false, "SeasonHasRankedActivity");
        }
        var store = new MatchIntegrationRepository(c);
        var ids = new List<int>();
        await using (var q = store.Command(
            "SELECT m.id FROM matches m JOIN tournaments t ON t.id=m.tournament_id WHERE t.sport_id=@sport OR m.rank_season_id=@season ORDER BY m.id",
            ("@sport", season.SportId),
            ("@season", season.Id)))
        await using (var r = await q.ExecuteReaderAsync(token))
            while (await r.ReadAsync(token))
            {
                ids.Add(r.GetInt32(0));
            }
        var validator = new RankedMatchService(
            c,
            store,
            new TeamEloPolicyV1(new EloRatingService()),
            TimeProvider.System);
        var observed = new List<object>();
        var walkovers = 0;
        foreach (var id in ids)
        {
            var m = (await store.FindAsync(id, true, token))!;
            var history = await store.HistoryAsync(id, token);
            if (m.SeasonId == season.Id)
            {
                return new(false, "BoundMatchPreventsVoid");
            }
            if (!m.Ranked || m.SeasonId is not null || !HasActivity(m, history.Count))
            {
                continue;
            }
            if (m.Kind != "WALKOVER" || !await validator.EvidenceValidAsync(m, history, true, token) ||
                (await store.RosterAsync(m, token, lockEligibility: false)).Count == 0)
            {
                return new(false, "UnboundLegacyOrPendingActivity");
            }
            if (m.RecordedAt >= season.StartAt && m.RecordedAt < season.EndAt)
            {
                walkovers++;
            }
            observed.Add(m); // Only hashed; no free-text reason is exported by diagnostics.
        }
        var ranks = new List<UserSportRank>();
        foreach (var id in await c.UserSportRanks
            .AsNoTracking()
            .Where(r => r.SportId == season.SportId)
            .OrderBy(r => r.UserId)
            .Select(r => r.Id)
            .ToListAsync(token))
        {
            ranks.Add((await c.UserSportRanks
                .FromSqlInterpolated($"SELECT * FROM UserSportRanks WHERE Id={id} FOR UPDATE")
                .AsNoTracking()
                .ToListAsync(token)).Single());
        }
        var enrolled = await c.UserSeasonEnrollments
            .AsNoTracking()
            .Where(e => e.SeasonId == season.Id)
            .OrderBy(e => e.UserId)
            .ToListAsync(token);
        if (ranks.Count != enrolled.Count
            || ranks.Any(r => RankReceiptEvidence.Assess(
            season,
            r,
            enrolled.SingleOrDefault(e => e.UserId == r.UserId),
            []).Any(f => f.BlocksEvidence)))
        {
            return new(false, "EnrollmentRatingOrCounterMismatch");
        }
        var classification = walkovers > 0 ? "C" : enrolled.Count > 0 ? "A" : "B";
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            season.Id,
            season.SportId,
            season.Version,
            season.StartAt,
            season.EndAt,
            season.EnrollmentActivatedAt,
            season.ResultSequence,
            classification,
            Ranks = ranks.Select(r => new
            {
                r.Id,
                r.UserId,
                r.SportId,
                r.RatingPoints,
                r.RankTier,
                r.RankedMatches,
                r.Wins,
                r.Losses,
                r.Draws
            }),
            Enrollments = enrolled.Select(e => new
            {
                e.Id,
                e.UserId,
                e.UserSportRankId,
                e.ActivationVersion,
                e.InitialRating,
                e.InitialRankTier,
                e.BaselineRankedMatches,
                e.BaselineWins,
                e.BaselineLosses,
                e.BaselineDraws,
                e.EnrollmentSource,
                e.EnrolledAt
            }),
            Walkovers = observed
        });
        return new(true, "Eligible", classification, Convert.ToHexString(SHA256.HashData(payload)));
    }
}
