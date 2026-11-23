using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MySql.Data.MySqlClient;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class MySqlVerificationFactAttribute : FactAttribute
{
    public MySqlVerificationFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPORTHUB_TEST_MYSQL")))
            Skip = "Set SPORTHUB_TEST_MYSQL to a disposable sporthub_module2_verify_* database with all EF migrations, matches and court_use_sessions.";
    }
}

public sealed class Module2MySqlTests
{
    [MySqlVerificationFact]
    public async Task MySqlReservationConcurrencyStaffScopeAndCheckIn()
    {
        var connection = Environment.GetEnvironmentVariable("SPORTHUB_TEST_MYSQL")!;
        Assert.StartsWith("sporthub_module2_verify_", new MySqlConnectionStringBuilder(connection).Database);
        AppDbContext CreateContext() => new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection).Options);
        await using var context = CreateContext();
        var suffix = Guid.NewGuid().ToString("N");
        var owner = new User { Username = "owner_" + suffix, Email = "owner_" + suffix + "@example.test" };
        var staffRole = await context.Roles.FirstOrDefaultAsync(role => role.Name == "STAFF") ?? new Role { Name = "STAFF" };
        var staff = new User { Username = "staff_" + suffix, Email = "staff_" + suffix + "@example.test", UserRoles = [new UserRole { Role = staffRole }] };
        var adminRole = await context.Roles.FirstOrDefaultAsync(role => role.Name == "ADMIN") ?? new Role { Name = "ADMIN" };
        var admin = new User { Username = "admin_" + suffix, Email = "admin_" + suffix + "@example.test", UserRoles = [new UserRole { Role = adminRole }] };
        var sport = new Sport { Name = "Sport_" + suffix };
        var venue = new Venue { Owner = owner, Name = "Venue_" + suffix, Address = "Test" };
        var court = new Court { Venue = venue, Sport = sport, Name = "Court_" + suffix };
        var existingSlots = await context.TimeSlots.ToListAsync();
        var slot = existingSlots.FirstOrDefault(slot => slot.StartTime == TimeSpan.Zero && slot.EndTime == TimeSpan.FromDays(1))
            ?? new TimeSlot { StartTime = TimeSpan.Zero, EndTime = TimeSpan.FromDays(1) };
        context.Users.Add(staff);
        context.Users.Add(admin);
        context.Courts.Add(court);
        context.CourtPrices.Add(new CourtPrice { Court = court, TimeSlot = slot, Price = 100 });
        for (var day = 1; day <= 7; day++) context.CourtSchedules.Add(new CourtSchedule { Court = court, DayOfWeek = day, OpenTime = TimeSpan.Zero, CloseTime = TimeSpan.FromDays(1) });
        await context.SaveChangesAsync();
        var date = CourtUsageReader.LocalNow.Date.AddDays(2);

        async Task<int> Reserve()
        {
            await using var requestContext = CreateContext();
            var usage = new CourtUsageReader(requestContext, NullLogger<CourtUsageReader>.Instance);
            var controller = new CourtReservationsController(requestContext, usage, new(requestContext));
            Login(controller, owner.Id, "USER");
            try
            {
                var result = await controller.Reserve(court.Id, new() { Date = date, TimeSlotIds = [slot.Id], RequestId = Guid.NewGuid(), ExpectedTotal = 100 });
                return Assert.IsAssignableFrom<ObjectResult>(result).StatusCode ?? 200;
            }
            catch (MySqlException exception) when (exception.Number is 1205 or 1213) { return 409; }
        }

        var outcomes = await Task.WhenAll(Reserve(), Reserve());
        Assert.Single(outcomes, status => status == 201);
        Assert.Single(outcomes, status => status == 409);
        var usageReader = new CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance);
        var occupied = await usageReader.ReadAsync(court.Id, date, date.AddDays(1));
        Assert.True(occupied.IsKnown);
        Assert.Single(occupied.Reservations);

        var assignments = new VenueStaffController(context);
        Login(assignments, owner.Id, "OWNER");
        Assert.IsType<NoContentResult>(await assignments.Assign(venue.Id, staff.Id));
        var operations = new CourtOperationsController(context, usageReader);
        Login(operations, staff.Id, "STAFF");
        Assert.Single(Assert.IsType<List<object>>(Assert.IsType<OkObjectResult>(await operations.List(venue.Id)).Value));
        Assert.IsType<ConflictObjectResult>(await operations.ChangeStatus(court.Id, new() { Status = "MAINTENANCE" }));

        CourtBookingReceipt receipt;
        var store = new CourtBookingStore(context);
        await using (var transaction = await CourtWriteLock.BeginAsync(context, court.Id))
        {
            var startsAtUtc = CourtUsageReader.LocalNow.Date.AddHours(-7);
            var paidBooking = new Booking
            {
                UserId = owner.Id, BookingCode = "SH" + suffix, BookingDate = CourtUsageReader.LocalNow.Date,
                Status = SportHub.API.Enums.BookingStatus.Confirmed, Subtotal = 100, TotalAmount = 100,
                CreatedAtUtc = startsAtUtc.AddMinutes(-5), HoldExpiresAtUtc = startsAtUtc, DeadlineSource = "CREATED",
                BookingDetails = [new() { CourtId = court.Id, TimeSlotId = slot.Id, Date = CourtUsageReader.LocalNow.Date, Price = 100 }],
                Payments = [new() { Amount = 100, Status = SportHub.API.Enums.PaymentStatus.Success, IsMock = true, PaidAt = startsAtUtc.AddMinutes(-4) }]
            };
            context.Bookings.Add(paidBooking);
            await context.SaveChangesAsync();
            receipt = new(paidBooking.Id, paidBooking.BookingCode, "CONFIRMED", paidBooking.TotalAmount);
            Assert.Single(await context.Payments.Where(payment => payment.BookingId == paidBooking.Id && payment.Status == SportHub.API.Enums.PaymentStatus.Success).ToListAsync());
            await transaction!.CommitAsync();
        }
        Assert.IsType<OkObjectResult>(await operations.CheckIn(court.Id, new() { BookingCode = receipt.BookingCode }));
        Assert.IsType<ConflictObjectResult>(await operations.CheckIn(court.Id, new() { BookingCode = receipt.BookingCode }));
        var session = await context.CourtUseSessions.SingleAsync(session => session.ActiveCourtId == court.Id);
        var live = await usageReader.ReadAsync(court.Id, CourtUsageReader.LocalNow, CourtUsageReader.LocalNow.AddMinutes(1));
        Assert.True(live.IsKnown);
        Assert.NotEmpty(live.Reservations);
        var originalEnd = session.ScheduledEndAt;
        session.ScheduledEndAt = DateTime.UtcNow.AddMinutes(-1);
        await context.SaveChangesAsync();
        var overdue = await usageReader.ReadAsync(court.Id, date.AddDays(10), date.AddDays(11));
        Assert.True(overdue.IsKnown);
        Assert.Contains(overdue.Reservations, reservation => reservation.End.Year == 9999);
        session.ScheduledEndAt = originalEnd;
        await context.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await assignments.Revoke(venue.Id, staff.Id));
        Assert.IsType<NotFoundResult>(await operations.Finish(court.Id, session.Id));
        Login(operations, owner.Id, "OWNER");
        Assert.IsType<NoContentResult>(await operations.Finish(court.Id, session.Id));
        Assert.Null(session.ActiveCourtId);

        var matchDate = date.AddDays(1);
        await using (var transaction = await CourtWriteLock.BeginAsync(context, court.Id))
        {
            await context.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO booking_match_occupancy (court_id,scheduled_start_at,scheduled_end_at,status) VALUES ({court.Id},{matchDate.AddHours(8)},{matchDate.AddHours(9)},'SCHEDULED')");
            await transaction!.CommitAsync();
        }
        var matchUsage = await usageReader.ReadAsync(court.Id, matchDate, matchDate.AddDays(1));
        Assert.True(matchUsage.IsKnown);
        Assert.Single(matchUsage.Reservations);
        var reservationController = new CourtReservationsController(context, usageReader, store);
        Login(reservationController, owner.Id, "USER");
        Assert.IsType<ConflictObjectResult>(await reservationController.Reserve(court.Id,
            new() { Date = matchDate, TimeSlotIds = [slot.Id], ExpectedTotal = 100, RequestId = Guid.NewGuid() }));
        await context.Database.ExecuteSqlInterpolatedAsync($"UPDATE booking_match_occupancy SET status='CANCELLED' WHERE court_id={court.Id}");
        Assert.Empty((await usageReader.ReadAsync(court.Id, matchDate, matchDate.AddDays(1))).Reservations);

        var raceDate = date.AddDays(3);
        async Task<int> ChangeSchedule()
        {
            await using var requestContext = CreateContext();
            var controller = new CourtsController(requestContext, new(requestContext, NullLogger<CourtUsageReader>.Instance));
            Login(controller, owner.Id, "OWNER");
            var rows = Enumerable.Range(0, 7).Select(day => new SportHub.API.DTOs.SetCourtScheduleDto
            {
                DayOfWeek = (DayOfWeek)day, OpenTime = TimeSpan.Zero, CloseTime = TimeSpan.FromDays(1), IsClosed = day == (int)raceDate.DayOfWeek
            }).ToList();
            var result = await controller.UpdateCourtSchedule(court.Id, rows);
            return result is NoContentResult ? 204 : Assert.IsAssignableFrom<ObjectResult>(result).StatusCode ?? 200;
        }
        date = raceDate;
        var reserveTask = Reserve();
        var scheduleTask = ChangeSchedule();
        await Task.WhenAll(reserveTask, scheduleTask);
        Assert.True(reserveTask.Result == 201 && scheduleTask.Result == 409 || reserveTask.Result == 409 && scheduleTask.Result == 204);

        slot.Status = "INACTIVE";
        await context.SaveChangesAsync();
        var sharedStart = TimeSpan.FromSeconds(Random.Shared.Next(1, 86398));
        var deniedSlots = new TimeSlotsController(context, new(context, NullLogger<CourtUsageReader>.Instance));
        Login(deniedSlots, staff.Id, "STAFF");
        Assert.IsType<ForbidResult>((await deniedSlots.CreateTimeSlot(new() { StartTime = sharedStart, EndTime = sharedStart.Add(TimeSpan.FromSeconds(1)) })).Result);
        async Task<int> CreateSharedSlot()
        {
            await using var requestContext = CreateContext();
            var controller = new TimeSlotsController(requestContext, new(requestContext, NullLogger<CourtUsageReader>.Instance));
            Login(controller, admin.Id, "ADMIN");
            try
            {
                var result = await controller.CreateTimeSlot(new() { StartTime = sharedStart, EndTime = sharedStart.Add(TimeSpan.FromSeconds(1)) });
                return Assert.IsAssignableFrom<ObjectResult>(result.Result).StatusCode ?? 200;
            }
            catch (MySqlException exception) when (exception.Number is 1062 or 1205 or 1213) { return 409; }
            catch (DbUpdateException exception) when (exception.InnerException is MySqlException { Number: 1062 or 1205 or 1213 }) { return 409; }
        }
        var slotOutcomes = await Task.WhenAll(CreateSharedSlot(), CreateSharedSlot());
        Assert.Single(slotOutcomes, status => status == 201);
        Assert.Single(slotOutcomes, status => status == 409);
        var createdSlot = await context.TimeSlots.SingleAsync(item => item.StartTime == sharedStart);
        createdSlot.Status = "INACTIVE";
        slot.Status = "ACTIVE";
        await context.SaveChangesAsync();
    }

    private static void Login(ControllerBase controller, int userId, string role) => controller.ControllerContext = new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role)], "test")) }
    };
}
