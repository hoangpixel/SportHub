using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class BookingCancellationTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2030, 1, 2, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class Fixture
    {
        private readonly string database = Guid.NewGuid().ToString();
        public Clock Clock { get; } = new();
        public AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(database).Options);
        public BookingCancellationService Service(AppDbContext context, bool enabled = true) => new(context, new(context), new(enabled), Clock);
        public async Task SeedAsync(decimal paidAmount = 312000)
        {
            await using var context = Context();
            context.Users.Add(new User { Id = 1, Username = "refund-test" });
            context.Venues.Add(new Venue { Id = 1, OwnerId = 1, Name = "Refund venue", Address = "Demo" });
            context.Courts.Add(new Court { Id = 1, VenueId = 1, Name = "Refund court" });
            context.TimeSlots.Add(new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) });
            context.Vouchers.Add(new Voucher { Id = 1, Code = "REFUND20" });
            context.Bookings.Add(new Booking { Id = 1, UserId = 1, BookingDate = new(2030, 1, 2), Status = BookingStatus.Confirmed,
                Subtotal = 390000, Discount = 390000 - paidAmount, TotalAmount = paidAmount, VoucherId = 1, VoucherCode = "REFUND20",
                BookingDetails = [new BookingDetail { Id = 1, CourtId = 1, TimeSlotId = 1, Date = new(2030, 1, 2), Price = 390000 }] });
            context.Payments.Add(new Payment { Id = 1, BookingId = 1, Amount = paidAmount, Status = PaymentStatus.Success,
                PaidAt = Clock.Now.UtcDateTime, IsMock = true });
            context.VoucherUsages.Add(new VoucherUsage { Id = 1, BookingId = 1, VoucherId = 1, UserId = 1 });
            await context.SaveChangesAsync();
        }
    }
    [Fact]
    public async Task RefundPreservesPaymentSnapshotsAndVoucherConsumptionAndReplays()
    {
        var fixture = new Fixture(); await fixture.SeedAsync();
        await using var context = fixture.Context(); var service = fixture.Service(context);
        var quote = await service.QuoteAsync(1, 1);
        var requestId = Guid.NewGuid();
        var saved = await service.CancelAsync(1, 1, requestId, quote.RefundAmount, quote.PolicyVersion);
        Assert.Equal(saved.Id, (await service.CancelAsync(1, 1, requestId, quote.RefundAmount, quote.PolicyVersion)).Id);
        Assert.Equal(312000, saved.Amount); Assert.True(saved.IsMock);
        Assert.Equal(PaymentStatus.Success, (await context.Payments.FindAsync(1))!.Status);
        Assert.Equal(312000, (await context.Payments.FindAsync(1))!.Amount);
        Assert.Equal(BookingStatus.Cancelled, (await context.Bookings.FindAsync(1))!.Status);
        Assert.Single(await context.BookingRefunds.ToListAsync()); Assert.Single(await context.VoucherUsages.ToListAsync());
        Assert.Equal(390000, (await context.BookingDetails.FindAsync(1))!.Price);
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CancelAsync(2, 1, requestId, 312000, quote.PolicyVersion))).StatusCode);
    }
    [Fact]
    public async Task StaleQuoteRequiresNewExplicitConfirmation()
    {
        var fixture = new Fixture(); await fixture.SeedAsync();
        await using var context = fixture.Context(); var service = fixture.Service(context); var quote = await service.QuoteAsync(1, 1);
        fixture.Clock.Now = fixture.Clock.Now.AddMinutes(15).AddSeconds(1);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CancelAsync(1, 1, Guid.NewGuid(), quote.RefundAmount, quote.PolicyVersion))).StatusCode);
        Assert.Empty(await context.BookingRefunds.ToListAsync());
        quote = await service.QuoteAsync(1, 1);
        Assert.Equal(90, quote.Percentage);
        Assert.Equal(280800, (await service.CancelAsync(1, 1, Guid.NewGuid(), quote.RefundAmount, quote.PolicyVersion)).Amount);
    }
    [Fact]
    public async Task ConcurrentRequestsPersistOneRefund()
    {
        var fixture = new Fixture(); await fixture.SeedAsync();
        async Task<BookingRefundReceipt> Cancel() { await using var context = fixture.Context(); return await fixture.Service(context).CancelAsync(1, 1, Guid.NewGuid(), 312000, BookingRefundPolicy.Version); }
        var results = await Task.WhenAll(Cancel(), Cancel()); Assert.Equal(results[0].Id, results[1].Id);
        await using var check = fixture.Context(); Assert.Single(await check.BookingRefunds.ToListAsync());
    }
    [Theory]
    [InlineData(BookingStatus.Pending)]
    [InlineData(BookingStatus.Completed)]
    [InlineData(BookingStatus.Cancelled)]
    [InlineData(BookingStatus.Rejected)]
    public async Task RejectsIneligibleStates(BookingStatus status)
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context();
        (await context.Bookings.FindAsync(1))!.Status = status; await context.SaveChangesAsync();
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Service(context).QuoteAsync(1, 1))).StatusCode);
    }
    [Fact]
    public async Task RejectsInUseAndDisabledMockAndUnknownPaymentTime()
    {
        var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context();
        Assert.False((await fixture.Service(context, false).QuoteAsync(1, 1)).MockEnabled);
        await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Service(context, false).CancelAsync(1, 1, Guid.NewGuid(), 312000, BookingRefundPolicy.Version));
        var payment = (await context.Payments.FindAsync(1))!; payment.PaidAt = null; await context.SaveChangesAsync();
        await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Service(context).QuoteAsync(1, 1));
        payment.PaidAt = fixture.Clock.Now.UtcDateTime;
        context.CourtUseSessions.Add(new CourtUseSession { CourtId = 1, BookingDetailId = 1, StartedAt = fixture.Clock.Now.UtcDateTime });
        await context.SaveChangesAsync();
        await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Service(context).QuoteAsync(1, 1));
        Assert.Empty(await context.BookingRefunds.ToListAsync());
    }
    [Fact]
    public async Task ZeroPaidAmountStillRecordsOneRefund()
    {
        var fixture = new Fixture(); await fixture.SeedAsync(0); await using var context = fixture.Context();
        var result = await fixture.Service(context).CancelAsync(1, 1, Guid.NewGuid(), 0, BookingRefundPolicy.Version);
        Assert.Equal(0, result.Amount); Assert.Single(await context.BookingRefunds.ToListAsync()); Assert.Single(await context.VoucherUsages.ToListAsync());
    }
}
