using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;

namespace SportHub.API.Services;

public static class CourtWriteLock
{
    internal static async Task LockVenueCourtsAsync(AppDbContext context, int venueId)
    {
        if (context.Database.IsRelational())
        {
            await context.Courts
                .FromSqlInterpolated($"SELECT * FROM courts WHERE venue_id = {venueId} ORDER BY id FOR UPDATE")
                .AsNoTracking()
                .ToListAsync();
        }
    }

    public static async Task<IDbContextTransaction?> BeginAsync(
        AppDbContext context,
        int courtId,
        int? personalUserId = null,
        System.Data.IsolationLevel? isolation = null,
        bool lockSport = false,
        int? targetSportId = null)
    {
        if (!context.Database.IsRelational())
        {
            return null;
        }
        var transaction = await context.Database.BeginTransactionAsync(isolation ?? (personalUserId.HasValue
            || lockSport
            || targetSportId.HasValue
            ? System.Data.IsolationLevel.ReadCommitted : System.Data.IsolationLevel.Serializable));
        try
        {
            int? originalSportId = null;
            if (lockSport || targetSportId.HasValue)
            {
                originalSportId = await context.Courts.Where(court => court.Id == courtId)
                    .Select(court => (int?)court.SportId).SingleOrDefaultAsync();
                var sportIds = new[] { originalSportId, targetSportId }.OfType<int>().Distinct().Order();
                foreach (var sportId in sportIds)
                {
                    await RankSeasonWriteLock.FindAsync(context, sportId);
                }
            }

            if (personalUserId.HasValue)
            {
                await context.Users
                    .FromSqlInterpolated($"SELECT * FROM Users WHERE Id = {personalUserId.Value} FOR UPDATE")
                    .AsNoTracking()
                    .ToListAsync();
            }
            var courts = await context.Courts
                .FromSqlInterpolated($"SELECT * FROM courts WHERE id = {courtId} FOR UPDATE")
                .AsNoTracking()
                .ToListAsync();
            if ((lockSport || targetSportId.HasValue) && courts.SingleOrDefault() is { } court
                && court.SportId != originalSportId)
            {
                throw new BookingRequestException(409, "Môn của sân vừa thay đổi. Vui lòng thử lại.");
            }
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
