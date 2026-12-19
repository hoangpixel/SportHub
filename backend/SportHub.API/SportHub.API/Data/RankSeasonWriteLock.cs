using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;

namespace SportHub.API.Data;

public static class RankSeasonWriteLock
{
    // All season writers (including Phase 2) lock the existing parent row first.
    public static async Task AcquireAsync(
        AppDbContext context,
        int sportId,
        CancellationToken cancellationToken = default)
    {
        if (await FindAsync(context, sportId, cancellationToken) is null)
        {
            throw new KeyNotFoundException("Sport does not exist.");
        }
    }

    internal static async Task<Sport?> FindAsync(
        AppDbContext context,
        int sportId,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A transaction is required for a season write lock.");
        }
        var sports = await context.Sports
            .FromSqlInterpolated($"SELECT * FROM `Sports` WHERE `Id` = {sportId} FOR UPDATE")
            .AsNoTracking().ToListAsync(cancellationToken);
        return sports.SingleOrDefault();
    }
}
