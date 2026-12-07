using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed record DashboardMonth(string Month, decimal Revenue, int Bookings);
public sealed record DashboardVenue(int Id, string Name, decimal Revenue, int Bookings);
public sealed record DashboardCourt(int Id, string Name, string VenueName, int Bookings, decimal Revenue);
public sealed record DashboardSnapshot(
    string Scope,
    DateTime From,
    DateTime To,
    int TotalBookings,
    int CompletedBookings,
    decimal GrossRevenue,
    decimal Refunds,
    decimal NetRevenue,
    decimal AverageBookingValue,
    decimal OccupancyRate,
    IReadOnlyList<DashboardMonth> Monthly,
    IReadOnlyList<DashboardVenue> Venues,
    IReadOnlyList<DashboardCourt> Courts)
{
    public DashboardBookingAnalytics? BookingAnalytics { get; init; }
}

public sealed class DashboardService(AppDbContext db, TimeProvider clock)
{
    public async Task<DashboardSnapshot> ReadAsync(
        System.Security.Claims.ClaimsPrincipal actor,
        string range = "7d",
        CancellationToken token = default)
    {
        var userId = VenueAccess.UserId(actor);
        if (!userId.HasValue)
        {
            throw new BookingRequestException(403, "Vui long dang nhap.");
        }
        if (!VenueAccess.IsAdmin(actor) && !VenueAccess.HasRole(actor, "OWNER") && !VenueAccess.HasRole(actor, "STAFF"))
        {
            throw new BookingRequestException(403, "Khong co quyen xem dashboard.");
        }
        var today = clock.GetUtcNow().UtcDateTime.AddHours(7).Date;
        var from = range switch
        {
            "30d" => today.AddDays(-29),
            "quarter" => new DateTime(today.Year, ((today.Month - 1) / 3) * 3 + 1, 1),
            _ => today.AddDays(-6)
        };
        var paidFromUtc = from.AddHours(-7);
        var paidUntilUtc = today.AddDays(1).AddHours(-7);
        var venues = VenueAccess.OperationalVenues(db, actor).AsNoTracking();
        var courtIds = venues.SelectMany(v => v.Courts).Select(c => c.Id);
        var bookingRows = await db.BookingDetails
            .AsNoTracking()
            .Include(x => x.Booking)
            .ThenInclude(x => x.Payments)
            .Where(x => x.Date >= from.AddDays(-1)
                && x.Date < today.AddDays(1)
                && courtIds.Contains(x.CourtId))
            .ToListAsync(token);
        var detailRows = bookingRows.Where(x => x.Date >= from).ToArray();
        var slotIds = bookingRows.Select(x => x.TimeSlotId).Distinct().ToArray();
        var slots = await db.TimeSlots.AsNoTracking().Where(x => slotIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, token);
        var schedules = await db.CourtSchedules
            .AsNoTracking()
            .Where(x => courtIds.Contains(x.CourtId) && x.IsActive)
            .ToListAsync(token);
        var totalBookings = detailRows.Select(x => x.BookingId).Distinct().Count();
        var completed = detailRows
            .Where(x => x.Booking.Status == BookingStatus.Completed)
            .Select(x => x.BookingId)
            .Distinct()
            .Count();
        var paymentIds = await db.PaymentAllocations
            .AsNoTracking()
            .Where(x => courtIds.Contains(x.CourtId))
            .Select(x => x.PaymentId)
            .Distinct()
            .ToListAsync(token);
        var payments = await db.Payments
            .AsNoTracking()
            .Where(x => paymentIds.Contains(x.Id)
                && x.Status == PaymentStatus.Success
                && x.PaidAt >= paidFromUtc
                && x.PaidAt < paidUntilUtc
                && x.OrderCode != null
                && !x.IsDemo
                && !x.IsMock
                && x.ReconciliationReason == null)
            .ToListAsync(token);
        var gross = payments.Sum(x => x.ReceivedAmount);
        var refunds = await db.BookingRefunds
            .AsNoTracking()
            .Where(x => payments.Select(p => p.Id).Contains(x.PaymentId)).SumAsync(x => (decimal?)x.Amount, token) ?? 0;
        var monthly = payments
            .GroupBy(x => x.PaidAt!.Value.AddHours(7).ToString("yyyy-MM"))
            .OrderBy(month => month.Key)
            .Select(month => new DashboardMonth(
                month.Key,
                month.Sum(p => p.ReceivedAmount),
                month.Count()))
            .ToArray();
        var venueIds = await venues.Select(x => x.Id).ToArrayAsync(token);
        var venueRows = await (from allocation in db.PaymentAllocations.AsNoTracking()
                               join venue in db.Venues.AsNoTracking() on allocation.VenueId equals venue.Id
                               where payments.Select(p => p.Id).Contains(allocation.PaymentId)
                                   && venueIds.Contains(allocation.VenueId)
                               group allocation by new
                               {
                                   allocation.VenueId,
                                   venue.Name
                               } into grouped
                               select new DashboardVenue(
                                   grouped.Key.VenueId,
                                   grouped.Key.Name,
                                   grouped.Sum(a => a.Amount),
                                   grouped
                                   .Select(a => a.PaymentId)
                                   .Distinct()
                                   .Count())).ToListAsync(token);
        var courtRows = await (from allocation in db.PaymentAllocations.AsNoTracking()
                               join court in db.Courts.AsNoTracking() on allocation.CourtId equals court.Id
                               join venue in db.Venues.AsNoTracking() on court.VenueId equals venue.Id
                               where payments.Select(p => p.Id).Contains(allocation.PaymentId)
                                   && courtIds.Contains(allocation.CourtId)
                               group allocation by new
                               {
                                   allocation.CourtId,
                                   CourtName = court.Name,
                                   VenueName = venue.Name
                               } into grouped
                               select new DashboardCourt(
                                   grouped.Key.CourtId,
                                   grouped.Key.CourtName,
                                   grouped.Key.VenueName,
                                   grouped
                                   .Select(a => a.PaymentId)
                                   .Distinct()
                                   .Count(),
                                   grouped.Sum(a => a.Amount))).ToListAsync(token);
        decimal availableMinutes = 0;
        for (var day = from.Date; day <= today.Date; day = day.AddDays(1))
        {
            var dayOfWeek = day.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)day.DayOfWeek;
            availableMinutes += schedules.Where(x => x.DayOfWeek == dayOfWeek && x.CloseTime > x.OpenTime)
                .Sum(x => (decimal)(x.CloseTime - x.OpenTime).TotalMinutes);
        }
        var bookedMinutes = detailRows
            .Where(x => x.Booking.Status is BookingStatus.Confirmed or BookingStatus.Completed)
            .Where(x => slots.TryGetValue(x.TimeSlotId, out var slot) && slot.EndTime > slot.StartTime)
            .Sum(x => (decimal)(slots[x.TimeSlotId].EndTime - slots[x.TimeSlotId].StartTime).TotalMinutes);
        var occupancy = availableMinutes <= 0 ? 0 : decimal.Round(Math.Min(100, bookedMinutes * 100 / availableMinutes), 2);
        var average = totalBookings == 0 ? 0 : decimal.Round((gross - refunds) / totalBookings, 2);
        var analyticsCourts = await db.Courts.AsNoTracking().Where(x => courtIds.Contains(x.Id))
            .Include(x => x.Venue).Include(x => x.Sport).Include(x => x.CourtSchedules)
            .Include(x => x.CourtPrices).ThenInclude(x => x.TimeSlot).AsSplitQuery().ToListAsync(token);
        return new(
            VenueAccess.IsAdmin(actor) ? "admin" : VenueAccess.HasRole(actor, "OWNER") ? "owner" : "staff",
            from,
            today,
            totalBookings,
            completed,
            gross,
            refunds,
            gross - refunds,
            average,
            occupancy,
            monthly,
            venueRows,
            courtRows)
        {
            BookingAnalytics = DashboardBookingAnalytics.Calculate(from, today, bookingRows, slots, analyticsCourts)
        };
    }
}
