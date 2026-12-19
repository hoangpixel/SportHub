using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class AdminPaymentsTests
{
    [Fact]
    public async Task ScopedTotalsAndPagesUsePersistedPaymentsButExcludeTestMoney()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var owner = new User { Id = 1, Username = "owner" };
        var otherOwner = new User { Id = 2, Username = "other" };
        var customer = new User { Id = 3, Username = "customer", Profile = new() };
        var sport = new Sport { Id = 1, Name = "Tennis" };
        var own = new Court { Id = 1, Name = "Own", Sport = sport, Venue = new() { Name = "Own", Owner = owner } };
        var other = new Court { Id = 2, Name = "Other", Sport = sport, Venue = new() { Name = "Other", Owner = otherOwner } };
        db.Courts.AddRange(own, other);

        Payment AddPayment(int id, int[] courtIds, bool isMock = false, bool isDemo = false)
        {
            var booking = new Booking { User = customer, BookingCode = "BOOK-" + id,
                BookingDetails = courtIds.Select(courtId => new BookingDetail { CourtId = courtId, TimeSlotId = 1 }).ToList() };
            var payment = new Payment { Id = id, Booking = booking, Amount = 100, ReceivedAmount = 125,
                Status = PaymentStatus.Success, IsMock = isMock, IsDemo = isDemo };
            db.Payments.Add(payment);
            return payment;
        }

        var actual = AddPayment(1, [own.Id]);
        var mock = AddPayment(2, [own.Id], isMock: true);
        AddPayment(3, [own.Id], isDemo: true);
        AddPayment(4, [other.Id]);
        AddPayment(5, [own.Id, other.Id]);
        AddPayment(6, []);
        db.BookingRefunds.AddRange(
            new BookingRefund { Booking = actual.Booking, Payment = actual, Amount = 50 },
            new BookingRefund { Booking = mock.Booking, Payment = mock, Amount = 100, IsMock = true });
        await db.SaveChangesAsync();

        var controller = Controller(db, "OWNER");
        var first = Json(Assert.IsType<OkObjectResult>(await controller.List(size: 1)));
        Assert.Equal(3, first.GetProperty("TotalItems").GetInt32());
        Assert.Equal(125m, first.GetProperty("TotalReceived").GetDecimal());
        Assert.Equal(50m, first.GetProperty("RefundTotal").GetDecimal());
        Assert.Equal(1, first.GetProperty("SuccessfulCount").GetInt32());
        Assert.Equal(1, Assert.Single(first.GetProperty("Methods").EnumerateArray()).GetProperty("Count").GetInt32());
        Assert.True(Assert.Single(first.GetProperty("Items").EnumerateArray()).GetProperty("IsDemo").GetBoolean());

        var last = Json(Assert.IsType<OkObjectResult>(await controller.List(page: 3, size: 1)));
        var transaction = Assert.Single(last.GetProperty("Items").EnumerateArray());
        Assert.Equal("BOOK-1", transaction.GetProperty("BookingCode").GetString());
        Assert.Equal("customer", transaction.GetProperty("CustomerName").GetString());

        var admin = Json(Assert.IsType<OkObjectResult>(await Controller(db, "ADMIN").List()));
        Assert.Equal(6, admin.GetProperty("TotalItems").GetInt32());
        Assert.Equal(500m, admin.GetProperty("TotalReceived").GetDecimal());
    }

    [Fact]
    public async Task RefundTotalIncludesCompletedManualRefundsOncePerBooking()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        Booking AddBooking(string refundStatus, decimal refundAmount, params Payment[] payments)
        {
            var booking = new Booking { RefundStatus = refundStatus, RefundAmount = refundAmount, Payments = payments };
            db.Bookings.Add(booking);
            return booking;
        }

        var refundedPayment = new Payment { Status = PaymentStatus.Success, Amount = 2000 };
        var refunded = AddBooking("REFUNDED", 2000, refundedPayment,
            new Payment { Status = PaymentStatus.Failed, Amount = 2000 });
        AddBooking("REFUND_PENDING", 4000, new Payment { Status = PaymentStatus.Success, Amount = 4000 });
        AddBooking("REFUNDED", 8000, new Payment { Status = PaymentStatus.Success, Amount = 8000, IsDemo = true });
        AddBooking("REFUNDED", 1000, new Payment { Status = PaymentStatus.Failed, ReceivedAmount = 1000 });
        var historicalPayment = new Payment { Status = PaymentStatus.Success, Amount = 200 };
        var historical = AddBooking("NONE", 0, historicalPayment);
        db.BookingRefunds.AddRange(
            new BookingRefund { Booking = refunded, Payment = refundedPayment, Amount = 2000, Reference = "duplicate", RequestId = "duplicate" },
            new BookingRefund { Booking = historical, Payment = historicalPayment, Amount = 200, Reference = "historical", RequestId = "historical" });
        await db.SaveChangesAsync();

        var result = Json(Assert.IsType<OkObjectResult>(await Controller(db, "ADMIN").List(size: 1)));
        Assert.Equal(3200m, result.GetProperty("RefundTotal").GetDecimal());
    }

    [Fact]
    public async Task ListingRequiresExistingPaymentPolicyAndAValidManagementRole()
    {
        var policy = Assert.Single(typeof(AdminPaymentsController).GetCustomAttributes(typeof(AuthorizeAttribute), false));
        Assert.Equal(Permissions.ViewPayments, Assert.IsType<AuthorizeAttribute>(policy).Policy);
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        Assert.IsType<ForbidResult>(await Controller(db, "CUSTOMER").List());
        Assert.IsType<BadRequestObjectResult>(await Controller(db, "ADMIN").List(page: int.MaxValue));
    }

    private static JsonElement Json(OkObjectResult result) => JsonSerializer.SerializeToElement(result.Value);

    private static AdminPaymentsController Controller(AppDbContext db, string role) => new(db)
    {
        ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.Role, role)], "Test"))
            }
        }
    };
}
