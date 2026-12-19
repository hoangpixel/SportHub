using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;

namespace SportHub.API.Services;

public sealed record FinalizationPlayer(
    int UserId,
    int FinalRating,
    string FinalTier,
    int FinalPosition,
    int RankedMatches,
    int Wins,
    int Losses,
    int Draws,
    int NextSeasonInitialRating);
public sealed record FinalizationPreview(
    int SeasonId,
    int SportId,
    string Name,
    string Status,
    int Version,
    int PlayerCount,
    int CompletedMatchCount,
    int PendingMatchCount,
    bool CandidateGatePassed,
    IReadOnlyList<string> Blockers,
    int? ExpectedSnapshotCount,
    long? TotalEloBefore,
    long? TotalEloAfter,
    string PolicyId,
    string EvidenceFingerprint,
    DateTime CapturedAtUtc,
    int Total,
    int Page,
    int Size,
    IReadOnlyList<FinalizationPlayer> Items)
{
    public int MatchParticipantCount { get; init; }
    public bool ProductionFinalizeEnabled { get; init; }
    public bool ControlledFinalizeEnabled { get; init; }
    public bool CanFinalize { get; init; }
    public bool HasFinalizePermission { get; init; }
    public string RuntimeMode { get; init; } = "Disabled";
    public string Notice => "Đây là bản xem trước. Điều kiện chốt mùa sẽ được kiểm tra lại khi thực hiện.";
    public string[] OperationalBlockers { get; init; } = [];
}

public sealed class SeasonFinalizationInspector(
    AppDbContext context,
    MatchEvidenceCompletionGate candidate,
    TimeProvider clock,
    RankSeasonRuntimePolicy? runtime = null)
{
    internal static string Hash(object value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
    internal static string SnapshotHash(IEnumerable<UserSeasonRankResult> rows) =>
        Hash(rows
        .OrderBy(r => r.FinalPosition)
        .Select(r => new
        {
            r.SeasonId,
            r.UserId,
            r.FinalRating,
            r.FinalTier,
            r.FinalPosition,
            r.RankedMatches,
            r.Wins,
            r.Losses,
            r.Draws,
            r.NextSeasonInitialRating,
            r.ArchivedAt
        })
        .ToArray());

    public async Task<FinalizationPreview> PreviewAsync(
        int id,
        int actor,
        int page,
        int size,
        CancellationToken token = default,
        bool complete = false)
    {
        RankSeasonAdminReader.Page(page, size);
        if (!await SeasonFinalizationAuthorization.HasAsync(context, actor, Permissions.ManageRankSeasons, token))
        {
            throw new SeasonAdminForbiddenException();
        }
        await using var snapshot = await ReadOnlyInspectionTransaction.BeginAsync(context, token);
        var season = await context.RankSeasons
            .AsNoTracking()
            .SingleOrDefaultAsync(s => s.Id == id, token) ?? throw new KeyNotFoundException("Season does not exist.");
        var captured = await CaptureAsync(season, page, size, token, closeIfActive: complete);
        var enabled = runtime?.Allows(season.Id, season.SportId) == true;
        var authorized = await SeasonFinalizationAuthorization.HasAsync(
            context,
            actor,
            Permissions.FinalizeRankSeasons,
            token);
        return captured with
        {
            ProductionFinalizeEnabled = enabled && runtime!.ProductionFinalizeEnabled,
            ControlledFinalizeEnabled = enabled && !runtime!.ProductionFinalizeEnabled,
            RuntimeMode = runtime?.Mode ?? "Disabled",
            OperationalBlockers = enabled ? [] : [runtime?.ControlledEnabled == true ? "FINALIZATION_OUT_OF_SCOPE" : "FINALIZATION_DISABLED"],
            HasFinalizePermission = authorized,
            CanFinalize = enabled && captured.CandidateGatePassed && authorized
        };
    }

    // Preview calls this within a read-only snapshot. The command calls it again under write barriers.
    internal async Task<FinalizationPreview> CaptureAsync(
        RankSeason season,
        int page,
        int size,
        CancellationToken token,
        bool reference = false,
        bool closeIfActive = false)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A consistent transaction is required.");
        }
        var now = SeasonEnrollmentService.UtcNow(clock);
        var observed = season;
        var ranks = await context.UserSportRanks
            .AsNoTracking()
            .Where(r => r.SportId == season.SportId)
            .OrderBy(r => r.UserId)
            .ToListAsync(token);
        var enrolled = await context.UserSeasonEnrollments
            .AsNoTracking()
            .Where(e => e.SeasonId == season.Id)
            .OrderBy(e => e.UserId)
            .ToListAsync(token);
        var store = new MatchIntegrationRepository(context);
        var ids = new List<int>();
        await using (var q = store.Command(
            """
            SELECT m.id FROM matches m JOIN tournaments t ON t.id=m.tournament_id
            WHERE m.rank_season_id=@season OR (t.sport_id=@sport AND t.is_ranked=1 AND m.rank_season_id IS NULL AND
              (m.actual_start_at IS NOT NULL OR m.status IN ('IN_PROGRESS','COMPLETED') OR m.rating_processed_at IS NOT NULL
               OR m.result_recorded_at IS NOT NULL OR EXISTS(SELECT 1 FROM match_participants p WHERE p.match_id=m.id))) ORDER BY m.id
            """,
            ("@season", season.Id),
            ("@sport", season.SportId)))
        await using (var r = await q.ExecuteReaderAsync(token))
            while (await r.ReadAsync(token))
            {
                ids.Add(r.GetInt32(0));
            }
        var records = new List<MatchRecord>();
        var evidence = new List<object>();
        var graph = await store.EvidenceAsync(ids, token, reference);
        foreach (var id in ids)
        {
            var row = graph[id];
            var match = row.Match;
            records.Add(match);
            var history = row.History;
            var roster = row.Roster;
            evidence.Add(new
            {
                Match = match,
                History = history,
                Roster = roster.OrderBy(r => r.UserId).Select(r => new
                {
                    r.UserId,
                    r.TournamentTeamId,
                    r.SnapshotRating,
                    r.SnapshotTier
                }).ToArray()
            });
        }
        var fingerprint = Hash(new
        {
            Policy = RankSeasonFinalizationAudit.Policy,
            Season = new
            {
                season.Id,
                season.SportId,
                season.Status,
                season.Version,
                season.StartAt,
                season.EndAt,
                season.EnrollmentActivatedAt,
                season.ResultSequence
            },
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
                r.Draws,
                r.UpdatedAt
            }),
            Enrollments = enrolled.Select(e => new
            {
                e.Id,
                e.UserId,
                e.SportId,
                e.SeasonId,
                e.UserSportRankId,
                e.ActivationVersion,
                e.InitialRating,
                e.InitialRankTier,
                e.BaselineRankedMatches,
                e.BaselineWins,
                e.BaselineLosses,
                e.BaselineDraws,
                e.EnrollmentSource,
                e.EnrolledAt,
                e.CreatedAt
            }),
            Matches = evidence
        });
        var bound = records.Where(m => m.SeasonId == season.Id).ToArray();
        var participantCount = bound.SelectMany(match => graph[match.Id].History)
            .Select(participant => participant.UserId).Distinct().Count();
        if (closeIfActive
            && season.Status == RankSeasonStatus.ACTIVE
            && now >= season.EndAt
            && season.EnrollmentActivatedAt is not null)
        {
            season = season.ProjectClosing(now);
        }
        var blockers = new List<string>();
        if (season.Status != RankSeasonStatus.CLOSING)
        {
            blockers.Add("NOT_CLOSING");
        }
        if (now < season.EndAt)
        {
            blockers.Add("END_NOT_REACHED");
        }
        if (season.EnrollmentActivatedAt is null)
        {
            blockers.Add("MISSING_ACTIVATION_PROOF");
        }
        if (bound.Any(m => m.Status != "COMPLETED"))
        {
            blockers.Add("PENDING_MATCH");
        }
        if (bound.Length == 0)
        {
            blockers.Add("EMPTY_SEASON_REQUIRES_VOID");
        }
        if (enrolled.Count != ranks.Count || ranks.Any(r => enrolled.Count(e => e.Matches(season, r)) != 1))
        {
            blockers.Add("ENROLLMENT_UNVERIFIED");
        }
        if (!await candidate.CapturedAsync(season, graph, ranks, enrolled, token))
        {
            blockers.Add("CANDIDATE_EVIDENCE_REJECTED");
        }
        SeasonFinalizationPlan? plan = null;
        if (blockers.Count == 0)
        {
            try
            {
                plan = SeasonFinalizationPlan.Create(season, ranks, enrolled, now);
            }
            catch (Exception ex) when (ex is ArgumentException or OverflowException)
            {
                blockers.Add("SNAPSHOT_PLAN_INVALID");
            }
        }
        var rows = plan?.Snapshots
            .Select(r => new FinalizationPlayer(
            r.UserId,
            r.FinalRating,
            r.FinalTier.ToString(),
            r.FinalPosition,
            r.RankedMatches,
            r.Wins,
            r.Losses,
            r.Draws,
            r.NextSeasonInitialRating))
            .ToArray() ?? [];
        return new(
            season.Id,
            season.SportId,
            season.Name,
            observed.Status.ToString(),
            observed.Version,
            ranks.Count,
            bound.Count(m => m.Status == "COMPLETED"),
            bound.Count(m => m.Status != "COMPLETED"),
            blockers.Count == 0,
            blockers,
            plan?.Snapshots.Count,
            plan is null ? null : rows.Sum(r => (long)r.FinalRating),
            plan is null ? null : rows.Sum(r => (long)r.NextSeasonInitialRating),
            RankSeasonFinalizationAudit.Policy,
            fingerprint,
            now,
            rows.Length,
            page,
            size,
            rows
                .Skip((page - 1) * size)
                .Take(size)
                .ToArray())
        { MatchParticipantCount = participantCount };
    }
}
