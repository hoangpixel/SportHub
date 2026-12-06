using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class PendingBookingTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class Fixture
    {
        private readonly string database = Guid.NewGuid().ToString();
        public Clock Clock { get; } = new();
        public PendingBookingPolicy Policy => new(Clock, new());
        public AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(database).Options);
        public PendingBookingService Service(AppDbContext context) => new(context, Policy);
        public async Task SeedAsync(bool voucher = true)
        {
            await using var context = Context();
            context.Users.AddRange(new User { Id = 1, Username = "first" }, new User { Id = 2, Username = "other" });
            context.Venues.Add(new Venue { Id = 1, OwnerId = 2, Name = "Pending venue", Address = "Demo" });
            context.Courts.Add(new Court { Id = 1, VenueId = 1, Name = "Pending court" });
            context.TimeSlots.Add(new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) });
            context.Vouchers.AddRange(new Voucher { Id = 1, Code = "PEND20", DiscountType = DiscountType.Percent, DiscountValue = 20, UsageLimit = 10, ExpiryDate = CourtUsageReader.LocalNow.AddDays(10) },
                new Voucher { Id = 2, Code = "PENDOTHER", DiscountType = DiscountType.Percent, DiscountValue = 20, UsageLimit = 10, ExpiryDate = CourtUsageReader.LocalNow.AddDays(10) });
            context.Bookings.Add(new Booking { Id = 1, UserId = 1, BookingCode = "PENDINGTEST", BookingDate = CourtUsageReader.LocalNow.Date.AddDays(5),
                CreatedAtUtc = Clock.Now.UtcDateTime, HoldExpiresAtUtc = Clock.Now.UtcDateTime.AddMinutes(15), DeadlineSource = "CREATED",
                Subtotal = 390000, Discount = voucher ? 78000 : 0, TotalAmount = voucher ? 312000 : 390000,
                VoucherId = voucher ? 1 : null, VoucherCode = voucher ? "PEND20" : null, RequestVoucherCode = voucher ? "PEND20" : null, RequestTotalAmount = voucher ? 312000 : 390000,
                BookingDetails = [new BookingDetail { CourtId = 1, TimeSlotId = 1, Date = CourtUsageReader.LocalNow.Date.AddDays(5), Price = 390000 }] });
            await context.SaveChangesAsync();
        }
    }
    private sealed class Usage(AppDbContext context, PendingBookingPolicy policy) : CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance, policy)
    {
        protected override Task<CourtUsageResult> ReadExternalAsync(int courtId, DateTime from, DateTime? until) => Task.FromResult(new CourtUsageResult(true, []));
    }
    [Fact]
    public void DeadlineUsesCreationOrFirstSlotAndValidatesConfiguration()
    {
        var clock = new Clock(); var policy = new PendingBookingPolicy(clock, new()); var created = clock.Now.UtcDateTime;
        Assert.Equal(created.AddMinutes(15), policy.Deadline(created, created.AddHours(8)));
        Assert.Equal(created.AddMinutes(3), policy.Deadline(created, created.AddHours(7).AddMinutes(3)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BookingHoldOptions(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BookingHoldOptions(121));
    }
    [Fact]
    public async Task AvailabilityIgnoresExpiredHoldBeforeWorkerAndNewScopeSweepsAfterRestart()
    {
        var fixture = new Fixture(); await fixture.SeedAsync();
        await using var context = fixture.Context(); var reader = new Usage(context, fixture.Policy); var from = CourtUsageReader.LocalNow.Date.AddDays(5);
        Assert.Single((await reader.ReadAsync(1, from, from.AddDays(1))).Reservations);
        fixture.Clock.Now = fixture.Clock.Now.AddMinutes(15);
        Assert.Empty((await reader.ReadAsync(1, from, from.AddDays(1))).Reservations);
        await using var restarted = fixture.Context(); Assert.Equal(1, await fixture.Service(restarted).SweepAsync());
        Assert.Equal(0, await fixture.Service(restarted).SweepAsync());
        Assert.Equal(BookingStatus.Cancelled, (await restarted.Bookings.FindAsync(1))!.Status);
        Assert.Equal("HOLD_EXPIRED", (await restarted.Bookings.FindAsync(1))!.CancellationReason);
    }
    [Fact]
    public async Task EditValidatesOwnerRevisionAndConfirmedTotal()
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context(); var service = fixture.Service(context);
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => service.QuoteAsync(2, 1, null))).StatusCode);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.ChangeVoucherAsync(1, 1, null, 5, 390000))).StatusCode);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.ChangeVoucherAsync(1, 1, null, 0, 1))).StatusCode);
        Assert.Equal(0, (await context.Bookings.FindAsync(1))!.PriceRevision);
    }
    [Fact]
    public void VoucherRequestValidationUsesConstructorMetadataAndInvariantMoneyLimits()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new("vi-VN");
            var parameter = typeof(SportHub.API.Controllers.ChangePendingVoucherRequest).GetConstructors().Single().GetParameters().Single(item => item.Name == "ExpectedTotal");
            var range = Assert.Single(parameter.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.RangeAttribute), false).Cast<System.ComponentModel.DataAnnotations.RangeAttribute>());
            Assert.True(range.IsValid(390000m)); Assert.False(range.IsValid(-1m));
            Assert.Empty(typeof(SportHub.API.Controllers.PendingVoucherRequest).GetProperty("VoucherCode")!.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.ValidationAttribute), false));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
    }
}
