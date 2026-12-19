using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using System.Text.Json;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class VoucherAdministrationTests
{
    private static AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private static VoucherWriteRequest Request() => new(" admin20 ", "PERCENT", 20, 100000, CourtUsageReader.LocalNow.AddDays(10), 10);
    [Theory]
    [InlineData("ADMIN", true)]
    [InlineData("ROLE_ADMIN", true)]
    [InlineData("admin", true)]
    [InlineData("OWNER", false)]
    [InlineData(null, false)]
    public async Task UsageNamesDependOnViewerRoleAndPreserveMissingCustomers(string? role, bool receivesNames)
    {
        await using var context = Context();
        const string fullName = "Nguyễn Khách Hàng";
        context.Users.AddRange(
            new User { Id = 1, Username = "named_customer", Profile = new UserProfile { UserId = 1, FullName = fullName } },
            new User { Id = 2, Username = "blank_customer", Profile = new UserProfile { UserId = 2, FullName = "   " } },
            new User { Id = 3, Username = "no_profile" });
        context.Vouchers.Add(new Voucher { Id = 1, Code = "HISTORY", DiscountType = DiscountType.Percent });
        for (var index = 1; index <= 4; index++)
        {
            var customerId = index == 4 ? 404 : index;
            var booking = new Booking { Id = index, UserId = customerId, BookingCode = "SH" + index, Discount = 30000 };
            context.Bookings.Add(booking);
            context.VoucherUsages.Add(new VoucherUsage { Id = index, VoucherId = 1, UserId = customerId, Booking = booking });
        }
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        var claims = new List<Claim> { new("permission", Permissions.ViewVouchers) };
        if (role != null) claims.Add(new Claim(ClaimTypes.Role, role));
        var viewer = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPermissionPolicies();
        await using var provider = services.BuildServiceProvider();
        var policy = Assert.Single(typeof(AdminVouchersController).GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>()).Policy;
        Assert.Equal(Permissions.ViewVouchers, policy);
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        Assert.True((await authorization.AuthorizeAsync(viewer, null, policy!)).Succeeded);
        var withoutPermission = new ClaimsPrincipal(new ClaimsIdentity(
            role == null ? [] : new[] { new Claim(ClaimTypes.Role, role) }, "test"));
        Assert.False((await authorization.AuthorizeAsync(withoutPermission, null, policy!)).Succeeded);

        var controller = new AdminVouchersController(new VoucherAdminService(context))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = viewer } }
        };
        var result = Assert.IsType<ObjectResult>(await controller.Usages(1));
        Assert.Equal(200, result.StatusCode);
        var history = Assert.IsType<ResultPage<VoucherUsageReceipt>>(result.Value);
        Assert.Equal(4, history.Total);
        Assert.Equal(new int?[] { 404, 3, 2, 1 }, history.Items.Select(item => item.UserId));
        Assert.Equal(receivesNames ? fullName : null, history.Items.Single(item => item.UserId == 1).DisplayName);
        Assert.All(history.Items.Where(item => item.UserId != 1), item => Assert.True(string.IsNullOrWhiteSpace(item.DisplayName)));
        var json = JsonSerializer.SerializeToElement(history, JsonSerializerOptions.Web);
        var name = json.GetProperty("items")[3].GetProperty("displayName");
        Assert.Equal(receivesNames ? fullName : null, name.GetString());
        if (!receivesNames) Assert.All(json.GetProperty("items").EnumerateArray(), item => Assert.Equal(JsonValueKind.Null, item.GetProperty("displayName").ValueKind));

        var pageResult = Assert.IsType<ObjectResult>(await controller.Usages(1, 1, 2));
        var page = Assert.IsType<ResultPage<VoucherUsageReceipt>>(pageResult.Value);
        Assert.Equal(4, page.Total);
        Assert.Equal(1, page.Skip);
        Assert.Equal(2, page.Take);
        Assert.Equal(new int?[] { 3, 2 }, page.Items.Select(item => item.UserId));
    }
    [Fact]
    public async Task SearchTrimsIgnoresCaseAndFiltersBeforePagination()
    {
        await using var context = Context();
        context.Vouchers.Add(new Voucher { Code = "GIAMNGAY30", DiscountType = DiscountType.Percent });
        for (var index = 0; index < 25; index++)
            context.Vouchers.Add(new Voucher { Code = "OTHER_" + index, DiscountType = DiscountType.Percent });
        await context.SaveChangesAsync();
        var service = new VoucherAdminService(context);
        Assert.DoesNotContain((await service.ListAsync(0, 20)).Items, voucher => voucher.Code == "GIAMNGAY30");
        var result = await service.ListAsync(0, 20, "  giam  ");
        Assert.Equal(1, result.Total);
        Assert.Equal("GIAMNGAY30", Assert.Single(result.Items).Code);
        Assert.Empty((await service.ListAsync(20, 20, "giam")).Items);
        Assert.Equal(26, (await service.ListAsync(0, 20, "  ")).Total);
    }
    [Fact]
    public async Task CombinesStatusTypeAndCodeFiltersBeforeCountingAndPaging()
    {
        await using var context = Context();
        var now = CourtUsageReader.LocalNow;
        var vouchers = Enumerable.Range(1, 9).Select(id => new Voucher
        {
            Id = id, Code = "PROMO_" + id, DiscountType = DiscountType.Percent,
            UsageLimit = 5, ExpiryDate = now.AddDays(10)
        }).ToArray();
        vouchers[2].DiscountType = DiscountType.FixedAmount;
        vouchers[3].StartDate = now.AddDays(1);
        vouchers[4].ExpiryDate = now.AddDays(-1);
        vouchers[4].UsageLimit = 0;
        vouchers[5].IsActive = false;
        vouchers[5].ExpiryDate = now.AddDays(-1);
        vouchers[6].UsageLimit = 1;
        vouchers[6].StartDate = now.AddDays(1);
        vouchers[7].UsageLimit = 0;
        vouchers[8].Code = "OTHER";
        context.Vouchers.AddRange(vouchers);
        context.VoucherUsages.Add(new VoucherUsage { VoucherId = 7, BookingId = 1, UserId = 1 });
        await context.SaveChangesAsync();
        var service = new VoucherAdminService(context);

        var first = await service.ListAsync(0, 1, " promo ", " ACTIVE ", " percent ");
        Assert.Equal(2, first.Total);
        Assert.Equal(2, Assert.Single(first.Items).Id);
        var second = await service.ListAsync(1, 1, "promo", "active", "PERCENT");
        Assert.Equal(2, second.Total);
        Assert.Equal(1, Assert.Single(second.Items).Id);
        Assert.Equal(3, Assert.Single((await service.ListAsync(0, 20, status: "active", discountType: "FIXED_AMOUNT")).Items).Id);
        Assert.Equal(4, Assert.Single((await service.ListAsync(0, 20, status: "scheduled")).Items).Id);
        Assert.Equal(5, Assert.Single((await service.ListAsync(0, 20, status: "expired")).Items).Id);
        Assert.Equal(6, Assert.Single((await service.ListAsync(0, 20, status: "stopped")).Items).Id);
        Assert.Equal(new[] { 8, 7 }, (await service.ListAsync(0, 20, status: "exhausted")).Items.Select(item => item.Id));
        Assert.Equal(9, (await service.ListAsync(0, 20, status: "all", discountType: "all")).Total);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.ListAsync(0, 20, status: "invalid"))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.ListAsync(0, 20, discountType: "invalid"))).StatusCode);
    }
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
