using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.DTOs.Rank;
using SportHub.API.Enums;
using SportHub.API.Services.Interfaces;
using SportHub.API.Entities;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed class RankSeasonFinalizeService(
    AppDbContext context,
    ISeasonMatchCompletionGate completionGate,
    TimeProvider clock,
    SeasonFinalizationInspector? inspector = null) : IRankSeasonFinalizeService
{
    public Task<SeasonFinalizeResult> FinalizeAsync(
        int seasonId,
        CancellationToken cancellationToken = default) =>
        RunAsync(
        seasonId,
        null,
        cancellationToken);
    public Task<SeasonFinalizeResult> FinalizeControlledAsync(
        int seasonId,
        SeasonFinalizationCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command.ActorUserId <= 0
            || command.ExpectedVersion <= 0
            || !RankSeasonFinalizationAudit.ValidHash(command.ExpectedEvidenceFingerprint)
            || command.Confirmation != SeasonFinalizationCommand.Acknowledgement)
        {
            throw new ArgumentException("Explicit version, evidence fingerprint and finalization acknowledgement are required.");
        }
        return RunAsync(seasonId, command, cancellationToken);
    }
    public Task<SeasonFinalizeResult> CompleteControlledAsync(
        int seasonId,
        SeasonFinalizationCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command.ActorUserId <= 0
            || command.ExpectedVersion <= 0
            || command.ExpectedVersion == int.MaxValue
            || !RankSeasonFinalizationAudit.ValidHash(command.ExpectedEvidenceFingerprint)
            || command.Confirmation != SeasonFinalizationCommand.Acknowledgement)
        {
            throw new ArgumentException("Explicit version, fingerprint and acknowledgement required.");
        }
        return RunAsync(seasonId, command, cancellationToken, complete: true);
    }
    internal Task<SeasonFinalizeResult> FinalizeScheduledAsync(int seasonId, CancellationToken token) =>
        RunAsync(seasonId, null, token, scheduled: true);

    private async Task<SeasonFinalizeResult> RunAsync(
        int seasonId,
        SeasonFinalizationCommand? command,
        CancellationToken cancellationToken,
        bool complete = false,
        bool scheduled = false)
    {
        if (!context.Database.IsRelational())
        {
            throw new InvalidOperationException("Finalization requires a relational database transaction.");
        }
        if (context.Database.CurrentTransaction is not null || context.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Finalization requires its own clean unit of work.");
        }        // Never reuse stale tracked ranks/season values from earlier operations in this scope.
        context.ChangeTracker.Clear();
        if (scheduled && completionGate is not ControlledSeasonCompletionGate { AllowsScheduler: true } ||
            !scheduled && command is null && completionGate is ControlledSeasonCompletionGate)
        {
            return new(seasonId, null, SeasonFinalizeOutcome.ProductionUnavailable);
        }
        if (command is not null
            && !await SeasonFinalizationAuthorization.HasAsync(
            context,
            command.ActorUserId,
            Permissions.FinalizeRankSeasons,
            cancellationToken))
        {
            return new(seasonId, null, SeasonFinalizeOutcome.Forbidden);
        }
        if (complete
            && command is not null
            && !await SeasonFinalizationAuthorization.HasAsync(
            context,
            command.ActorUserId,
            Permissions.ManageRankSeasons,
            cancellationToken))
        {
            return new(seasonId, null, SeasonFinalizeOutcome.Forbidden);
        }        // This pre-lock projection is only a routing hint. No status or rating is used from it.
        var sportId = await context.RankSeasons.AsNoTracking().Where(s => s.Id == seasonId)
            .Select(s => (int?)s.SportId).SingleOrDefaultAsync(cancellationToken);
        if (sportId is null)
        {
            return new(seasonId, null, SeasonFinalizeOutcome.NotFound);
        }
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        return await SeasonFinalizationTransaction.RunAsync(
            transaction,
            async () =>
        {
            await RankSeasonWriteLock.AcquireAsync(context, sportId.Value, cancellationToken);
            // Lock order: Sport -> Season -> ranks/snapshot writes. Read the state after both locks.
            var seasons = await context.RankSeasons
                .FromSqlInterpolated($"SELECT * FROM `RankSeasons` WHERE `Id` = {seasonId} FOR UPDATE")
                .AsTracking().ToListAsync(cancellationToken);
            var season = seasons.SingleOrDefault();
            if (season is null)
            {
                return new(seasonId, sportId, SeasonFinalizeOutcome.NotFound);
            }
            if (season.SportId != sportId)
            {
                return new(seasonId, sportId, SeasonFinalizeOutcome.IntegrityConflict);
            }
            if ((command is not null
                || scheduled)
                && (completionGate is UnavailableSeasonMatchCompletionGate
                || inspector is null
                || completionGate is ControlledSeasonCompletionGate scopedGate
                && !scopedGate.Allows(seasonId, season.SportId)))
            {
                return new(seasonId, sportId, SeasonFinalizeOutcome.ProductionUnavailable);
            }
            if (completionGate is ControlledSeasonCompletionGate controlled)
            {
                await controlled.ValidateEffectiveTargetAsync(cancellationToken);
            }
            if (season.Status == RankSeasonStatus.CLOSED)
            {
                if (command is not null || scheduled)
                {
                    if (command is not null)
                    {
                        if (complete
                            && !await SeasonFinalizationAuthorization.LockAsync(
                            context,
                            command.ActorUserId,
                            Permissions.ManageRankSeasons,
                            cancellationToken))
                        {
                            return new(seasonId, sportId, SeasonFinalizeOutcome.Forbidden);
                        }
                        if (!await SeasonFinalizationAuthorization.LockAsync(
                            context,
                            command.ActorUserId,
                            Permissions.FinalizeRankSeasons,
                            cancellationToken))
                        {
                            return new(seasonId, sportId, SeasonFinalizeOutcome.Forbidden);
                        }
                    }
                    var audit = await context.RankSeasonFinalizationAudits
                        .AsNoTracking()
                        .SingleOrDefaultAsync(a => a.SeasonId == seasonId, cancellationToken);
                    var saved = await context.UserSeasonRankResults
                        .AsNoTracking()
                        .Where(r => r.SeasonId == seasonId)
                        .OrderBy(r => r.FinalPosition)
                        .ToArrayAsync(cancellationToken);
                    if (audit is null
                        || audit.SportId != sportId
                        || audit.NewVersion != season.Version
                        || audit.FinalizedAt != season.ClosedAt
                        || audit.PolicyId != RankSeasonFinalizationAudit.Policy
                        || audit.Outcome != "FINALIZED"
                        ||
                        audit.SnapshotCount != saved.Length
                        || SeasonFinalizationInspector.SnapshotHash(saved) != audit.SnapshotFingerprint)
                    {
                        return new(seasonId, sportId, SeasonFinalizeOutcome.AuditConflict);
                    }
                    if (command is not null)
                    {
                        if (!MatchesOriginalVersion(command.ExpectedVersion, audit.PreviousVersion, complete))
                        {
                            return new(seasonId, sportId, SeasonFinalizeOutcome.StaleVersion);
                        }
                        if (!string.Equals(
                            command.ExpectedEvidenceFingerprint,
                            audit.EvidenceFingerprint,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            return new(seasonId, sportId, SeasonFinalizeOutcome.StaleEvidence);
                        }
                    }
                    return new(
                        seasonId,
                        sportId,
                        SeasonFinalizeOutcome.AlreadyFinalized,
                        audit.SnapshotCount,
                        audit.FinalizedAt,
                        audit.Id,
                        audit.EvidenceFingerprint)
                    {
                        AuditSource = audit.Source
                    };
                }
                var count = await context.UserSeasonRankResults.CountAsync(r => r.SeasonId == seasonId, cancellationToken);
                return new(seasonId, sportId, SeasonFinalizeOutcome.AlreadyFinalized, count, season.ClosedAt);
            }
            FinalizationPreview? captured = null;
            if (complete && command is not null)
            {
                if (season.Status != RankSeasonStatus.ACTIVE || SeasonEnrollmentService.UtcNow(clock) < season.EndAt)
                {
                    return new(seasonId, sportId, SeasonFinalizeOutcome.InvalidState);
                }
                if (season.Version != command.ExpectedVersion)
                {
                    return new(seasonId, sportId, SeasonFinalizeOutcome.StaleVersion);
                }
                if (!await SeasonFinalizationAuthorization.HasAsync(
                    context,
                    command.ActorUserId,
                    Permissions.ManageRankSeasons,
                    cancellationToken))
                {
                    return new(seasonId, sportId, SeasonFinalizeOutcome.Forbidden);
                }
                captured = await inspector!.CaptureAsync(season, 1, 1, cancellationToken, closeIfActive: true);
                if (!string.Equals(
                    command.ExpectedEvidenceFingerprint,
                    captured.EvidenceFingerprint,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return new(seasonId, sportId, SeasonFinalizeOutcome.StaleEvidence);
                }
                if (!captured.CandidateGatePassed)
                {
                    return new(
                        seasonId,
                        sportId,
                        SeasonFinalizeOutcome.MatchCompletionBlocked)
                    { Blockers = captured.Blockers };
                }
                var activeVersion = season.Version;
                await SeasonLifecycleService.CloseLockedCoreAsync(context, season, clock, cancellationToken);
                context.RankSeasonLifecycleAudits.Add(new(
                    season,
                    RankSeasonStatus.ACTIVE,
                    activeVersion,
                    "MANUAL",
                    command.ActorUserId,
                    season.UpdatedAt!.Value));
                await context.SaveChangesAsync(cancellationToken);
            }
            if (season.Status != RankSeasonStatus.CLOSING)
            {
                return new(seasonId, sportId, SeasonFinalizeOutcome.InvalidState);
            }
            if (await context.UserSeasonRankResults.AnyAsync(r => r.SeasonId == seasonId, cancellationToken))
            {
                return new(seasonId, sportId, SeasonFinalizeOutcome.IntegrityConflict);
            }
            if (scheduled || command is not null && !complete)
            {
                if (command is not null && season.Version != command.ExpectedVersion)
                {
                    return new(seasonId, sportId, SeasonFinalizeOutcome.StaleVersion);
                }
                captured = await inspector!.CaptureAsync(season, 1, 1, cancellationToken);
                if (command is not null
                    && !string.Equals(
                    command.ExpectedEvidenceFingerprint,
                    captured.EvidenceFingerprint,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return new(seasonId, sportId, SeasonFinalizeOutcome.StaleEvidence);
                }
                if (!captured.CandidateGatePassed)
                {
                    return new(
                        seasonId,
                        sportId,
                        SeasonFinalizeOutcome.MatchCompletionBlocked)
                    { Blockers = captured.Blockers };
                }
            }
            if (!await completionGate.IsCompleteAsync(new(
                season.Id,
                season.SportId,
                season.StartAt,
                season.EndAt,
                season.Version), cancellationToken))
            {
                return new(seasonId, sportId, SeasonFinalizeOutcome.MatchCompletionBlocked);
            }
            // Match result writers use this same per-user lock order. The plan applies
            // the leaderboard order only after all current rows have been locked/read.
            var userIds = await context.UserSportRanks.AsNoTracking().Where(r => r.SportId == sportId)
                .OrderBy(r => r.UserId).Select(r => r.UserId).ToListAsync(cancellationToken);
            var ranks = new List<Entities.UserSportRank>();
            foreach (var userId in userIds)
            {
                var locked = await context.UserSportRanks
                    .FromSqlInterpolated(
                    $"SELECT * FROM `UserSportRanks` WHERE `SportId`={sportId} AND `UserId`={userId} FOR UPDATE")
                    .AsTracking()
                    .ToListAsync(cancellationToken);
                if (locked.Count != 1)
                {
                    return new(seasonId, sportId, SeasonFinalizeOutcome.IntegrityConflict);
                }
                ranks.Add(locked[0]);
            }
            SeasonFinalizationPlan plan;
            var now = clock.GetUtcNow().UtcDateTime;
            // datetime(6) stores microseconds, while DateTime also contains 100 ns ticks.
            // Return the exact same UTC instant that every snapshot/rank/season persists.
            var closedAt = new DateTime(now.Ticks - now.Ticks % 10, DateTimeKind.Utc);
            var enrollments = await context.UserSeasonEnrollments
                .AsNoTracking()
                .Where(e => e.SeasonId == seasonId)
                .ToListAsync(cancellationToken);
            try
            {
                plan = SeasonFinalizationPlan.Create(season, ranks, enrollments, closedAt);
            }
            catch (ArgumentException)
            {
                return new(seasonId, sportId, SeasonFinalizeOutcome.IntegrityConflict);
            }

            if (complete
                && command is not null
                && !await SeasonFinalizationAuthorization.LockAsync(
                context,
                command.ActorUserId,
                Permissions.ManageRankSeasons,
                cancellationToken))
            {
                return new(seasonId, sportId, SeasonFinalizeOutcome.Forbidden);
            }
            if (command is not null
                && !await SeasonFinalizationAuthorization.LockAsync(
                context,
                command.ActorUserId,
                Permissions.FinalizeRankSeasons,
                cancellationToken))
            {
                return new(seasonId, sportId, SeasonFinalizeOutcome.Forbidden);
            }
            var previousVersion = season.Version;

            // Flush immutable snapshots first. They remain uncommitted until resets and CLOSED succeed.
            context.UserSeasonRankResults.AddRange(plan.Snapshots);
            await context.SaveChangesAsync(cancellationToken);
            plan.ApplyResets();
            season.TransitionTo(RankSeasonStatus.CLOSED, closedAt);
            await context.SaveChangesAsync(cancellationToken);
            RankSeasonFinalizationAudit? decision = null;
            if (command is not null || scheduled)
            {
                decision = new(
                    seasonId,
                    sportId.Value,
                    command?.ActorUserId,
                    previousVersion,
                    captured!.EvidenceFingerprint,
                    SeasonFinalizationInspector.SnapshotHash(plan.Snapshots),
                    plan.Snapshots.Count,
                    closedAt);
                context.RankSeasonFinalizationAudits.Add(decision);
                await context.SaveChangesAsync(cancellationToken);
            }
            return new(
                seasonId,
                sportId,
                SeasonFinalizeOutcome.Finalized,
                plan.Snapshots.Count,
                closedAt,
                decision?.Id,
                decision?.EvidenceFingerprint)
            {
                AuditSource = decision?.Source
            };
        },
            () => context.ChangeTracker.Clear(),
            cancellationToken);
    }
    public static bool MatchesOriginalVersion(
        int expectedVersion,
        int auditedClosingVersion,
        bool complete) =>
        expectedVersion > 0 && (long)expectedVersion + (complete ? 1 : 0) == auditedClosingVersion;
}

public sealed record SeasonFinalizationCommand(
    int ActorUserId,
    int ExpectedVersion,
    string ExpectedEvidenceFingerprint,
    string Confirmation)
{
    public const string Acknowledgement = "FINALIZE_SEASON_V1";
}
