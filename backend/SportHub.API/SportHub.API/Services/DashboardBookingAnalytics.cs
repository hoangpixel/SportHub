using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed record DashboardDay(DateOnly Date, decimal Value, int Bookings);
public sealed record DashboardSport(int Id, string Name, int Bookings);
public sealed record DashboardHour(int Hour, decimal? Occupancy);
public sealed record DashboardBookingVenue(int Id, string Name, decimal Value, int Bookings);
public sealed record DashboardBookingAnalytics(
    decimal ConfirmedValue,
    decimal? AverageValue,
    decimal? PeakOccupancy,
    IReadOnlyList<DashboardDay> Daily,
    IReadOnlyList<DashboardSport> Sports,
    IReadOnlyList<DashboardHour> Hours,
    IReadOnlyList<DashboardBookingVenue> Venues)
{
    public static DashboardBookingAnalytics Calculate(
        DateTime from,
        DateTime to,
        IEnumerable<BookingDetail> source,
        IReadOnlyDictionary<int, TimeSlot> slots,
        IReadOnlyList<Court> courts)
    {
        var courtById = courts.ToDictionary(court => court.Id);
        var rows = source.Where(row => courtById.ContainsKey(row.CourtId)).ToArray();
        var inPeriod = rows.Where(row => row.Date >= from && row.Date < to.AddDays(1)).ToArray();
        var confirmed = inPeriod.Where(IsConfirmed).ToArray();
        var dates = Enumerable.Range(0, (to - from).Days + 1)
            .Select(offset => from.AddDays(offset))
            .ToArray();
        var byDate = inPeriod.ToLookup(row => row.Date.Date);
        var daily = dates.Select(date => new DashboardDay(DateOnly.FromDateTime(date),
            ValueOf(byDate[date].Where(IsConfirmed)), CountBookings(byDate[date]))).ToArray();
        var sports = inPeriod
            .GroupBy(row => courtById[row.CourtId].SportId)
            .Select(group => new DashboardSport(
                group.Key,
                courtById[group.First().CourtId].Sport?.Name ?? $"Môn #{group.Key}",
                CountBookings(group)))
            .OrderByDescending(row => row.Bookings)
            .ThenBy(row => row.Id)
            .ToArray();
        var venues = inPeriod
            .GroupBy(row => courtById[row.CourtId].VenueId)
            .Select(group => new DashboardBookingVenue(group.Key, courtById[group.First().CourtId].Venue!.Name,
                ValueOf(group.Where(IsConfirmed)), CountBookings(group)))
            .OrderByDescending(row => row.Value)
            .ThenByDescending(row => row.Bookings)
            .ThenBy(row => row.Id)
            .Take(4)
            .ToArray();
        var value = ValueOf(confirmed);
        var confirmedCount = CountBookings(confirmed);
        var (hours, peak) = Occupancy(dates, rows.Where(IsConfirmed), slots, courts);
        return new(
            value,
            confirmedCount == 0 ? null : decimal.Round(value / confirmedCount, 2),
            peak,
            daily,
            sports,
            hours,
            venues);
    }

    private static bool IsConfirmed(BookingDetail row) =>
        row.Booking.Status == BookingStatus.Completed
        ||
        row.Booking.Status == BookingStatus.Confirmed
            && row.Booking.Payments.Any(payment => payment.Status == PaymentStatus.Success);

    private static int CountBookings(IEnumerable<BookingDetail> rows) =>
        rows
        .Select(row => row.BookingId)
        .Distinct()
        .Count();

    // Allocate the discount using the original booking subtotal, including any details outside this scope.
    private static decimal ValueOf(IEnumerable<BookingDetail> rows) => decimal.Round(rows.Sum(row =>
        row.Booking.Subtotal > 0 ? row.Booking.TotalAmount * row.Price / row.Booking.Subtotal : 0m), 2);

    private static (DashboardHour[] Hours, decimal? Peak) Occupancy(
        DateTime[] dates,
        IEnumerable<BookingDetail> rows,
        IReadOnlyDictionary<int, TimeSlot> slots,
        IReadOnlyList<Court> courts)
    {
        var ranges = rows
            .Where(row => slots.ContainsKey(row.TimeSlotId))
            .Select(row =>
        {
            var slot = slots[row.TimeSlotId];
            return (row.CourtId, Range: BookingTimeRange.From(row.Date.Date, slot.StartTime, slot.EndTime));
        })
            .Where(item => item.Range is not null)
            .SelectMany(item => new[] { item.Range!.Start.Date, item.Range.End.AddTicks(-1).Date }
                .Distinct()
                .Select(date => (item.CourtId, Date: date, Range: item.Range)))
            .ToLookup(item => (item.CourtId, item.Date), item => item.Range!);
        var available = new decimal[24];
        var booked = new decimal[24];
        decimal peakAvailable = 0, peakBooked = 0;

        foreach (var court in courts)
        {
            var schedules = court.CourtSchedules
                .Where(schedule => schedule.IsActive
                    && schedule.CloseTime > schedule.OpenTime)
                .ToLookup(schedule => schedule.DayOfWeek);
            foreach (var date in dates)
            {
                var day = date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;
                var open = schedules[day]
                    .Select(schedule => new BookingTimeRange(date + schedule.OpenTime, date + schedule.CloseTime))
                    .ToArray();
                if (open.Length == 0)
                {
                    continue;
                }
                var occupied = ranges[(court.Id, date)].ToArray();
                var occupiedWhileOpen = Intersections(open, occupied).ToArray();
                for (var hour = 0; hour < 24; hour++)
                {
                    var window = new BookingTimeRange(date.AddHours(hour), date.AddHours(hour + 1));
                    available[hour] += Minutes(Intersections(open, [window]));
                    booked[hour] += Minutes(Intersections(occupiedWhileOpen, [window]));
                }
                var configuredPeak = (CourtPricing.GetSlots(court, date) ?? [])
                    .Where(slot => slot.IsPeak == true
                        && slot.PeakStartTime.HasValue
                        && slot.PeakEndTime > slot.PeakStartTime)
                    .Select(slot => new BookingTimeRange(date + slot.PeakStartTime!.Value, date + slot.PeakEndTime!.Value))
                    .ToArray();
                peakAvailable += Minutes(Intersections(open, configuredPeak));
                peakBooked += Minutes(Intersections(occupiedWhileOpen, configuredPeak));
            }
        }
        var first = Array.FindIndex(available, minutes => minutes > 0);
        var last = Array.FindLastIndex(available, minutes => minutes > 0);
        var hours = first < 0 ? [] : Enumerable.Range(first, last - first + 1)
            .Select(hour => new DashboardHour(hour, Percent(booked[hour], available[hour]))).ToArray();
        return (hours, Percent(peakBooked, peakAvailable));
    }

    private static decimal? Percent(decimal booked, decimal available) =>
        available == 0 ? null : decimal.Round(booked * 100 / available, 2);

    private static IEnumerable<BookingTimeRange> Intersections(
        IEnumerable<BookingTimeRange> left,
        IReadOnlyList<BookingTimeRange> right)
    {
        foreach (var a in left)
        {
            foreach (var b in right)
            {
                var start = a.Start > b.Start ? a.Start : b.Start;
                var end = a.End < b.End ? a.End : b.End;
                if (end > start)
                {
                    yield return new(start, end);
                }
            }
        }
    }

    private static decimal Minutes(IEnumerable<BookingTimeRange> source)
    {
        decimal total = 0;
        var coveredUntil = DateTime.MinValue;
        foreach (var interval in source.OrderBy(item => item.Start))
        {
            var start = interval.Start > coveredUntil ? interval.Start : coveredUntil;
            if (interval.End <= start)
            {
                continue;
            }
            total += (decimal)(interval.End - start).TotalMinutes;
            coveredUntil = interval.End;
        }
        return total;
    }
}
