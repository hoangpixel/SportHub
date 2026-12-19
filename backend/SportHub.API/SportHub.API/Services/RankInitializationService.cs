using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed record RankInitializationResult(int Created, int AlreadyPresent, int[] DeferredSportIds);

// Missing rows only. Existing ratings, enrollments and closed-season snapshots are never repaired.
public sealed class RankInitializationService(AppDbContext context, TimeProvider clock)
{
    private static readonly SemaphoreSlim OfflineGate = new(1, 1);

    public static bool IsPlayer(UserStatus status, IEnumerable<string> roles) => status == UserStatus.Active
        && roles.Any(role => role is "USER" or "OWNER");

    public static bool CanInitialize(IReadOnlyList<RankSeason> seasons, DateTime now) => seasons.Count == 0
        || (seasons.Count(s => s.Status == RankSeasonStatus.ACTIVE) == 1
            && !seasons.Any(s => s.Status == RankSeasonStatus.CLOSING)
            && seasons.Any(s => s.Status == RankSeasonStatus.ACTIVE && s.EnrollmentActivatedAt != null
                && now >= s.StartAt && now < s.EndAt));

    // Shared discovery barrier: new Sport vs new User must not both miss an uncommitted row.
    // The row locks live in the caller's transaction, before graph writes and Sport/Season locks.
    internal static async Task AcquireEligibilityBarrierAsync(
        AppDbContext db,
        CancellationToken token = default)
    {
        if (!db.Database.IsRelational())
        {
            return;
        }
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Rank initialization requires a transaction.");
        }
        await db.Roles
            .FromSqlRaw("SELECT * FROM `Roles` WHERE `Name` IN ('USER','OWNER') ORDER BY `Id` FOR UPDATE")
            .AsNoTracking()
            .ToListAsync(token);
    }

    public Task<RankInitializationResult> CatchUpAsync(
        int? userId = null,
        int? sportId = null,
        CancellationToken token = default)
    {
        if (userId is <= 0 || sportId is <= 0)
        {
            throw new ArgumentException("Positive IDs required.");
        }
        if (context.ChangeTracker.HasChanges() || context.Database.CurrentTransaction != null)
        {
            throw new InvalidOperationException("Catch-up requires its own clean unit of work.");
        }
        return AtomicAsync(() => InitializeLockedAsync(userId is null ? null : [userId.Value],
            sportId is null ? null : [sportId.Value], token), token);
    }

    internal async Task<RankInitializationResult> PersistUsersAsync(User[] users)
    {
        return await AtomicAsync(async () =>
        {
            await DatabaseErrors.SaveAsync(context);
            return await InitializeLockedAsync(users.Select(u => u.Id).ToArray(), null);
        });
    }

    internal async Task<RankInitializationResult> PersistSportsAsync(Sport[] sports)
    {
        return await AtomicAsync(async () =>
        {
            await DatabaseErrors.SaveAsync(context);
            return await InitializeLockedAsync(null, sports.Select(s => s.Id).ToArray());
        });
    }

    private async Task<RankInitializationResult> AtomicAsync(
        Func<Task<RankInitializationResult>> action,
        CancellationToken token = default)
    {
        var offline = context.Database.ProviderName == "Microsoft.EntityFrameworkCore.InMemory";
        if (offline)
        {
            await OfflineGate.WaitAsync(token);
        }
        try
        {
            await using var tx = context.Database.IsRelational() && context.Database.CurrentTransaction is null
                ? await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token) : null;
            try
            {
                await AcquireEligibilityBarrierAsync(context, token);
                var result = await action();
                if (tx is not null)
                {
                    await tx.CommitAsync(token);
                }
                return result;
            }
            catch
            {
                if (tx is not null)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    context.ChangeTracker.Clear();
                }
                throw; // No automatic retry after an uncertain commit.
            }
        }
        finally
        {
            if (offline)
            {
                OfflineGate.Release();
            }
        }
    }

    internal async Task<RankInitializationResult> InitializeLockedAsync(
        int[]? userIds,
        int[]? sportIds,
        CancellationToken token = default)
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Rank initialization requires the caller's transaction.");
        }
        var sports = await context.Sports
            .AsNoTracking()
            .Where(s => s.Status == "ACTIVE"
                && (sportIds == null || sportIds.Contains(s.Id)))
            .OrderBy(s => s.Id)
            .Select(s => s.Id)
            .ToArrayAsync(token);
        var users = await context.Users
            .AsNoTracking()
            .Where(u => u.Status == UserStatus.Active
                && u.UserRoles.Any(ur => ur.Role.Name == "USER" || ur.Role.Name == "OWNER")
                && (userIds == null || userIds.Contains(u.Id)))
            .OrderBy(u => u.Id)
            .Select(u => u.Id)
            .ToArrayAsync(token);
        var created = 0;
        var present = 0;
        var deferred = new List<int>();
        foreach (var sport in sports)
        {
            if (context.Database.IsRelational())
            {
                await RankSeasonWriteLock.AcquireAsync(context, sport, token);
            }
            var seasons = context.Database.IsRelational()
                ? await context.RankSeasons
                    .FromSqlInterpolated($"SELECT * FROM `RankSeasons` WHERE `SportId`={sport} ORDER BY `Id` FOR UPDATE")
                    .AsNoTracking()
                    .ToListAsync(token)
                : await context.RankSeasons
                    .AsNoTracking()
                    .Where(s => s.SportId == sport)
                    .ToListAsync(token);
            // Preserve the existing barrier: only pre-season or a proven current ACTIVE season.
            if (!CanInitialize(seasons, SeasonEnrollmentService.UtcNow(clock)))
            {
                deferred.Add(sport);
                continue;
            }
            var existing = await context.UserSportRanks
                .Where(r => r.SportId == sport && users.Contains(r.UserId))
                .Select(r => r.UserId)
                .ToArrayAsync(token);
            present += existing.Length;
            var now = SeasonEnrollmentService.UtcNow(clock);
            var added = users.Except(existing).Select(id => new UserSportRank(id, sport)
            {
                CreatedAt = now,
                UpdatedAt = now
            }).ToArray();
            if (added.Length == 0)
            {
                continue;
            }
            context.UserSportRanks.AddRange(added);
            await context.SaveChangesAsync(token);
            await SeasonEnrollmentService.EnrollNewRanksAsync(context, added, token);
            created += added.Length;
        }
        return new(created, present, deferred.ToArray());
    }
}
