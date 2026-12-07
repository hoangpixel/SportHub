using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;

namespace SportHub.API.Services;

public sealed record SeasonVoidResult(
    bool Success,
    string Code,
    int SeasonId,
    int? AuditId = null,
    DateTime? VoidedAt = null,
    int? Version = null);

public sealed class RankSeasonVoidService(AppDbContext context, TimeProvider clock)
{
    public async Task<bool> CanManageAsync(int actor, CancellationToken token = default) => actor > 0 &&
        await context.Users.AnyAsync(u => u.Id == actor && u.Status == UserStatus.Active && u.UserRoles.Any(ur =>
            ur.Role.RolePermissions.Any(rp => rp.Permission.Name == Permissions.ManageRankSeasons)), token);

    public async Task<SeasonVoidResult> VoidAsync(
        int seasonId,
        int actor,
        string reason,
        CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
        {
            throw new ArgumentException("Reason must contain 1 to 500 characters.");
        }
        if (!context.Database.IsRelational()
            || context.Database.CurrentTransaction is not null
            || context.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("VOID requires its own clean relational unit of work.");
        }
        context.ChangeTracker.Clear();
        var sport = await context.RankSeasons
            .AsNoTracking()
            .Where(s => s.Id == seasonId)
            .Select(s => (int?)s.SportId)
            .SingleOrDefaultAsync(token);
        if (sport is null)
        {
            return new(false, "NotFound", seasonId);
        }
        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, sport.Value, token);
            var season = (await context.RankSeasons
                .FromSqlInterpolated($"SELECT * FROM RankSeasons WHERE Id={seasonId} FOR UPDATE")
                .ToListAsync(token)).Single();
            if (season.SportId != sport)
            {
                return new(false, "IntegrityConflict", seasonId);
            }            // Current authorization is rechecked even on an idempotent retry. No role-name fallback.
            var store = new MatchIntegrationRepository(context);
            async Task<bool> AuthorizeLocked()
            {
                await using var user = store.Command("SELECT Id FROM Users WHERE Id=@actor AND Status=0 FOR SHARE", ("@actor", actor));
                if (await user.ExecuteScalarAsync(token) is null)
                {
                    return false;
                }
                await using var permission = store.Command(
                    "SELECT p.Id FROM Permissions p JOIN RolePermissions rp ON rp.PermissionId=p.Id JOIN UserRoles ur ON ur.RoleId=rp.RoleId WHERE ur.UserId=@actor AND p.Name=@permission FOR SHARE",
                    ("@actor", actor),
                    ("@permission", Permissions.ManageRankSeasons));
                return await permission.ExecuteScalarAsync(token) is not null;
            }
            if (!await CanManageAsync(actor, token))
            {
                return new(false, "Forbidden", seasonId);
            }
            var audit = await context.RankSeasonVoidAudits
                .AsNoTracking()
                .SingleOrDefaultAsync(a => a.SeasonId == seasonId, token);
            if (season.Status == RankSeasonStatus.VOIDED)
            {
                return !await AuthorizeLocked() ? new(
                    false,
                    "Forbidden",
                    seasonId) : audit is not null
                    && audit.Matches(season) ? new(
                    true,
                    "AlreadyVoided",
                    seasonId,
                    audit.Id,
                    audit.VoidedAt,
                    season.Version) : new(
                    false,
                    "IntegrityConflict",
                    seasonId);
            }
            if (season.Status is not (RankSeasonStatus.UPCOMING or RankSeasonStatus.CLOSING) || audit is not null)
            {
                return new(false, "InvalidState", seasonId);
            }
            var now = SeasonEnrollmentService.UtcNow(clock);
            if (now < season.EndAt)
            {
                return new(false, "SeasonNotEnded", seasonId);
            }
            var evidence = await EmptySeasonVoidEvidence.AssessAsync(context, season, token);
            if (!evidence.Eligible)
            {
                return new(false, evidence.Code, seasonId);
            }
            if (!await AuthorizeLocked())
            {
                return new(false, "Forbidden", seasonId);
            }
            audit = new(season, actor, evidence.Classification!, reason, now, evidence.Fingerprint!);
            context.RankSeasonVoidAudits.Add(audit);
            await context.SaveChangesAsync(token);
            season.TransitionTo(RankSeasonStatus.VOIDED, now);
            await context.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            return new(true, "Voided", seasonId, audit.Id, audit.VoidedAt, season.Version);
        }
        catch
        {
            await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }
}
