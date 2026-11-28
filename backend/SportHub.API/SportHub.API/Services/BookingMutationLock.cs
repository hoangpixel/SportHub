using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;

namespace SportHub.API.Services;

public sealed class BookingMutationLock : IAsyncDisposable
{
    private static readonly SemaphoreSlim MemoryGate = new(1, 1);
    private readonly IDbContextTransaction? transaction;
    private readonly bool memory;
    private BookingMutationLock(IDbContextTransaction? transaction, bool memory) { this.transaction = transaction; this.memory = memory; }
    public static async Task<BookingMutationLock> BeginAsync(AppDbContext context, int bookingId)
    {
        if (!context.Database.IsRelational()) { await MemoryGate.WaitAsync(); return new(null, true); }
        var courtIds = await context.BookingDetails.AsNoTracking().Where(detail => detail.BookingId == bookingId)
            .Select(detail => detail.CourtId).Distinct().Order().ToListAsync();
        var transaction = await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        try
        {
            foreach (var courtId in courtIds)
                await context.Courts.FromSqlInterpolated($"SELECT * FROM courts WHERE id = {courtId} FOR UPDATE").AsNoTracking().ToListAsync();
            await context.Bookings.FromSqlInterpolated($"SELECT * FROM Bookings WHERE Id = {bookingId} FOR UPDATE").AsNoTracking().ToListAsync();
            return new(transaction, false);
        }
        catch { await transaction.DisposeAsync(); throw; }
    }
    public Task CommitAsync() => transaction?.CommitAsync() ?? Task.CompletedTask;
    public async ValueTask DisposeAsync()
    {
        if (transaction != null) await transaction.DisposeAsync();
        if (memory) MemoryGate.Release();
    }
}
