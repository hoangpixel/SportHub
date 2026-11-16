using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.DTOs.Rank;
using SportHub.API.Enums;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed class RankSeasonFinalizeService(
    AppDbContext context, ISeasonMatchCompletionGate completionGate, TimeProvider clock) : IRankSeasonFinalizeService
{
    public async Task<SeasonFinalizeResult> FinalizeAsync(int seasonId, CancellationToken cancellationToken = default)
    {
        if (!context.Database.IsRelational())
            throw new InvalidOperationException("Finalization requires a relational database transaction.");
        if (context.Database.CurrentTransaction is not null || context.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Finalization requires its own clean unit of work.");
        // Never reuse stale tracked ranks/season values from earlier operations in this scope.
        context.ChangeTracker.Clear();
        // This pre-lock projection is only a routing hint. No status or rating is used from it.
        var sportId = await context.RankSeasons.AsNoTracking().Where(s => s.Id == seasonId)
            .Select(s => (int?)s.SportId).SingleOrDefaultAsync(cancellationToken);
        if (sportId is null) return new(seasonId, null, SeasonFinalizeOutcome.NotFound);

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, sportId.Value, cancellationToken);
            // Lock order: Sport -> Season -> ranks/snapshot writes. Read the state after both locks.
            var seasons = await context.RankSeasons
                .FromSqlInterpolated($"SELECT * FROM `RankSeasons` WHERE `Id` = {seasonId} FOR UPDATE")
                .AsTracking().ToListAsync(cancellationToken);
            var season = seasons.SingleOrDefault();
            if (season is null) return new(seasonId, sportId, SeasonFinalizeOutcome.NotFound);
            if (season.SportId != sportId)
                return new(seasonId, sportId, SeasonFinalizeOutcome.IntegrityConflict);
            if (season.Status == RankSeasonStatus.CLOSED)
            {
                var count = await context.UserSeasonRankResults.CountAsync(r => r.SeasonId == seasonId, cancellationToken);
                return new(seasonId, sportId, SeasonFinalizeOutcome.AlreadyFinalized, count, season.ClosedAt);
            }
            if (season.Status != RankSeasonStatus.CLOSING)
                return new(seasonId, sportId, SeasonFinalizeOutcome.InvalidState);
            if (await context.UserSeasonRankResults.AnyAsync(r => r.SeasonId == seasonId, cancellationToken))
                return new(seasonId, sportId, SeasonFinalizeOutcome.IntegrityConflict);
            if (!await completionGate.IsCompleteAsync(new(season.Id, season.SportId, season.StartAt, season.EndAt, season.Version), cancellationToken))
                return new(seasonId, sportId, SeasonFinalizeOutcome.MatchCompletionBlocked);

            // Match result writers use this same per-user lock order. The plan applies
            // the leaderboard order only after all current rows have been locked/read.
            var userIds = await context.UserSportRanks.AsNoTracking().Where(r => r.SportId == sportId)
                .OrderBy(r => r.UserId).Select(r => r.UserId).ToListAsync(cancellationToken);
            var ranks = new List<Entities.UserSportRank>();
            foreach (var userId in userIds)
            {
                var locked = await context.UserSportRanks.FromSqlInterpolated(
                    $"SELECT * FROM `UserSportRanks` WHERE `SportId`={sportId} AND `UserId`={userId} FOR UPDATE")
                    .AsTracking().ToListAsync(cancellationToken);
                if (locked.Count != 1) return new(seasonId, sportId, SeasonFinalizeOutcome.IntegrityConflict);
                ranks.Add(locked[0]);
            }
            SeasonFinalizationPlan plan;
            var now = clock.GetUtcNow().UtcDateTime;
            // datetime(6) stores microseconds, while DateTime also contains 100 ns ticks.
            // Return the exact same UTC instant that every snapshot/rank/season persists.
            var closedAt = new DateTime(now.Ticks - now.Ticks % 10, DateTimeKind.Utc);
            var enrollments = await context.UserSeasonEnrollments.AsNoTracking().Where(e => e.SeasonId == seasonId).ToListAsync(cancellationToken);
            try { plan = SeasonFinalizationPlan.Create(season, ranks, enrollments, closedAt); }
            catch (ArgumentException) { return new(seasonId, sportId, SeasonFinalizeOutcome.IntegrityConflict); }

            // Flush immutable snapshots first. They remain uncommitted until resets and CLOSED succeed.
            context.UserSeasonRankResults.AddRange(plan.Snapshots);
            await context.SaveChangesAsync(cancellationToken);
            plan.ApplyResets();
            season.TransitionTo(RankSeasonStatus.CLOSED, closedAt);
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(seasonId, sportId, SeasonFinalizeOutcome.Finalized, plan.Snapshots.Count, closedAt);
        }
        catch
        {
            // Cancellation must not prevent rollback. Do not retry a partial unit of work here.
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            // After rollback, no reset entity can accidentally be persisted by a later SaveChanges.
            context.ChangeTracker.Clear();
        }
    }
}
