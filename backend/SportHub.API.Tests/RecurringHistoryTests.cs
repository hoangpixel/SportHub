using System.Text.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Services;
using SportHub.API.Controllers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class RecurringHistoryTests
{
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2030, 1, 2, 0, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public async Task CustomerSearchAndStatusFilterBeforePagingRemainScopedAndReturnTheOfferedSchedule()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Users.AddRange(new User { Id = 1, Username = "customer" }, new User { Id = 2, Username = "other" });
        db.Venues.AddRange(new Venue { Id = 1, OwnerId = 10, Name = "City Club", Address = "Demo" }, new Venue { Id = 2, OwnerId = 20, Name = "Riverside", Address = "Demo" });
        db.Courts.AddRange(new Court { Id = 1, VenueId = 1, Name = "VIP A" }, new Court { Id = 2, VenueId = 2, Name = "Court B" });
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var start = new DateTime(2030, 1, 1);
        RecurringQuote Quote(int months) => new("revision", start.AddMonths(months), Enumerable.Range(0, months * 4)
            .Select(index => new RecurringSessionQuote(start.AddDays(index * 7), [77], 100, 5, 95, null)).ToArray(), 400 * months, 5, 20 * months, 380 * months, 4 * months, true, true);
        RecurringBookingRequest Request(int id, int courtId, string status, bool expired = false, int userId = 1) => new()
        {
            Id = id, CourtId = courtId, UserId = userId, Status = status, Contact = "0908123456",
            CreatedAt = start.AddHours(-1).AddMinutes(id), ExpiresAt = start.AddDays(expired ? 0 : 7),
            RequestedSelection = JsonSerializer.Serialize(new RecurringSelection(courtId, start, 1, [2], [77]), options),
            RequestedQuote = JsonSerializer.Serialize(Quote(1), options)
        };
        var offered = Request(3, 2, "OFFERED");
        offered.OfferedSelection = JsonSerializer.Serialize(new RecurringSelection(2, start, 2, [2, 5], [77]), options);
        offered.OfferedQuote = JsonSerializer.Serialize(Quote(2), options);
        db.RecurringBookingRequests.AddRange(Request(1, 1, "REQUESTED"), Request(2, 1, "REQUESTED", expired: true), offered,
            Request(4, 1, "ACCEPTED", expired: true), Request(5, 1, "REQUESTED", userId: 2));
        await db.SaveChangesAsync();
        var service = new RecurringBookingService(db, new CourtUsageReader(db, NullLogger<CourtUsageReader>.Instance), PendingBookingPolicy.Default, new Clock());
        Assert.Equal(4, (await service.CustomerRequestsAsync(1, 0, 10, null)).Total);
        var searched = await service.CustomerRequestsAsync(1, 1, 1, null, search: "  VIP A  ");
        Assert.Equal(3, searched.Total); Assert.Equal(2, Assert.Single(searched.Items).Id); Assert.Equal("EXPIRED", searched.Items[0].Status);
        Assert.Equal(1, Assert.Single((await service.CustomerRequestsAsync(1, 0, 10, "REQUESTED", search: "city CLUB")).Items).Id);
        Assert.Equal(4, Assert.Single((await service.CustomerRequestsAsync(1, 0, 10, "ACCEPTED", search: "#4")).Items).Id);
        var item = Assert.Single((await service.CustomerRequestsAsync(1, 0, 10, "OFFERED", search: "riverSIDE")).Items);
        Assert.Equal(3, item.Id); Assert.Equal(start, item.StartDate); Assert.Equal(start.AddMonths(2), item.EndDate);
        Assert.Equal(2, item.Months); Assert.Equal(8, item.SessionCount); Assert.Equal(new[] { 2, 5 }, item.Weekdays); Assert.Equal(760m, item.OfferedTotalAmount);
        Assert.Empty((await service.CustomerRequestsAsync(1, 0, 10, null, search: "#5")).Items);
        Assert.Empty((await service.CustomerRequestsAsync(1, 0, 10, null, search: "%")).Items);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CustomerRequestsAsync(1, 0, 10, null, search: new string('x', 101)))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CustomerRequestsAsync(1, 0, 10, "INVALID"))).StatusCode);

        var adminPage = await service.AdminRequestsAsync(0, 1, "REQUESTED");
        Assert.Equal(2, adminPage.Total);
        Assert.Equal(5, Assert.Single(adminPage.Items).Id);
        Assert.Equal(1, Assert.Single((await service.AdminRequestsAsync(1, 1, "REQUESTED")).Items).Id);
        Assert.All((await service.OwnerRequestsAsync(10, 0, 10, null)).Items, item => Assert.Equal(1, item.CourtId));
        Assert.Equal(3, Assert.Single((await service.OwnerRequestsAsync(20, 0, 10, null)).Items).Id);
        Assert.Empty((await service.OwnerRequestsAsync(99, 0, 10, null)).Items);

        foreach (var role in new[] { "OWNER", "STAFF", "USER", "ADMIN", "ROLE_ADMIN" })
        {
            var controller = new RecurringBookingsController(service) {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "99"), new Claim(ClaimTypes.Role, role)], "test"))
                } }
            };
            var result = await controller.AdminRequests(status: "REQUESTED");
            if (role is "ADMIN" or "ROLE_ADMIN")
                Assert.Equal(2, Assert.IsType<RecurringRequestPage>(Assert.IsType<ObjectResult>(result).Value).Total);
            else Assert.IsType<ForbidResult>(result);
        }
    }
}
