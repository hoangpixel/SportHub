using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;

namespace SportHub.API.Services;

public static class CourtWriteLock
{
    public static async Task<IDbContextTransaction?> BeginAsync(AppDbContext context, int courtId)
    {
        if (!context.Database.IsRelational()) return null;
        var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        try
        {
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
