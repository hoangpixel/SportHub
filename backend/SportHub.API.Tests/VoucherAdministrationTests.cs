using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class VoucherAdministrationTests
{
    private static AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static VoucherWriteRequest Request() => new(" admin20 ", "PERCENT", 20, 100000, CourtUsageReader.LocalNow.AddDays(10), 10);
    [Fact]
    public async Task NormalizesCreatesEditsDisablesAndPreservesBookedSnapshotAndUsage()
    {
        await using var context = Context(); var service = new VoucherAdminService(context);
        var voucher = await service.SaveAsync(null, Request()); Assert.Equal("ADMIN20", voucher.Code);
        Assert.Equal(312000, (await BookingVoucherPricing.QuoteAsync(context, 390000, "admin20")).TotalAmount);
        context.Bookings.Add(new Booking { Id = 1, UserId = 1, VoucherId = voucher.Id, VoucherCode = "ADMIN20", Subtotal = 390000, Discount = 78000, TotalAmount = 312000 });
        context.VoucherUsages.Add(new VoucherUsage { Id = 1, BookingId = 1, UserId = 1, VoucherId = voucher.Id });
        await context.SaveChangesAsync();
        await service.SaveAsync(voucher.Id, Request() with { Code = "RENAMED", DiscountValue = 50 });
        var booking = (await context.Bookings.FindAsync(1))!; Assert.Equal("ADMIN20", booking.VoucherCode); Assert.Equal(312000, booking.TotalAmount);
        Assert.False((await service.SetActiveAsync(voucher.Id, false)).IsActive);
        Assert.Equal(422, (await Assert.ThrowsAsync<BookingRequestException>(() => BookingVoucherPricing.QuoteAsync(context, 390000, "RENAMED"))).StatusCode);
        Assert.Single((await service.UsagesAsync(voucher.Id, 0, 20)).Items);
        await service.SetActiveAsync(voucher.Id, true); Assert.Equal(195000, (await BookingVoucherPricing.QuoteAsync(context, 390000, "RENAMED")).TotalAmount);
    }
    [Theory]
    [InlineData("", "PERCENT", 20, 0, 10)]
    [InlineData("BAD CODE", "PERCENT", 20, 0, 10)]
    [InlineData("VALID", "BAD", 20, 0, 10)]
    [InlineData("VALID", "PERCENT", 101, 0, 10)]
    [InlineData("VALID", "PERCENT", 0, 0, 10)]
    [InlineData("VALID", "FIXED_AMOUNT", 20, -1, 10)]
    [InlineData("VALID", "PERCENT", 20, 0, -1)]
    public async Task RejectsInvalidAdministrationData(string code, string type, int discount, int minimum, int quota)
    {
        await using var context = Context();
        await Assert.ThrowsAsync<BookingRequestException>(() => new VoucherAdminService(context).SaveAsync(null, new(code, type, discount, minimum, CourtUsageReader.LocalNow.AddDays(2), quota)));
    }
    [Fact]
    public async Task RejectsExpiredDuplicateAndQuotaBelowConsumed()
    {
        await using var context = Context(); var service = new VoucherAdminService(context); var voucher = await service.SaveAsync(null, Request());
        await Assert.ThrowsAsync<BookingRequestException>(() => service.SaveAsync(null, Request()));
        context.ChangeTracker.Clear();
        await Assert.ThrowsAsync<BookingRequestException>(() => service.SaveAsync(voucher.Id, Request() with { ExpiryDate = CourtUsageReader.LocalNow.AddDays(-1) }));
        context.VoucherUsages.Add(new VoucherUsage { Id = 1, BookingId = 1, UserId = 1, VoucherId = voucher.Id }); await context.SaveChangesAsync();
        await Assert.ThrowsAsync<BookingRequestException>(() => service.SaveAsync(voucher.Id, Request() with { UsageLimit = 0 }));
        Assert.Equal(10, (await context.Vouchers.FindAsync(voucher.Id))!.UsageLimit);
    }
}
