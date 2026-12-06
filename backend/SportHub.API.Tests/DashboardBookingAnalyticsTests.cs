using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class DashboardBookingAnalyticsTests
{
    [Fact]
    public void SeparatesConfirmedBookingValueFromCountsAndMergesOverlappingOccupiedTime()
    {
        var date = new DateTime(2026, 12, 6);
        var slot = new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(18), EndTime = TimeSpan.FromHours(19) };
        var court = new Court
        {
            Id = 1, VenueId = 1, SportId = 1, Venue = new Venue { Name = "Cơ sở A" }, Sport = new Sport { Name = "Bóng đá" },
            CourtSchedules = [new CourtSchedule { DayOfWeek = 7, OpenTime = TimeSpan.FromHours(18), CloseTime = TimeSpan.FromHours(20) }],
            CourtPrices = [new CourtPrice { TimeSlotId = slot.Id, TimeSlot = slot, IsPeak = true,
                PeakStartTime = TimeSpan.FromHours(18), PeakEndTime = TimeSpan.FromHours(20) }]
        };
        BookingDetail Detail(int id, BookingStatus status, bool paid) => new()
        {
            BookingId = id, Date = date, CourtId = court.Id, TimeSlotId = slot.Id, Price = 120_000,
            Booking = new Booking { Status = status, Subtotal = 120_000, TotalAmount = 90_000,
                Payments = paid ? [new Payment { Status = PaymentStatus.Success }] : [] }
        };

        var stats = DashboardBookingAnalytics.Calculate(date.AddDays(-1), date,
            [Detail(1, BookingStatus.Confirmed, true), Detail(2, BookingStatus.Completed, true), Detail(3, BookingStatus.Confirmed, false)],
            new Dictionary<int, TimeSlot> { [slot.Id] = slot }, [court]);

        Assert.Equal(180_000m, stats.ConfirmedValue);
        Assert.Equal(90_000m, stats.AverageValue);
        Assert.Equal(50m, stats.PeakOccupancy);
        Assert.Equal(0, stats.Daily[0].Bookings);
        Assert.Equal(3, stats.Daily[1].Bookings);
        Assert.Equal(180_000m, stats.Daily[1].Value);
        Assert.Equal(3, Assert.Single(stats.Sports).Bookings);
        Assert.Equal(180_000m, Assert.Single(stats.Venues).Value);
        Assert.Collection(stats.Hours, hour => Assert.Equal(new DashboardHour(18, 100), hour),
            hour => Assert.Equal(new DashboardHour(19, 0), hour));
    }

    [Fact]
    public void KeepsUnknownCapacityAndAverageNullable()
    {
        var date = new DateTime(2026, 12, 6);
        var stats = DashboardBookingAnalytics.Calculate(date, date, [], new Dictionary<int, TimeSlot>(), []);

        Assert.Equal(0m, stats.ConfirmedValue);
        Assert.Null(stats.AverageValue);
        Assert.Null(stats.PeakOccupancy);
        Assert.Empty(stats.Hours);
        Assert.Equal(0, Assert.Single(stats.Daily).Bookings);
    }
}
