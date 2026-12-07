using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories;

namespace SportHub.API.Services;

public sealed class SeasonAdminForbiddenException : Exception;
public sealed record SeasonLifecycleActor
{
    private SeasonLifecycleActor(string source, int? user)
    {
        Source = source;
        UserId = user;
    }
    public string Source { get; }
    public int? UserId { get; }
    public static SeasonLifecycleActor Manual(int user) =>
        user > 0 ? new("MANUAL", user) : throw new ArgumentException("A current account is required.");
    public static SeasonLifecycleActor Scheduler { get; } = new("SCHEDULER", null);
}
public sealed record SeasonCommandResult(
    string Code,
    int SeasonId,
    int SportId,
    string Status,
    int Version,
    int? AuditId,
    bool Changed);

public sealed class SeasonLifecycleService(
    AppDbContext context,
    SeasonEnrollmentService enrollment,
    TimeProvider clock,
    ILogger<SeasonLifecycleService> logger,
    ControlledSeasonCompletionGate? targetGate = null)
{
    private void RequireClean()
    {
        if (!context.Database.IsRelational()
            || context.Database.CurrentTransaction is not null
            || context.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Lifecycle commands require a clean independent relational unit of work.");
        }
        context.ChangeTracker.Clear();
    }
    private async Task Authorize(SeasonLifecycleActor actor, bool locked, CancellationToken token)
    {
        if (actor.Source == "SCHEDULER" && actor.UserId is null)
        {
            return;
        }
        if (actor.Source != "MANUAL" || actor.UserId is not int id)
        {
            throw new SeasonAdminForbiddenException();
        }
        if (!locked)
        {
            if (!await new RankSeasonVoidService(context, clock).CanManageAsync(id, token))
            {
                throw new SeasonAdminForbiddenException();
            }
            return;
        }
        var store = new MatchIntegrationRepository(context);
        await using var user = store.Command("SELECT Id FROM Users WHERE Id=@user AND Status=0 FOR SHARE", ("@user", id));
        if (await user.ExecuteScalarAsync(token) is null)
        {
            throw new SeasonAdminForbiddenException();
        }
        await using var grant = store.Command(
            "SELECT p.Id FROM Permissions p JOIN RolePermissions rp ON rp.PermissionId=p.Id JOIN UserRoles ur ON ur.RoleId=rp.RoleId WHERE ur.UserId=@user AND p.Name=@permission FOR SHARE",
            ("@user", id),
            ("@permission", Permissions.ManageRankSeasons));
        if (await grant.ExecuteScalarAsync(token) is null)
        {
            throw new SeasonAdminForbiddenException();
        }
    }
    public async Task<SeasonCommandResult> CreateAsync(
        int sport,
        int number,
        string name,
        DateTime start,
        DateTime end,
        int actor,
        CancellationToken token = default)
    {
        RequireClean();
        var origin = SeasonLifecycleActor.Manual(actor);
        var now = SeasonEnrollmentService.UtcNow(clock);
        RankSeasonRules.RequireUtc(start, nameof(start));
        RankSeasonRules.RequireUtc(end, nameof(end));
        start = new(start.Ticks - start.Ticks % 10, DateTimeKind.Utc);
        end = new(end.Ticks - end.Ticks % 10, DateTimeKind.Utc);
        var candidate = new RankSeason(sport, number, name, start, end, now);
        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            await RankSeasonWriteLock.AcquireAsync(context, sport, token);
            await Authorize(origin, false, token);
            if (!await context.Sports.AnyAsync(s => s.Id == sport && s.Status == "ACTIVE", token))
            {
                throw new ConflictException("Sport is not ACTIVE.");
            }
            var existing = await context.RankSeasons
                .AsNoTracking()
                .Where(s => s.SportId == sport)
                .ToListAsync(token);
            var same = existing.SingleOrDefault(s => s.SeasonNumber == number);
            if (same is not null && same.Name == candidate.Name && same.StartAt == start && same.EndAt == end)
            {
                await Authorize(origin, true, token);
                return Result(same, "AlreadyExists", false, null);
            }
            try
            {
                RankSeasonRules.ValidateNewSeason(candidate, existing);
            }
            catch (InvalidOperationException)
            {
                throw new ConflictException("Season number or period conflicts with existing history.");
            }
            await Authorize(origin, true, token);
            context.RankSeasons.Add(candidate);
            await context.SaveChangesAsync(token);
            var audit = new RankSeasonLifecycleAudit(candidate, null, 0, origin.Source, origin.UserId, now);
            context.RankSeasonLifecycleAudits.Add(audit);
            await context.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            Log(candidate, origin, "Created");
            return Result(candidate, "Created", true, audit.Id);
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
    public async Task<SeasonCommandResult> AdvanceAsync(
        int id,
        RankSeasonStatus target,
        SeasonLifecycleActor actor,
        int? expectedVersion = null,
        CancellationToken token = default)
    {
        if (target is not (RankSeasonStatus.ACTIVE or RankSeasonStatus.CLOSING))
        {
            throw new ArgumentException("Lifecycle administration only activates or closes for processing.");
        }
        RequireClean();
        var sport = await context.RankSeasons
            .AsNoTracking()
            .Where(s => s.Id == id)
            .Select(s => (int?)s.SportId)
            .SingleOrDefaultAsync(token) ?? throw new KeyNotFoundException("Season does not exist.");
        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try
        {
            if (actor == SeasonLifecycleActor.Scheduler && targetGate is not null)
            {
                await targetGate.ValidateEffectiveTargetAsync(token);
            }
            await RankSeasonWriteLock.AcquireAsync(context, sport, token);
            var season = (await context.RankSeasons
                .FromSqlInterpolated($"SELECT * FROM RankSeasons WHERE Id={id} FOR UPDATE")
                .ToListAsync(token)).Single();
            if (season.SportId != sport)
            {
                throw new ConflictException("Season routing identity changed.");
            }
            await Authorize(actor, false, token);
            var previous = season.Status;
            var version = season.Version;
            var prior = await context.RankSeasonLifecycleAudits
                .AsNoTracking()
                .SingleOrDefaultAsync(a => a.SeasonId == id
                    && a.NewStatus == target.ToString(), token);
            if (target == RankSeasonStatus.ACTIVE)
            {
                if (previous is not (RankSeasonStatus.UPCOMING or RankSeasonStatus.ACTIVE))
                {
                    throw new ConflictException("Season is not UPCOMING/ACTIVE.");
                }
                var now = SeasonEnrollmentService.UtcNow(clock);
                if (previous == RankSeasonStatus.UPCOMING && now >= season.EndAt)
                {
                    throw new ConflictException("OVERDUE_REQUIRES_REVIEW");
                }
                if (previous == RankSeasonStatus.UPCOMING && prior is not null)
                {
                    throw new ConflictException("Lifecycle audit conflicts with UPCOMING state.");
                }
                await enrollment.ActivateLockedAsync(season, expectedVersion, token);
            }
            else
            {
                if (previous is not (RankSeasonStatus.ACTIVE or RankSeasonStatus.CLOSING))
                {
                    throw new ConflictException("Season is not ACTIVE/CLOSING.");
                }
                if (expectedVersion is not null
                    && expectedVersion != version
                    && !(previous == RankSeasonStatus.CLOSING
                    && expectedVersion == version - 1))
                {
                    throw new ConflictException("Season version changed.");
                }
                if (season.EnrollmentActivatedAt is null)
                {
                    throw new ConflictException("Activation proof is missing; review legacy evidence.");
                }
                if (previous == RankSeasonStatus.ACTIVE)
                {
                    if (prior is not null)
                    {
                        throw new ConflictException("Lifecycle audit conflicts with ACTIVE state.");
                    }
                    await CloseLockedCoreAsync(context, season, clock, token);
                }
            }
            await Authorize(actor, true, token);
            if (previous == season.Status)
            {
                return Result(
                    season,
                    target == RankSeasonStatus.ACTIVE ? "AlreadyActive" : "AlreadyClosing",
                    false,
                    prior?.Id);
            }
            var audit = new RankSeasonLifecycleAudit(
                season,
                previous,
                version,
                actor.Source,
                actor.UserId,
                season.UpdatedAt!.Value);
            context.RankSeasonLifecycleAudits.Add(audit);
            await context.SaveChangesAsync(token);
            if (target == RankSeasonStatus.ACTIVE && SeasonEnrollmentService.UtcNow(clock) >= season.EndAt)
            {
                throw new ConflictException("Activation interval ended before commit.");
            }
            await tx.CommitAsync(token);
            Log(season, actor, "Transitioned");
            return Result(season, "Transitioned", true, audit.Id);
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
    // Shared by the standalone Close command and atomic Close+Finalize. Caller holds
    // Sport -> Season locks, owns authorization/audit, and commits or rolls back the whole unit.
    internal static async Task CloseLockedCoreAsync(
        AppDbContext context,
        RankSeason season,
        TimeProvider clock,
        CancellationToken token)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Close requires caller transaction.");
        }
        var now = SeasonEnrollmentService.UtcNow(clock);
        if (season.Status != RankSeasonStatus.ACTIVE || now < season.EndAt || season.EnrollmentActivatedAt is null)
        {
            throw new ConflictException("Season has not reached EndAt or has no valid activation proof.");
        }
        _ = season.ProjectClosing(now); // same status/time/activation rules for preview and mutation
        if (await context.RankSeasonLifecycleAudits.AnyAsync(a => a.SeasonId == season.Id
            && a.NewStatus == "CLOSING", token))
        {
            throw new ConflictException("Lifecycle audit conflicts with ACTIVE state.");
        }
        var sport = season.SportId;
        var ranks = new List<UserSportRank>();
        foreach (var user in await context.UserSportRanks
            .AsNoTracking()
            .Where(r => r.SportId == sport)
            .OrderBy(r => r.UserId)
            .Select(r => r.UserId)
            .ToListAsync(token))
        {
            ranks.Add((await context.UserSportRanks
                .FromSqlInterpolated($"SELECT * FROM UserSportRanks WHERE SportId={sport} AND UserId={user} FOR UPDATE")
                .AsNoTracking()
                .ToListAsync(token)).Single());
        }
        var enrolled = await context.UserSeasonEnrollments
            .AsNoTracking()
            .Where(e => e.SeasonId == season.Id)
            .ToListAsync(token);
        if (enrolled.Count != ranks.Count || ranks.Any(r => enrolled.Count(e => e.Matches(season, r)) != 1))
        {
            throw new ConflictException("Enrollment baseline is incomplete or inconsistent.");
        }
        await SeasonActivationEvidence.RequireNoUnboundConflictAsync(context, sport, token);
        season.TransitionTo(RankSeasonStatus.CLOSING, now);
        await context.SaveChangesAsync(token);
    }
    private static SeasonCommandResult Result(
        RankSeason s,
        string code,
        bool changed,
        int? audit) =>
        new(
        code,
        s.Id,
        s.SportId,
        s.Status.ToString(),
        s.Version,
        audit,
        changed);
    private void Log(
        RankSeason s,
        SeasonLifecycleActor actor,
        string outcome) =>
        logger.LogInformation(
        "RankSeasonLifecycle SeasonId={SeasonId} SportId={SportId} Status={Status} Version={Version} Source={Source} ActorUserId={ActorUserId} Outcome={Outcome}",
        s.Id,
        s.SportId,
        s.Status,
        s.Version,
        actor.Source,
        actor.UserId,
        outcome);
}
