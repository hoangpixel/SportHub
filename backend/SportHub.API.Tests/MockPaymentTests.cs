using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class MockPaymentTests
{
    private sealed class Fixture : IAsyncDisposable
    {
        private readonly string database = Guid.NewGuid().ToString();
        public AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(database).Options);
        public MockPaymentService Service(AppDbContext context, bool enabled = true) => new(context, new(enabled));
        public async Task SeedAsync(bool voucher = true, decimal total = 312000, int quota = 10)
        {
            await using var context = Context();
            context.Users.AddRange(new User { Id = 1, Username = "first" }, new User { Id = 2, Username = "second" });
            context.TimeSlots.Add(new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) });
            context.Vouchers.Add(new Voucher { Id = 1, Code = "PAYTEST", DiscountValue = 20, UsageLimit = quota, ExpiryDate = CourtUsageReader.LocalNow.AddDays(1) });
            for (var bookingId = 1; bookingId <= 2; bookingId++)
                context.Bookings.Add(new Booking
                {
                    Id = bookingId, UserId = bookingId, BookingCode = "TEST" + bookingId,
                    CreatedAtUtc = DateTime.UtcNow, HoldExpiresAtUtc = DateTime.UtcNow.AddMinutes(15), DeadlineSource = "CREATED",
                    BookingDate = CourtUsageReader.LocalNow.Date.AddDays(5), Status = BookingStatus.Pending,
                    Subtotal = 390000, Discount = 390000 - total, TotalAmount = total,
                    VoucherId = voucher ? 1 : null, VoucherCode = voucher ? "PAYTEST" : null,
                    BookingDetails = new List<BookingDetail> { new() { TimeSlotId = 1, CourtId = 1, Date = CourtUsageReader.LocalNow.Date.AddDays(5), Price = 390000 } }
                });
            await context.SaveChangesAsync();
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(true, 312000)]
    [InlineData(false, 390000)]
    [InlineData(true, 0)]
    public async Task SuccessUsesSnapshotAndRecordsUsageOnlyAtSuccess(bool voucher, decimal total)
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(voucher, total);
        await using var context = fixture.Context(); var service = fixture.Service(context);
        var pending = await service.StartAsync(1, 1, Guid.NewGuid());
        Assert.Equal("PENDING", pending.Payment!.Status);
        Assert.Equal(total, pending.Payment.Amount);
        Assert.Empty(await context.VoucherUsages.ToListAsync());
        var receipt = await service.CompleteAsync(1, 1, pending.Payment.Id, "SUCCESS");
        Assert.Equal("CONFIRMED", receipt.BookingStatus); Assert.Equal("SUCCESS", receipt.Payment!.Status);
        Assert.Equal(total, receipt.TotalAmount); Assert.NotNull(receipt.Payment.PaidAt);
        Assert.Equal(DateTimeKind.Utc, receipt.Payment.PaidAt.Value.Kind);
        Assert.Equal(0, receipt.Payment.PaidAt.Value.Ticks % 10);
        Assert.Equal(voucher ? 1 : 0, await context.VoucherUsages.CountAsync());
    }

    [Fact]
    public async Task PendingSnapshotSurvivesVoucherExpiryAndPriceChanges()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync();
        await using var context = fixture.Context(); var service = fixture.Service(context);
        var pending = await service.StartAsync(1, 1, Guid.NewGuid());
        var voucher = await context.Vouchers.SingleAsync(); voucher.ExpiryDate = CourtUsageReader.LocalNow.AddDays(-1);
        voucher.DiscountValue = 1; voucher.MinAmount = 9999999; await context.SaveChangesAsync();
        var receipt = await service.CompleteAsync(1, 1, pending.Payment!.Id, "SUCCESS");
        Assert.Equal(312000, receipt.Payment!.Amount); Assert.Equal(78000, receipt.Discount);
        Assert.Single(await context.VoucherUsages.ToListAsync());
    }

    [Fact]
    public async Task FailureRetryAndLateFailureNeverDowngradeSuccess()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync();
        await using var context = fixture.Context(); var service = fixture.Service(context); var key = Guid.NewGuid();
        var first = await service.StartAsync(1, 1, key);
        Assert.Equal(first.Payment!.Id, (await service.StartAsync(1, 1, key)).Payment!.Id);
        var failed = await service.CompleteAsync(1, 1, first.Payment.Id, "FAILED");
        Assert.Equal("PENDING", failed.BookingStatus); Assert.Equal("FAILED", failed.Payment!.Status);
        Assert.Empty(await context.VoucherUsages.ToListAsync());
        Assert.Equal("FAILED", (await service.StartAsync(1, 1, key)).Payment!.Status);
        Assert.Equal("FAILED", (await service.CompleteAsync(1, 1, first.Payment.Id, "SUCCESS")).Payment!.Status);
        var retry = await service.StartAsync(1, 1, Guid.NewGuid());
        Assert.NotEqual(first.Payment.Id, retry.Payment!.Id);
        var done = await service.CompleteAsync(1, 1, retry.Payment.Id, "SUCCESS");
        Assert.Equal(done.Payment!.Id, (await service.CompleteAsync(1, 1, first.Payment.Id, "FAILED")).Payment!.Id);
        Assert.Equal("SUCCESS", (await service.CompleteAsync(1, 1, retry.Payment.Id, "FAILED")).Payment!.Status);
        Assert.Single(await context.Payments.Where(payment => payment.Status == PaymentStatus.Success).ToListAsync());
        Assert.Single(await context.VoucherUsages.ToListAsync());
    }

    [Fact]
    public async Task ConcurrentSameBookingCompletesOnce()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync();
        await using var setup = fixture.Context(); var pending = await fixture.Service(setup).StartAsync(1, 1, Guid.NewGuid());
        async Task<BookingPaymentReceipt> Finish()
        {
            await using var context = fixture.Context(); return await fixture.Service(context).CompleteAsync(1, 1, pending.Payment!.Id, "SUCCESS");
        }
        var receipts = await Task.WhenAll(Finish(), Finish());
        Assert.All(receipts, receipt => Assert.Equal("SUCCESS", receipt.Payment!.Status));
        await using var check = fixture.Context();
        Assert.Single(await check.Payments.Where(payment => payment.Status == PaymentStatus.Success).ToListAsync());
        Assert.Single(await check.VoucherUsages.ToListAsync());
    }

    [Fact]
    public async Task ConcurrentBookingsCompeteForLastQuotaWithoutPartialSuccess()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(quota: 1);
        await using var setup = fixture.Context();
        var first = await fixture.Service(setup).StartAsync(1, 1, Guid.NewGuid());
        var second = await fixture.Service(setup).StartAsync(2, 2, Guid.NewGuid());
        async Task<int> Finish(int userId, int paymentId)
        {
            await using var context = fixture.Context();
            try { await fixture.Service(context).CompleteAsync(userId, userId, paymentId, "SUCCESS"); return 200; }
            catch (BookingRequestException exception) { return exception.StatusCode; }
        }
        var results = await Task.WhenAll(Finish(1, first.Payment!.Id), Finish(2, second.Payment!.Id));
        Assert.Equal(new[] { 200, 409 }, results.Order());
        await using var check = fixture.Context();
        Assert.Equal(1, await check.Payments.CountAsync(payment => payment.Status == PaymentStatus.Success));
        Assert.Equal(1, await check.Payments.CountAsync(payment => payment.Status == PaymentStatus.Pending));
        Assert.Equal(1, await check.Bookings.CountAsync(booking => booking.Status == BookingStatus.Confirmed));
        Assert.Single(await check.VoucherUsages.ToListAsync());
    }

    [Theory]
    [InlineData(BookingStatus.Cancelled)]
    [InlineData(BookingStatus.Rejected)]
    [InlineData(BookingStatus.Completed)]
    [InlineData(BookingStatus.Confirmed)]
    public async Task InvalidBookingStateCannotStartOrComplete(BookingStatus status)
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync();
        await using var context = fixture.Context(); var service = fixture.Service(context);
        var pending = await service.StartAsync(1, 1, Guid.NewGuid());
        (await context.Bookings.FindAsync(1))!.Status = status; await context.SaveChangesAsync();
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.StartAsync(1, 1, Guid.NewGuid()))).StatusCode);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CompleteAsync(1, 1, pending.Payment!.Id, "SUCCESS"))).StatusCode);
        Assert.Empty(await context.VoucherUsages.ToListAsync());
    }

    [Fact]
    public async Task OwnerIsRequiredForReadStartAndComplete()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync();
        await using var context = fixture.Context(); var service = fixture.Service(context);
        var pending = await service.StartAsync(1, 1, Guid.NewGuid());
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => service.GetAsync(2, 1))).StatusCode);
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => service.StartAsync(2, 1, Guid.NewGuid()))).StatusCode);
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CompleteAsync(2, 1, pending.Payment!.Id, "SUCCESS"))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<BookingRequestException>(() => service.GetAsync(1, 999))).StatusCode);
    }

    [Fact]
    public async Task DisabledMockCannotCreateOrSetResultsButCanRead()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync();
        await using var context = fixture.Context(); var service = fixture.Service(context, false);
        Assert.False((await service.GetAsync(1, 1)).MockEnabled);
        Assert.Equal(404, (await Assert.ThrowsAsync<BookingRequestException>(() => service.StartAsync(1, 1, Guid.NewGuid()))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CompleteAsync(1, 1, 1, "SUCCESS"))).StatusCode);
        Assert.Empty(await context.Payments.ToListAsync());
    }

    [Fact]
    public async Task RejectsEmptyKeysUnknownResultsAndRealPayments()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync();
        await using var context = fixture.Context(); var service = fixture.Service(context);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.StartAsync(1, 1, Guid.Empty))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CompleteAsync(1, 1, 1, "PAID"))).StatusCode);
        context.Payments.Add(new Payment { BookingId = 1, Amount = 312000, IsMock = false }); await context.SaveChangesAsync();
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CompleteAsync(1, 1, context.Payments.Single().Id, "SUCCESS"))).StatusCode);
    }

    [Fact]
    public async Task PastSlotRejectsNewAttempt()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync();
        await using var context = fixture.Context();
        (await context.BookingDetails.FirstAsync()).Date = CourtUsageReader.LocalNow.Date.AddDays(-1); await context.SaveChangesAsync();
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Service(context).StartAsync(1, 1, Guid.NewGuid()))).StatusCode);
    }

    [Fact]
    public async Task ControllerUsesBookingPermissionAndMapsOwnershipFailure()
    {
        var authorize = Assert.Single(typeof(BookingPaymentController).GetCustomAttributes(typeof(AuthorizeAttribute), false).Cast<AuthorizeAttribute>());
        Assert.Equal(Permissions.CreateBooking, authorize.Policy);
        await using var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context();
        var controller = new BookingPaymentController(fixture.Service(context))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "2") }, "test")) } }
        };
        Assert.Equal(403, Assert.IsType<ObjectResult>(await controller.Get(1)).StatusCode);
    }
}

