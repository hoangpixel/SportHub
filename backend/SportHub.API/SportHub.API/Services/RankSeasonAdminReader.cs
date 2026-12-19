using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed class RankSeasonAdminReader(
    AppDbContext context,
    TimeProvider clock,
    RankSeasonRuntimePolicy? runtime = null)
{
    public static void Page(int page, int size)
    {
        if (page < 1 || size is < 1 or > 100 || page > 1_000_000)
        {
            throw new ArgumentException("Page must be positive and size must be 1 to 100.");
        }
    }
    public async Task<object> ListAsync(
        int? sport,
        string? status,
        string? category,
        int page,
        int size,
        CancellationToken token)
    {
        Page(page, size);
        if (sport is <= 0)
        {
            throw new ArgumentException("SportId must be positive.");
        }
        await using var snapshot = await ReadOnlyInspectionTransaction.BeginAsync(context, token);
        var q = context.RankSeasons.AsNoTracking().AsQueryable();
        if (sport is not null)
        {
            q = q.Where(s => s.SportId == sport);
        }
        if (status is not null)
        {
            if (!Enum.TryParse<RankSeasonStatus>(status, false, out var parsed) || !Enum.IsDefined(parsed))
            {
                throw new ArgumentException("Invalid status.");
            }
            q = q.Where(s => s.Status == parsed);
        }
        q = category switch
        {
            null => q,
            "current" => q.Where(s => s.Status == RankSeasonStatus.ACTIVE || s.Status == RankSeasonStatus.CLOSING),
            "upcoming" => q.Where(s => s.Status == RankSeasonStatus.UPCOMING),
            "history" => q.Where(s => s.Status == RankSeasonStatus.CLOSED || s.Status == RankSeasonStatus.VOIDED),
            _ => throw new ArgumentException("Category must be current, upcoming or history.")
        };
        var count = await q.CountAsync(token);
        var data = await q
            .OrderBy(s => s.SportId)
            .ThenByDescending(s => s.SeasonNumber)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(s => new
            {
                s.Id,
                s.SportId,
                s.SeasonNumber,
                s.Name,
                Status = s.Status.ToString(),
                s.StartAt,
                s.EndAt,
                s.Version,
                s.EnrollmentActivatedAt,
                s.ResultSequence,
                s.ClosedAt,
                s.VoidedAt,
                EnrollmentCount = context.UserSeasonEnrollments.Count(e => e.SeasonId == s.Id)
            })
            .ToListAsync(token);
        return new
        {
            Total = count,
            Page = page,
            Size = size,
            Items = data
        };
    }
    public async Task<object?> GetAsync(int id, int auditPage, int auditSize, CancellationToken token)
    {
        Page(auditPage, auditSize);
        await using var snapshot = await ReadOnlyInspectionTransaction.BeginAsync(context, token);
        var s = await context.RankSeasons.AsNoTracking().Where(s => s.Id == id).Select(s => new
        {
            s.Id,
            s.SportId,
            s.SeasonNumber,
            s.Name,
            Status = s.Status.ToString(),
            s.StartAt,
            s.EndAt,
            s.Version,
            s.EnrollmentActivatedAt,
            s.ResultSequence,
            s.ClosedAt,
            s.VoidedAt
        }).SingleOrDefaultAsync(token);
        if (s is null)
        {
            return null;
        }
        var audit = await context.RankSeasonVoidAudits
            .AsNoTracking()
            .SingleOrDefaultAsync(a => a.SeasonId == id, token);
        var history = context.RankSeasonLifecycleAudits.AsNoTracking().Where(a => a.SeasonId == id);
        var total = await history.CountAsync(token);
        var entries = await history
            .OrderBy(a => a.NewVersion)
            .ThenBy(a => a.Id)
            .Skip((auditPage - 1) * auditSize)
            .Take(auditSize)
            .ToListAsync(token);
        var finalization = await context.RankSeasonFinalizationAudits
            .AsNoTracking()
            .SingleOrDefaultAsync(a => a.SeasonId == id, token);
        return new
        {
            Season = s,
            VoidAudit = audit,
            FinalizationAudit = finalization,
            LifecycleAudits = new
            {
                Total = total,
                Page = auditPage,
                Size = auditSize,
                Items = entries
            }
        };
    }
    public async Task<object?> ReadinessAsync(
        int? season,
        int? sport,
        int page,
        int size,
        CancellationToken token)
    {
        Page(page, size);
        if (sport is <= 0)
        {
            throw new ArgumentException("SportId must be positive.");
        }
        if (season is not null)
        {
            sport = await context.RankSeasons
                .AsNoTracking()
                .Where(s => s.Id == season)
                .Select(s => (int?)s.SportId)
                .SingleOrDefaultAsync(token);
            if (sport is null)
            {
                return null;
            }
        }
        var report = await new RankSeasonDiagnosticsService(context, clock).InspectAsync(sport is null ? null : [sport.Value], token);
        var now = SeasonEnrollmentService.UtcNow(clock);
        string Lifecycle(string state, DateTime start, DateTime end) => state switch
        {
            "UPCOMING" when now >= end => "OVERDUE_REQUIRES_REVIEW",
            "UPCOMING" when now >= start => "DUE_FOR_LOCKED_ACTIVATION_RECHECK",
            "UPCOMING" => "WAITING_FOR_START",
            "ACTIVE" when now >= end => "DUE_FOR_LOCKED_CLOSING_RECHECK",
            "ACTIVE" => "ACTIVE",
            "CLOSING" => "CLOSING",
            _ => "TERMINAL"
        };
        if (season is not null)
        {
            var row = report.Sports.Single().Seasons.Single(s => s.Id == season);
            var interval = await context.RankSeasons
                .AsNoTracking()
                .Where(s => s.Id == season)
                .Select(s => new
                {
                    s.StartAt,
                    s.EndAt
                })
                .SingleAsync(token);
            var matches = report.Sports.Single().Matches
                .Where(m => m.SeasonId == season
                    || m.IsRanked
                    && m.SeasonId is null)
                .OrderBy(m => m.Id)
                .ToArray();
            return new
            {
                report.CapturedAtUtc,
                report.ReadConsistency,
                report.DataReadiness,
                report.EmptySeasonPolicyApproved,
                ProductionFinalizeEnabled = runtime?.ProductionFinalizeEnabled == true,
                RuntimeMode = runtime?.Mode ?? "Disabled",
                ControlledFinalizeEnabled = runtime is { ProductionFinalizeEnabled: false }
                    && runtime.Allows(season.Value, sport),
                SeasonId = season,
                Lifecycle = Lifecycle(row.Status, interval.StartAt, interval.EndAt),
                row.Status,
                row.Version,
                row.ActivationProof,
                row.Activity,
                row.CandidateGateEligible,
                row.EvidenceConsistent,
                row.EnrollmentCount,
                row.BoundMatchCount,
                row.ObservedUnboundWalkovers,
                PendingMatchCount = matches.Count(m => m.Findings.Any(f => f.Code == DiagnosticCode.PENDING_MATCH)),
                CompletedMatchCount = matches.Count(m => m.SeasonId == season && m.Status == "COMPLETED"),
                EmptyVoidReviewEligible = now >= interval.EndAt
                    &&
                    (row.Status == "UPCOMING"
                        && row.Version == 1
                        && row.ActivationProof is null
                        && row.EnrollmentCount == 0
                        && row.BoundMatchCount == 0
                     || row.Status == "CLOSING"
                         && row.ActivationProof is not null
                         && EmptySeasonSafety.RequiresAdministrativePolicy(row.Activity)
                         && row.Findings.All(f => !f.BlocksEvidence
                         || f.Code == DiagnosticCode.EMPTY_SEASON)
                         && row.Ranks.All(r => r.Findings.All(f => !f.BlocksEvidence))),
                FindingCount = row.Findings.Count,
                Findings = row.Findings.Take(100),
                Ranks = new
                {
                    Total = row.Ranks.Count,
                    Page = page,
                    Size = size,
                    Items = row.Ranks.Skip((page - 1) * size).Take(size)
                },
                Matches = new
                {
                    Total = matches.Length,
                    Page = page,
                    Size = size,
                    Items = matches.Skip((page - 1) * size).Take(size)
                }
            };
        }
        return new
        {
            report.CapturedAtUtc,
            report.ReadConsistency,
            report.EntireDatabaseScope,
            report.DataReadiness,
            report.EmptySeasonPolicyApproved,
            ProductionFinalizeEnabled = runtime?.ProductionFinalizeEnabled == true,
            RuntimeMode = runtime?.Mode ?? "Disabled",
            ControlledFinalizeEnabled = runtime is { ControlledEnabled: true, ProductionFinalizeEnabled: false },
            Total = report.Sports.Count,
            Page = page,
            Size = size,
            Items = report.Sports.Skip((page - 1) * size).Take(size).Select(s => new
            {
                s.Id,
                s.InstallationProfile,
                s.DataReadiness,
                FindingCount = s.Findings.Count,
                Findings = s.Findings.Take(100),
                SeasonCount = s.Seasons.Count,
                MatchCount = s.Matches.Count
            })
        };
    }
}
