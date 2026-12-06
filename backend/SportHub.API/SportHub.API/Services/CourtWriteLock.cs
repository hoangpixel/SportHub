using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;

namespace SportHub.API.Services;

public static class CourtWriteLock
{
    internal static async Task LockVenueCourtsAsync(AppDbContext context, int venueId)
    {
        if (context.Database.IsRelational())
            await context.Courts.FromSqlInterpolated($"SELECT * FROM courts WHERE venue_id = {venueId} ORDER BY id FOR UPDATE")
                .AsNoTracking().ToListAsync();
    }

    public static async Task<IDbContextTransaction?> BeginAsync(AppDbContext context, int courtId, int? personalUserId = null,
        System.Data.IsolationLevel? isolation = null)
    {
        if (!context.Database.IsRelational()) return null;
        var transaction = await context.Database.BeginTransactionAsync(isolation ?? (personalUserId.HasValue
            ? System.Data.IsolationLevel.ReadCommitted : System.Data.IsolationLevel.Serializable));
        try
        {
            if (personalUserId.HasValue)
                await context.Users.FromSqlInterpolated($"SELECT * FROM Users WHERE Id = {personalUserId.Value} FOR UPDATE").AsNoTracking().ToListAsync();
            await context.Courts.FromSqlInterpolated($"SELECT * FROM courts WHERE id = {courtId} FOR UPDATE").AsNoTracking().ToListAsync();
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
