using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Domain.Ranking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Repositories.Interfaces;

namespace SportHub.API.Repositories;

public sealed class RankSeasonRepository(AppDbContext context) : IRankSeasonRepository
{
    public async Task<RankSeason> CreateAsync(
        RankSeason season,
        CancellationToken cancellationToken = default)
    {
        RequireClean();
        if (season.Id != 0 || season.Status != RankSeasonStatus.UPCOMING)
        {
            throw new InvalidOperationException("Create a new UPCOMING season first.");
        }
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await RankSeasonWriteLock.AcquireAsync(context, season.SportId, cancellationToken);
        var existing = await context.RankSeasons.AsNoTracking().Where(s => s.SportId == season.SportId)
            .ToListAsync(cancellationToken);
        RankSeasonRules.ValidateNewSeason(season, existing);
        context.RankSeasons.Add(season);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return season;
    }

    public async Task<RankSeason> TransitionAsync(int seasonId, RankSeasonStatus next, DateTime changedAt,
        CancellationToken cancellationToken = default)
    {
        RequireClean();
        if (next is RankSeasonStatus.CLOSED or RankSeasonStatus.VOIDED)
        {
            throw new InvalidOperationException("Persist CLOSED/VOIDED only through their dedicated audited services.");
        }
        RankSeasonRules.RequireUtc(changedAt, nameof(changedAt));
        if (next == RankSeasonStatus.ACTIVE)
        {
            return await new Services.SeasonEnrollmentService(context, TimeProvider.System).ActivateAsync(seasonId, token: cancellationToken);
        }
        var sportId = await context.RankSeasons.AsNoTracking().Where(s => s.Id == seasonId)
            .Select(s => (int?)s.SportId).SingleOrDefaultAsync(cancellationToken)
            ?? throw new KeyNotFoundException("Season does not exist.");
        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await RankSeasonWriteLock.AcquireAsync(context, sportId, cancellationToken);
        var season = await context.RankSeasons.SingleAsync(s => s.Id == seasonId, cancellationToken);
        await context.Entry(season).ReloadAsync(cancellationToken);
        if (season.SportId != sportId)
        {
            throw new InvalidOperationException("Season Sport changed during routing.");
        }
        if (RankSeasonRules.IsOccupying(next) && await context.RankSeasons
            .AsNoTracking()
            .AnyAsync(
            s => s.SportId == sportId && s.Id != seasonId
                && (s.Status == RankSeasonStatus.ACTIVE || s.Status == RankSeasonStatus.CLOSING), cancellationToken))
        {
            throw new InvalidOperationException("This sport already has an ACTIVE/CLOSING season.");
        }
        season.TransitionTo(next, changedAt);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return season;
    }

    private void RequireClean()
    {
        if (context.Database.CurrentTransaction is not null || context.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Season writes require their own clean unit of work.");
        }
        context.ChangeTracker.Clear();
    }
}
