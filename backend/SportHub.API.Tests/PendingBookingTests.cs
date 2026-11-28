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
        public MockPaymentService Pay(AppDbContext context) => new(context, new(true), Policy);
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
    [Theory]
    [InlineData("NONE")]
    [InlineData("PENDING")]
    [InlineData("FAILED")]
    public async Task VenueCannotConfirmAnUnpaidPrivateBooking(string paymentState)
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context();
        var pay = fixture.Pay(context);
        var deadline = (await context.Bookings.FindAsync(1))!.HoldExpiresAtUtc;
        if (paymentState != "NONE")
        {
            var attempt = await pay.StartAsync(1, 1, Guid.NewGuid());
            if (paymentState == "FAILED") await pay.CompleteAsync(1, 1, attempt.Payment!.Id, "FAILED");
        }
        var store = new CourtBookingStore(context, fixture.Policy);
        var error = await Assert.ThrowsAsync<BookingRequestException>(() => store.TransitionAsync(1, "CONFIRMED"));
        Assert.Equal(409, error.StatusCode);
        Assert.Equal(BookingStatus.Pending, (await context.Bookings.FindAsync(1))!.Status);
        Assert.Equal(deadline, (await context.Bookings.FindAsync(1))!.HoldExpiresAtUtc);
        Assert.Empty(await context.VoucherUsages.ToListAsync());
        var payable = await pay.StartAsync(1, 1, Guid.NewGuid());
        await pay.CompleteAsync(1, 1, payable.Payment!.Id, "SUCCESS");
        Assert.Equal(BookingStatus.Confirmed, (await context.Bookings.FindAsync(1))!.Status);
        Assert.Single(await context.VoucherUsages.ToListAsync());
    }
    [Fact]
    public async Task VenueCanStillRejectPendingAndInvalidateItsAttempt()
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context();
        var pay = fixture.Pay(context); var attempt = await pay.StartAsync(1, 1, Guid.NewGuid());
        Assert.True(await new CourtBookingStore(context, fixture.Policy).TransitionAsync(1, "REJECTED"));
        Assert.Equal(BookingStatus.Rejected, (await context.Bookings.FindAsync(1))!.Status);
        Assert.Equal(PaymentStatus.Failed, (await context.Payments.FindAsync(attempt.Payment!.Id))!.Status);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => pay.CompleteAsync(1, 1, attempt.Payment.Id, "SUCCESS"))).StatusCode);
        Assert.Empty(await context.VoucherUsages.ToListAsync());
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
    public async Task SuccessSurvivesExpiryWorkerAndCancellation()
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context(); var pay = fixture.Pay(context);
        var attempt = await pay.StartAsync(1, 1, Guid.NewGuid()); await pay.CompleteAsync(1, 1, attempt.Payment!.Id, "SUCCESS");
        fixture.Clock.Now = fixture.Clock.Now.AddMinutes(16); Assert.Equal(0, await fixture.Service(context).SweepAsync());
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Service(context).CancelAsync(1, 1))).StatusCode);
        Assert.Equal(BookingStatus.Confirmed, (await context.Bookings.FindAsync(1))!.Status); Assert.Single(await context.VoucherUsages.ToListAsync());
    }
    [Fact]
    public async Task CancelAllowsPendingAttemptAndRepeatsWithoutLosingHistory()
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context();
        var attempt = await fixture.Pay(context).StartAsync(1, 1, Guid.NewGuid());
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Service(context).CancelAsync(2, 1))).StatusCode);
        var first = await fixture.Service(context).CancelAsync(1, 1); var repeated = await fixture.Service(context).CancelAsync(1, 1);
        Assert.Equal(first, repeated); Assert.Equal("CANCELLED", first.Status);
        var saved = await context.Payments.SingleAsync(); Assert.Equal(attempt.Payment!.Id, saved.Id); Assert.Equal(PaymentStatus.Failed, saved.Status); Assert.Equal("CUSTOMER_CANCELLED", saved.InvalidationReason);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Pay(context).CompleteAsync(1, 1, saved.Id, "SUCCESS"))).StatusCode);
    }
    [Fact]
    public async Task ExpiryRejectsPaymentAtResultTimeAndDoesNotConsumeVoucher()
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context(); var attempt = await fixture.Pay(context).StartAsync(1, 1, Guid.NewGuid());
        fixture.Clock.Now = fixture.Clock.Now.AddMinutes(15);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Pay(context).CompleteAsync(1, 1, attempt.Payment!.Id, "SUCCESS"))).StatusCode);
        Assert.Empty(await context.VoucherUsages.ToListAsync()); await fixture.Service(context).SweepAsync();
        Assert.Equal("HOLD_EXPIRED", (await context.Payments.SingleAsync()).InvalidationReason);
    }
    [Fact]
    public async Task FailureRetryAndVoucherEditNeverExtendDeadline()
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context(); var pay = fixture.Pay(context); var deadline = (await context.Bookings.FindAsync(1))!.HoldExpiresAtUtc;
        var key = Guid.NewGuid(); var attempt = await pay.StartAsync(1, 1, key); fixture.Clock.Now = fixture.Clock.Now.AddMinutes(2);
        await pay.CompleteAsync(1, 1, attempt.Payment!.Id, "FAILED"); Assert.Equal(attempt.Payment.Id, (await pay.StartAsync(1, 1, key)).Payment!.Id);
        await pay.StartAsync(1, 1, Guid.NewGuid()); fixture.Clock.Now = fixture.Clock.Now.AddMinutes(2);
        var quote = await fixture.Service(context).QuoteAsync(1, 1, null); await fixture.Service(context).ChangeVoucherAsync(1, 1, null, quote.PriceRevision, quote.TotalAmount);
        Assert.Equal(deadline, (await context.Bookings.FindAsync(1))!.HoldExpiresAtUtc);
    }
    [Fact]
    public async Task EqualTotalVoucherChangeInvalidatesOldAttemptAndOldStartKey()
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context(); var pay = fixture.Pay(context); var key = Guid.NewGuid();
        var old = await pay.StartAsync(1, 1, key); var quote = await fixture.Service(context).QuoteAsync(1, 1, "PENDOTHER");
        var updated = await fixture.Service(context).ChangeVoucherAsync(1, 1, "PENDOTHER", quote.PriceRevision, quote.TotalAmount);
        Assert.Equal(312000, updated.TotalAmount); Assert.Equal(1, updated.PriceRevision);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => pay.StartAsync(1, 1, key))).StatusCode);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => pay.CompleteAsync(1, 1, old.Payment!.Id, "SUCCESS"))).StatusCode);
        var fresh = await pay.StartAsync(1, 1, Guid.NewGuid()); var done = await pay.CompleteAsync(1, 1, fresh.Payment!.Id, "SUCCESS");
        Assert.Equal(312000, done.Payment!.Amount); Assert.Equal(1, done.Payment.PriceRevision); Assert.Equal(2, (await context.VoucherUsages.SingleAsync()).VoucherId);
    }
    [Fact]
    public async Task QuotaLossCanRemoveVoucherAndPayOriginalDetailPrices()
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context(); var pay = fixture.Pay(context);
        var attempt = await pay.StartAsync(1, 1, Guid.NewGuid()); (await context.Vouchers.FindAsync(1))!.UsageLimit = 0; await context.SaveChangesAsync();
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => pay.CompleteAsync(1, 1, attempt.Payment!.Id, "SUCCESS"))).StatusCode);
        var quote = await fixture.Service(context).QuoteAsync(1, 1, null); Assert.Equal(390000, quote.Subtotal);
        var updated = await fixture.Service(context).ChangeVoucherAsync(1, 1, null, 0, quote.TotalAmount); Assert.Equal(390000, updated.TotalAmount); Assert.Equal(0, updated.Discount);
        var replay = await fixture.Service(context).ChangeVoucherAsync(1, 1, null, 0, quote.TotalAmount); Assert.Equal(updated, replay);
        var fresh = await pay.StartAsync(1, 1, Guid.NewGuid()); await pay.CompleteAsync(1, 1, fresh.Payment!.Id, "SUCCESS");
        Assert.Empty(await context.VoucherUsages.ToListAsync()); Assert.Equal(2, await context.Payments.CountAsync());
        var identity = await new CourtBookingStore(context).FindAsync("PENDINGTEST"); Assert.Equal("PEND20", identity!.RequestVoucherCode); Assert.Equal(312000, identity.RequestTotalAmount); Assert.Equal(390000, identity.Receipt.TotalAmount);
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
    public async Task ConcurrentCancelAndSuccessHaveOnlyOneWinner()
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var setup = fixture.Context(); var attempt = await fixture.Pay(setup).StartAsync(1, 1, Guid.NewGuid());
        async Task Cancel() { await using var context = fixture.Context(); try { await fixture.Service(context).CancelAsync(1, 1); } catch (BookingRequestException exception) { Assert.Equal(409, exception.StatusCode); } }
        async Task Pay() { await using var context = fixture.Context(); try { await fixture.Pay(context).CompleteAsync(1, 1, attempt.Payment!.Id, "SUCCESS"); } catch (BookingRequestException exception) { Assert.Equal(409, exception.StatusCode); } }
        await Task.WhenAll(Task.Run(Cancel), Task.Run(Pay)); await using var verify = fixture.Context();
        var booking = (await verify.Bookings.FindAsync(1))!; var success = await verify.Payments.AnyAsync(payment => payment.Status == PaymentStatus.Success);
        Assert.Equal(success ? BookingStatus.Confirmed : BookingStatus.Cancelled, booking.Status);
        Assert.Equal(success ? 1 : 0, await verify.VoucherUsages.CountAsync());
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
