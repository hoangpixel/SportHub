using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MySql.Data.MySqlClient;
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
        var connection = Environment.GetEnvironmentVariable("SPORTHUB_RECURRING_TEST_MYSQL")!;
        Assert.StartsWith("sporthub_recurring_verify_", new MySqlConnectionStringBuilder(connection).Database);
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection).Options);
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
    }
}
