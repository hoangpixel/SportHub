using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed record BookingPlayedSlot(
    int DetailId,
    int CourtId,
    string CourtName,
    int VenueId,
    string VenueName,
    DateTime Date,
    TimeSpan StartTime,
    TimeSpan EndTime,
    decimal Price,
    DateTime StartsAt,
    DateTime EndsAt);
public sealed record BookingLifecycle(
    bool IsKnown,
    IReadOnlyList<BookingPlayedSlot> Slots,
    DateTime? EndsAt,
    bool AllCheckedOut)
{
    public bool HasEnded => IsKnown && EndsAt <= CourtUsageReader.LocalNow;
}

public sealed class BookingLifecycleService(AppDbContext context)
{
    public async Task<BookingLifecycle> ReadAsync(int bookingId)
    {
        var details = await context.BookingDetails
            .AsNoTracking()
            .Where(detail => detail.BookingId == bookingId)
            .OrderBy(detail => detail.Id)
            .ToListAsync();
        var courtIds = details.Select(detail => detail.CourtId).Distinct().ToList();
        var courts = await context.Courts
            .AsNoTracking()
            .Include(court => court.Venue)
            .Where(court => courtIds.Contains(court.Id))
            .ToDictionaryAsync(court => court.Id);
        var slotIds = details.Select(detail => detail.TimeSlotId).Distinct().ToList();
        var slots = await context.TimeSlots
            .AsNoTracking()
            .Where(slot => slotIds.Contains(slot.Id))
            .ToDictionaryAsync(slot => slot.Id);
        if (details.Count == 0
            || courtIds.Count != 1
            || courts.Count != 1
            || courts.Values.Any(court => court.Venue == null)
            || details.Any(detail => !slots.ContainsKey(detail.TimeSlotId)))
        {
            return new(false, [], null, false);
        }
        var result = new List<BookingPlayedSlot>();
        foreach (var detail in details)
        {
            var slot = slots[detail.TimeSlotId];
            var window = BookingTimeRange.From(detail.Date, slot.StartTime, slot.EndTime);
            if (window == null)
            {
                return new(false, [], null, false);
            }
            var court = courts[detail.CourtId];
            result.Add(new(detail.Id, court.Id, court.Name, court.VenueId, court.Venue!.Name, detail.Date,
                slot.StartTime, slot.EndTime, detail.Price, window.Start, window.End));
        }
        var detailIds = details.Select(detail => detail.Id).ToList();
        var sessions = await context.CourtUseSessions
            .AsNoTracking()
            .Where(session => detailIds.Contains(session.BookingDetailId))
            .ToListAsync();
        var attendance = await context.BookingAttendances
            .AsNoTracking()
            .Where(row => detailIds.Contains(row.BookingDetailId)
                && row.CheckedInAt != null
                && row.CheckedOutAt >= row.CheckedInAt)
            .Select(row => row.BookingDetailId)
            .ToListAsync();
        var checkedOut = result
            .GroupBy(slot => (slot.CourtId, slot.Date.Date))
            .SelectMany(group => BookingAttendanceService.Partition(
                group,
                slot => new(slot.StartsAt, slot.EndsAt),
                slot => slot.DetailId))
            .All(group => attendance.Contains(group[0].DetailId)
                ||
                group.All(slot => sessions.Any(session => session.BookingDetailId == slot.DetailId
                    && session.CourtId == slot.CourtId
                    && session.ActiveCourtId == null
                    && session.EndedAt.HasValue
                    && session.EndedAt >= session.StartedAt)));
        return new(true, result, result.Max(slot => slot.EndsAt), checkedOut);
    }

    public async Task<bool> CompleteAsync(int courtId, int bookingId, bool required)
    {
        if (context.Database.IsRelational() && context.Database.CurrentTransaction == null)
        {
            throw new InvalidOperationException("Completion requires the court transaction.");
        }
        Booking? booking;
        if (context.Database.IsRelational())
        {
            booking = await context.Bookings
                .FromSqlInterpolated($"SELECT * FROM Bookings WHERE Id = {bookingId} FOR UPDATE")
                .SingleOrDefaultAsync();
        }
        else
        {
            booking = await context.Bookings.SingleOrDefaultAsync(booking => booking.Id == bookingId);
        }
        if (booking == null)
        {
            throw new BookingRequestException(404, "Khong tim thay booking.");
        }
        var lifecycle = await ReadAsync(bookingId);
        var valid = lifecycle.IsKnown && lifecycle.Slots.All(slot => slot.CourtId == courtId);
        if (booking.Status == BookingStatus.Completed && valid)
        {
            return true;
        }
        if (booking.Status != BookingStatus.Confirmed || !valid || !lifecycle.HasEnded || !lifecycle.AllCheckedOut)
        {
            if (required)
            {
                throw new BookingRequestException(409,
                                "Can booking CONFIRMED dung san, het gio cua tat ca slot va moi chi tiet da check-in/check-out de hoan tat.");
            }
            return false;
        }
        booking.Status = BookingStatus.Completed;
        await context.SaveChangesAsync();
        return true;
    }
}

