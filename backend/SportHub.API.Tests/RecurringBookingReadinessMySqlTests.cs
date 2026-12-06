using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MySql.Data.MySqlClient;
using PayOS.Models.Webhooks;
using System.Security.Claims;
using System.Text.Json;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using SportHub.API.DTOs;
using SportHub.API.DTOs.Booking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class RecurringBookingMySqlFactAttribute : FactAttribute
{
    public RecurringBookingMySqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPORTHUB_RECURRING_TEST_MYSQL")))
            Skip = "Requires an empty disposable sporthub_recurring_verify_* database, never sporthub_db.";
    }
}

[Collection("MySQL schema migrations")]
public sealed class RecurringBookingReadinessMySqlTests
{
    [RecurringBookingMySqlFact]
    public async Task FourWeeklyReadsExposeThirdBookingOrMatchWithoutPartialWritesAndPrivateStillReplays()
    {
        var target = new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("SPORTHUB_RECURRING_TEST_MYSQL"))
        {
            AllowUserVariables = true
        };
        Assert.StartsWith("sporthub_recurring_verify_", target.Database);
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(target.ConnectionString).Options);
        await context.Database.MigrateAsync();
        await PermissionSeeder.SeedAsync(context, await RoleSeeder.SeedAsync(context));
        var customer = new User { Username = "weekly_customer", Email = "weekly_customer@example.test", Profile = new() { Phone = "0901234567" } };
        var owner = new User { Username = "weekly_owner", Email = "weekly_owner@example.test" };
        var hasher = new PasswordHasher<User>();
        foreach (var user in new[] { customer, owner }) user.PasswordHash = hasher.HashPassword(user, "Weekly_Test_2026!");
        context.Users.AddRange(customer, owner);
        context.UserRoles.AddRange(new UserRole { User = customer, Role = await context.Roles.SingleAsync(role => role.Name == "USER") },
            new UserRole { User = owner, Role = await context.Roles.SingleAsync(role => role.Name == "OWNER") });
        var sport = new Sport { Name = "Weekly Football" };
        var venue = new Venue { Owner = owner, Name = "Weekly Test Venue", Address = "Isolated fixture only" };
        var slot = new TimeSlot { StartTime = TimeSpan.FromHours(18), EndTime = TimeSpan.FromHours(19) };
        context.Sports.Add(sport); context.Venues.Add(venue); context.TimeSlots.Add(slot);
        var start = CourtUsageReader.LocalNow.Date.AddDays(1);
        while (start.DayOfWeek != DayOfWeek.Wednesday) start = start.AddDays(1);
        var dates = Enumerable.Range(0, 4).Select(index => start.AddDays(index * 7)).ToArray();
        var courts = new[] { "Weekly Free", "Weekly Booking Conflict", "Weekly Match Conflict", "Weekly Private Legacy" }
            .Select(name => new Court { Name = name, Venue = venue, Sport = sport }).ToArray();
        foreach (var court in courts)
        {
            court.CourtSchedules.Add(new CourtSchedule { DayOfWeek = 3, OpenTime = TimeSpan.FromHours(17), CloseTime = TimeSpan.FromHours(22) });
            court.CourtPrices.Add(new CourtPrice { TimeSlot = slot, Price = 150000 });
            court.CourtPrices.Add(new CourtPrice { TimeSlot = slot, Price = 175000, DayOfWeek = 3, EffectiveFrom = dates[1] });
        }
        context.Courts.AddRange(courts);
        await context.SaveChangesAsync();
        context.Bookings.Add(new Booking { UserId = customer.Id, BookingCode = "WEEKLY-CONFLICT", BookingDate = dates[2],
            Status = BookingStatus.Confirmed, Subtotal = 175000, TotalAmount = 175000,
            BookingDetails = [new BookingDetail { CourtId = courts[1].Id, TimeSlotId = slot.Id, Date = dates[2], Price = 175000 }],
            Payments = [new Payment { Amount = 175000, Status = PaymentStatus.Success, IsMock = true, PaidAt = DateTime.UtcNow }] });
        await context.SaveChangesAsync();
        await context.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO booking_match_occupancy (court_id,scheduled_start_at,scheduled_end_at,status) VALUES ({courts[2].Id},{dates[2].AddHours(18)},{dates[2].AddHours(19)},'SCHEDULED')");
        var usage = new CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance);
        var controller = new CourtsController(context, usage);
        var before = await context.Bookings.CountAsync();
        foreach (var court in courts.Take(3))
        {
            foreach (var date in dates)
            {
                var response = Assert.IsType<OkObjectResult>(await controller.GetAvailability(court.Id, date));
                var actual = Assert.Single(Assert.IsType<List<CourtBaseSlotDto>>(response.Value));
                Assert.Equal(date == dates[0] ? 150000 : 175000, actual.Price);
                Assert.Equal(court.Id == courts[0].Id || date != dates[2], actual.IsAvailable);
                var reread = Assert.IsType<OkObjectResult>(await controller.GetAvailability(court.Id, date));
                Assert.Equal(actual.IsAvailable, Assert.Single(Assert.IsType<List<CourtBaseSlotDto>>(reread.Value)).IsAvailable);
            }
        }
        Assert.Equal(before, await context.Bookings.CountAsync());
        Assert.Empty(await context.BookingDetails.Where(detail => detail.CourtId == courts[0].Id).ToListAsync());
        Assert.Single(await context.BookingDetails.Where(detail => detail.CourtId == courts[1].Id).ToListAsync());
        Assert.Empty(await context.BookingDetails.Where(detail => detail.CourtId == courts[2].Id).ToListAsync());
        var writer = new PrivateBookingWriter(context, usage, new CourtBookingStore(context));
        var request = new CreateBookingRequest { CourtId = courts[3].Id, Date = start, TimeSlotIds = [slot.Id], RequestId = Guid.NewGuid(), ExpectedTotal = 150000 };
        var created = await writer.CreateAsync(customer.Id, request);
        var replay = await writer.CreateAsync(customer.Id, request);
        Assert.False(created.Replayed); Assert.True(replay.Replayed);
        Assert.Equal(created.Receipt.Id, replay.Receipt.Id);
        Assert.Single(await context.BookingDetails.Where(detail => detail.CourtId == courts[3].Id).ToListAsync());
        Assert.Equal(before + 1, await context.Bookings.CountAsync());

        var recurring = new RecurringBookingService(context, usage, PendingBookingPolicy.Default, TimeProvider.System);
        await recurring.SavePolicyAsync(owner.Id, courts[0].Id, new(true, 5, 10, 15, 4));
        var seriesStart = start.AddDays(14);
        var selection = new RecurringSelection(courts[0].Id, seriesStart, 1, [3], [slot.Id]);
        var requestView = await recurring.SubmitAsync(customer.Id, selection, "0901234567", null);
        var inbox = await recurring.OwnerRequestsAsync(owner.Id, 0, 1, "REQUESTED");
        Assert.Equal(requestView.Id, Assert.Single(inbox.Items).Id);
        Assert.Empty((await recurring.OwnerRequestsAsync(customer.Id, 0, 1, null)).Items);

        var quote = await recurring.QuoteAsync(selection, 8);
        Assert.True(quote.CanConfirm);
        var offer = await recurring.OfferAsync(owner.Id, requestView.Id, selection, 8,
            DateTime.UtcNow.AddHours(1), null, requestView.OfferVersion, quote.Revision);
        Assert.Equal(8, offer.OfferedQuote?.DiscountPercent);
        var accepted = await recurring.AcceptAsync(customer.Id, offer.Id, offer.OfferVersion);
        var history = await recurring.CustomerRequestsAsync(customer.Id, 0, 1, "ACCEPTED");
        Assert.Equal(accepted.BookingGroupId, Assert.Single(history.Items).BookingGroupId);
        Assert.Empty((await recurring.CustomerRequestsAsync(customer.Id, 1, 1, null)).Items);
        Assert.Empty((await recurring.CustomerRequestsAsync(owner.Id, 0, 1, null)).Items);
        var detail = await recurring.GroupDetailAsync(accepted.BookingGroupId!.Value);
        Assert.Equal(quote.Sessions.Count, detail.Sessions.Count);
        Assert.Equal(quote.TotalAmount, detail.Group.TotalAmount);

        var gateway = new FixtureGateway();
        var options = new PayOSPaymentOptions { Enabled = true };
        var policy = PendingBookingPolicy.Default;
        var payments = new PayOSPaymentService(context, options, gateway, policy,
            new BookingPaymentReader(context, policy, options), NullLogger<PayOSPaymentService>.Instance);
        var link = await payments.StartGroupAsync(customer.Id, detail.Group.Id);
        Assert.Equal(link.PaymentLinkId, (await payments.StartGroupAsync(customer.Id, detail.Group.Id)).PaymentLinkId);
        Assert.Equal(1, gateway.Creates);
        Assert.Equal(1, await payments.ReconcilePendingAsync());
        await payments.HandleWebhookAsync(new Webhook { Data = new WebhookData
        {
            OrderCode = link.OrderCode!.Value, Amount = (long)link.Amount, PaymentLinkId = link.PaymentLinkId!,
            Reference = FixtureGateway.Reference, Code = "00", Currency = "VND"
        } });
        var paid = (await payments.GetGroupPaymentAsync(customer.Id, detail.Group.Id))!;
        Assert.Equal("CONFIRMED", paid.GroupStatus);
        Assert.Equal(link.Amount, paid.ReceivedAmount);
        Assert.Null(paid.ReconciliationReason);
        Assert.All((await recurring.GroupDetailAsync(detail.Group.Id)).Sessions, session => Assert.Equal("CONFIRMED", session.Status));

        var ownerPrincipal = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, owner.Id.ToString()), new Claim(ClaimTypes.Role, "OWNER")], "fixture"));
        var dashboard = await new DashboardService(context, TimeProvider.System).ReadAsync(ownerPrincipal);
        Assert.Equal(quote.TotalAmount, dashboard.GrossRevenue);
        Assert.Equal(quote.TotalAmount, Assert.Single(dashboard.Venues).Revenue);
        Assert.Equal(quote.TotalAmount, Assert.Single(dashboard.Courts).Revenue);
    }

    private sealed class FixtureGateway : IPayOSGateway
    {
        public const string Reference = "fixture-group-transfer";
        public int Creates { get; private set; }
        private PayOSLink? link;

        public Task<PayOSLink> CreateAsync(long orderCode, long amount, DateTime expiresAtUtc, int bookingId)
        {
            Creates++;
            link = new("fixture-group-" + orderCode, orderCode, amount, "https://example.test/checkout", "QR fixture", expiresAtUtc);
            return Task.FromResult(link);
        }

        public Task<WebhookData> VerifyAsync(Webhook webhook) => Task.FromResult(webhook.Data);

        public Task<JsonElement> LookupAsync(long orderCode) => Task.FromResult(JsonSerializer.SerializeToElement(new
        {
            orderCode, id = link!.Id, amount = link.Amount, status = "PAID",
            transactions = new[] { new { amount = link.Amount, reference = Reference } }
        }));
    }
}
