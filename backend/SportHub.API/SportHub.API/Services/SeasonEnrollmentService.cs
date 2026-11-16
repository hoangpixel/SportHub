using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;

namespace SportHub.API.Services;

public sealed class SeasonEnrollmentService(AppDbContext context, TimeProvider clock)
{
    public static DateTime UtcNow(TimeProvider clock)
    {
        var value = clock.GetUtcNow().UtcDateTime;
        return new(value.Ticks - value.Ticks % 10, DateTimeKind.Utc);
    }

    public async Task<RankSeason> ActivateAsync(int seasonId, int? expectedVersion = null, CancellationToken token = default)
    {
        if (!context.Database.IsRelational() || context.Database.CurrentTransaction is not null || context.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Activation requires its own clean relational unit of work.");
        context.ChangeTracker.Clear();
        var sport = await context.RankSeasons.AsNoTracking().Where(s => s.Id == seasonId).Select(s => (int?)s.SportId).SingleOrDefaultAsync(token)
            ?? throw new KeyNotFoundException("Season does not exist.");
        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, sport, token);
            var season = (await context.RankSeasons.FromSqlInterpolated($"SELECT * FROM RankSeasons WHERE Id={seasonId} FOR UPDATE").ToListAsync(token)).Single();
            if (season.SportId != sport) throw new ConflictException("Season Sport changed.");
            var ranks = new List<UserSportRank>();
            foreach (var user in await context.UserSportRanks.Where(r => r.SportId == sport).OrderBy(r => r.UserId).Select(r => r.UserId).ToListAsync(token))
                ranks.Add((await context.UserSportRanks.FromSqlInterpolated($"SELECT * FROM UserSportRanks WHERE SportId={sport} AND UserId={user} FOR UPDATE").ToListAsync(token)).Single());
            var enrollments = await context.UserSeasonEnrollments.AsNoTracking().Where(e => e.SeasonId == seasonId).ToListAsync(token);
            if (season.Status == RankSeasonStatus.ACTIVE)
            {
                if (season.EnrollmentActivatedAt is null || (expectedVersion is not null && expectedVersion != season.Version && expectedVersion != season.Version - 1) ||
                    enrollments.Count != ranks.Count || ranks.Any(r => enrollments.Count(e => e.Matches(season, r)) != 1))
                    throw new ConflictException("Existing ACTIVE Season lacks a complete enrollment baseline; no automatic bootstrap.");
                await tx.CommitAsync(token);
                return season;
            }
            var now = UtcNow(clock);
            if (season.Status != RankSeasonStatus.UPCOMING || (expectedVersion is not null && expectedVersion != season.Version) ||
                now < season.StartAt || now >= season.EndAt || enrollments.Count != 0 || season.ResultSequence != 0 ||
                await context.RankSeasons.AnyAsync(s => s.SportId == sport && s.Id != seasonId && (s.Status == RankSeasonStatus.ACTIVE || s.Status == RankSeasonStatus.CLOSING), token))
                throw new ConflictException("Season cannot activate at this time/version or has conflicting provenance.");
            if (!await context.Sports.AnyAsync(s => s.Id == sport && s.Status == "ACTIVE", token)) throw new ConflictException("Sport is not ACTIVE.");
            var sql = new Repositories.MatchIntegrationRepository(context);
            await using (var legacy = sql.Command("""
                SELECT COUNT(*) FROM matches m JOIN tournaments t ON t.id=m.tournament_id
                WHERE t.sport_id=@sport AND t.is_ranked=1 AND m.rank_season_id IS NULL
                  AND (m.actual_start_at IS NOT NULL OR m.status IN ('IN_PROGRESS','COMPLETED') OR m.rating_processed_at IS NOT NULL
                    OR EXISTS(SELECT 1 FROM match_participants p WHERE p.match_id=m.id))
                  AND (m.result_kind IS NULL OR m.result_kind<>'WALKOVER')
                """, ("@sport", sport)))
                if (Convert.ToInt32(await legacy.ExecuteScalarAsync(token)) != 0) throw new ConflictException("Unbound legacy Match evidence requires a reviewed reconciliation.");
            foreach (var rank in ranks)
                context.UserSeasonEnrollments.Add(new(season.Id, checked(season.Version + 1), rank,
                    rank.RankedMatches == 0 ? SeasonEnrollmentSource.FRESH_START : SeasonEnrollmentSource.LEGACY_CARRY_FORWARD, now));
            await context.SaveChangesAsync(token);
            season.ActivateWithEnrollments(now);
            await context.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return season;
        }
        catch { await tx.RollbackAsync(CancellationToken.None); throw; }
        finally { context.ChangeTracker.Clear(); }
    }

    internal static async Task EnrollNewRanksAsync(AppDbContext context, IReadOnlyList<UserSportRank> ranks, CancellationToken token = default)
    {
        foreach (var rank in ranks)
        {
            var season = await context.RankSeasons.SingleOrDefaultAsync(s => s.SportId == rank.SportId && s.Status == RankSeasonStatus.ACTIVE, token);
            if (season is null) continue; // Pre-season registration retains its existing behavior; activation will capture it.
            if (season.EnrollmentActivatedAt is null) throw new ConflictException("ACTIVE Season has no completed enrollment activation proof.");
            var now = UtcNow(TimeProvider.System);
            if (now < season.StartAt || now >= season.EndAt) throw new ConflictException("ACTIVE Season enrollment interval has ended.");
            context.UserSeasonEnrollments.Add(new(season.Id, season.Version, rank, SeasonEnrollmentSource.NEW_RANK, now));
        }
        await context.SaveChangesAsync(token);
    }
}
