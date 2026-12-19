using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class Module2OperationsTests : IDisposable
{
    private readonly AppDbContext context;
    private readonly Usage usage;
    private readonly VenueStaffController assignments;
    private readonly CourtOperationsController operations;

    public Module2OperationsTests()
    {
        context = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var staffRole = new Role { Id = 1, Name = "STAFF" };
        context.Users.AddRange(new User { Id = 1, Username = "owner" }, new User { Id = 2, Username = "other" },
            new User { Id = 3, Username = "staff", UserRoles = [new UserRole { UserId = 3, RoleId = 1, Role = staffRole }] });
        context.Venues.AddRange(new Venue { Id = 1, OwnerId = 1, Name = "Own", Address = "A" }, new Venue { Id = 2, OwnerId = 2, Name = "Other", Address = "B" });
        context.Courts.AddRange(new Court { Id = 1, VenueId = 1, SportId = 1, Name = "First" }, new Court { Id = 2, VenueId = 2, SportId = 1, Name = "Other" });
        context.Sports.AddRange(new Sport { Id = 1, Name = "Tennis" }, new Sport { Id = 2, Name = "Badminton" });
        context.SaveChanges();
        usage = new(context);
        var contracts = new ValidVenueContracts(context);
        assignments = new(context, contracts);
        operations = new(context, usage, contracts);
        Login(assignments, 1, "OWNER");
        Login(operations, 3, "STAFF");
    }

    [Fact]
    public async Task OwnerCannotAssignOutsideOwnVenue()
    {
        Assert.IsType<ForbidResult>(await assignments.Assign(2, 3));
        Assert.Empty(context.VenueStaffAssignments);
    }

    [Fact]
    public async Task StaffSearchUsesTheSelectedVenuesOwner()
    {
        var own = Assert.IsType<OkObjectResult>(await assignments.FindPeople(venueId: 1));
        Assert.Single(Assert.IsAssignableFrom<System.Collections.IEnumerable>(own.Value));
        Assert.IsType<ForbidResult>(await assignments.FindPeople(venueId: 2));

        Login(assignments, 1, "ADMIN");
        Assert.IsType<BadRequestObjectResult>(await assignments.FindPeople());
        var other = Assert.IsType<OkObjectResult>(await assignments.FindPeople(venueId: 2));
        Assert.Empty(Assert.IsAssignableFrom<System.Collections.IEnumerable>(other.Value));
    }

    [Fact]
    public async Task AssignmentRequiresActiveStaffRole()
    {
        Assert.IsType<BadRequestObjectResult>(await assignments.Assign(1, 2));
        (await context.Users.FindAsync(3))!.Status = UserStatus.Inactive;
        await context.SaveChangesAsync();
        Assert.IsType<BadRequestObjectResult>(await assignments.Assign(1, 3));
    }

    [Fact]
    public async Task StaffVenueSummaryContainsOnlyAssignedVenueAndRealDashboardFields()
    {
        await assignments.Assign(1, 3);
        var venue = (await context.Venues.FindAsync(1))!;
        venue.Latitude = 21.03m;
        venue.Longitude = 105.85m;
        venue.ImageUrl = "/real.png";
        await context.SaveChangesAsync();
        Login(assignments, 3, "STAFF");
        var response = Assert.IsType<OkObjectResult>(await assignments.AssignedVenues());
        var summary = Assert.Single(Assert.IsType<List<SportHub.API.DTOs.VenueDto>>(response.Value));
        Assert.Equal(1, summary.Id);
        Assert.Equal(1, summary.TotalCourts);
        Assert.Equal("/real.png", summary.ImageUrl);
        Assert.Equal(venue.Latitude, summary.Latitude);
        Assert.Equal(venue.Longitude, summary.Longitude);
        Assert.True(summary.IsActive);
        Login(assignments, 1, "OWNER");
        Assert.IsType<ForbidResult>(await assignments.ListAssignments(2));
        Assert.IsType<ForbidResult>(await assignments.Revoke(2, 3));
    }

    [Fact]
    public async Task AssignmentIsIdempotentAndCanBeRevokedAndRestored()
    {
        Assert.IsType<NoContentResult>(await assignments.Assign(1, 3));
        Assert.IsType<NoContentResult>(await assignments.Assign(1, 3));
        Assert.Single(context.VenueStaffAssignments);
        Assert.IsType<NoContentResult>(await assignments.Revoke(1, 3));
        Assert.False((await context.VenueStaffAssignments.SingleAsync()).IsActive);
        Assert.IsType<NoContentResult>(await assignments.Assign(1, 3));
        Assert.True((await context.VenueStaffAssignments.SingleAsync()).IsActive);
    }

    [Fact]
    public async Task RevocationImmediatelyRemovesReadAndWriteScope()
    {
        await assignments.Assign(1, 3);
        var before = Assert.IsType<OkObjectResult>(await operations.List());
        Assert.Single(Assert.IsType<List<object>>(before.Value));
        Assert.IsType<NotFoundResult>(await operations.ChangeStatus(2, new() { Status = "MAINTENANCE" }));
        await assignments.Revoke(1, 3);
        Assert.Empty(Assert.IsType<List<object>>(Assert.IsType<OkObjectResult>(await operations.List()).Value));
        Assert.IsType<NotFoundResult>(await operations.ChangeStatus(1, new() { Status = "MAINTENANCE" }));
        Assert.IsType<NotFoundResult>(await operations.CheckIn(1, new() { BookingCode = "BOOK1" }));
    }

    [Fact]
    public async Task DisabledStaffLosesScopeEvenWithOldClaims()
    {
        await assignments.Assign(1, 3);
        (await context.Users.FindAsync(3))!.Status = UserStatus.Banned;
        await context.SaveChangesAsync();
        Assert.IsType<NotFoundResult>(await operations.ChangeStatus(1, new() { Status = "MAINTENANCE" }));
    }

    [Fact]
    public async Task RemovedStaffRoleLosesScopeEvenWithOldClaims()
    {
        await assignments.Assign(1, 3);
        context.UserRoles.RemoveRange(context.UserRoles);
        await context.SaveChangesAsync();
        Assert.Empty(Assert.IsType<List<object>>(Assert.IsType<OkObjectResult>(await operations.List()).Value));
    }

    [Fact]
    public async Task StaffCannotSearchDirectoryOrAssignOthers()
    {
        Login(assignments, 3, "STAFF");
        Assert.IsType<ForbidResult>(await assignments.FindPeople());
        Assert.IsType<ForbidResult>(await assignments.Assign(1, 3));
        Assert.IsType<ForbidResult>(await assignments.Revoke(1, 3));
    }

    [Fact]
    public async Task OwnerDirectoryIsAdminOnly()
    {
        Assert.IsType<ForbidResult>(await assignments.FindPeople("OWNER"));
        Login(assignments, 1, "ADMIN");
        Assert.IsType<OkObjectResult>(await assignments.FindPeople("OWNER"));
    }

    [Fact]
    public async Task ReservedCourtCannotBeClosed()
    {
        await assignments.Assign(1, 3);
        usage.Reservations = [new(CourtUsageReader.LocalNow, CourtUsageReader.LocalNow.AddHours(1))];
        Assert.IsType<ConflictObjectResult>(await operations.ChangeStatus(1, new() { Status = "MAINTENANCE" }));
        Assert.Equal("AVAILABLE", (await context.Courts.FindAsync(1))!.Status);
    }

    [Fact]
    public async Task UnknownOccupancyFailsClosed()
    {
        await assignments.Assign(1, 3);
        usage.Known = false;
        Assert.Equal(503, Assert.IsType<ObjectResult>(await operations.ChangeStatus(1, new() { Status = "MAINTENANCE" })).StatusCode);
        Assert.Equal(503, Assert.IsType<ObjectResult>(await operations.CheckIn(1, new() { BookingCode = "BOOK1" })).StatusCode);
    }

    [Fact]
    public async Task CheckInRequiresValidCurrentBooking()
    {
        await assignments.Assign(1, 3);
        usage.Booking = null;
        Assert.IsType<ConflictObjectResult>(await operations.CheckIn(1, new() { BookingCode = "INVALID" }));
        Assert.Empty(context.CourtUseSessions);
    }

    [Fact]
    public async Task CheckInAndFinishAreScopedAndCannotBeRepeated()
    {
        await assignments.Assign(1, 3);
        Assert.IsType<OkObjectResult>(await operations.CheckIn(1, new() { BookingCode = "BOOK1" }));
        var session = await context.CourtUseSessions.SingleAsync();
        Assert.Equal(1, session.ActiveCourtId);
        Assert.IsType<ConflictObjectResult>(await operations.CheckIn(1, new() { BookingCode = "BOOK1" }));
        Assert.IsType<ConflictObjectResult>(await operations.ChangeStatus(1, new() { Status = "UNAVAILABLE" }));
        Assert.IsType<NotFoundResult>(await operations.Finish(2, session.Id));
        Assert.IsType<NoContentResult>(await operations.Finish(1, session.Id));
        Assert.NotNull(session.EndedAt);
        Assert.Null(session.ActiveCourtId);
        Assert.IsType<ConflictObjectResult>(await operations.Finish(1, session.Id));
        Assert.IsType<ConflictObjectResult>(await operations.CheckIn(1, new() { BookingCode = "BOOK1" }));
    }

    [Fact]
    public async Task RevokedStaffCannotFinishSession()
    {
        await assignments.Assign(1, 3);
        await operations.CheckIn(1, new() { BookingCode = "BOOK1" });
        await assignments.Revoke(1, 3);
        Assert.IsType<NotFoundResult>(await operations.Finish(1, (await context.CourtUseSessions.SingleAsync()).Id));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SportCanOnlyChangeBeforeAnyBookingOrMatch(bool history)
    {
        var controller = new CourtsController(context, usage);
        Login(controller, 1, "OWNER");
        usage.History = history;
        var result = await controller.UpdateCourt(1, new() { Name = "First", SportId = 2 });
        if (history) Assert.IsType<ConflictObjectResult>(result); else Assert.IsType<NoContentResult>(result);
        Assert.Equal(history ? 1 : 2, (await context.Courts.FindAsync(1))!.SportId);
    }

    [Fact]
    public async Task DeleteRemovesCourtInsteadOfDeactivatingIt()
    {
        var controller = new CourtsController(context, usage);
        Login(controller, 1, "OWNER");
        var court = (await context.Courts.FindAsync(1))!;
        context.CourtSchedules.Add(new CourtSchedule { Court = court, DayOfWeek = 1 });
        await context.SaveChangesAsync();

        Assert.IsType<NoContentResult>(await controller.DeleteCourt(1));
        Assert.Null(await context.Courts.FindAsync(1));
        Assert.Empty(context.CourtSchedules.Where(schedule => schedule.CourtId == 1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public async Task DeletePreservesCourtWhenHistoryExistsOrCannotBeVerified(bool? history)
    {
        var controller = new CourtsController(context, usage);
        Login(controller, 1, "OWNER");
        usage.History = history;
        var response = Assert.IsAssignableFrom<ObjectResult>(await controller.DeleteCourt(1));
        Assert.Equal(history == true ? 409 : 503, response.StatusCode);
        Assert.NotNull(await context.Courts.FindAsync(1));
    }

    [Fact]
    public async Task CourtFormStatusCanChangeAndReturnToAvailable()
    {
        var controller = new CourtsController(context, usage);
        Login(controller, 1, "OWNER");
        foreach (var status in new[] { "MAINTENANCE", "AVAILABLE", "UNAVAILABLE", "AVAILABLE" })
        {
            Assert.IsType<NoContentResult>(await controller.UpdateCourt(1, new() { Name = "Updated", Status = status }));
            context.ChangeTracker.Clear();
            var saved = await context.Courts.FindAsync(1);
            Assert.Equal(status, saved!.Status);
            Assert.Equal("Updated", saved.Name);
        }
    }

    [Theory]
    [InlineData("MAINTENANCE")]
    [InlineData("UNAVAILABLE")]
    [InlineData("INACTIVE")]
    public async Task UpdatingInformationWithoutStatusPreservesStoredState(string status)
    {
        (await context.Courts.FindAsync(1))!.Status = status;
        await context.SaveChangesAsync();
        var controller = new CourtsController(context, usage);
        Login(controller, 1, "OWNER");
        Assert.IsType<NoContentResult>(await controller.UpdateCourt(1, new() { Name = "Renamed" }));
        Assert.Equal(status, (await context.Courts.FindAsync(1))!.Status);
    }

    [Theory]
    [InlineData("MAINTENANCE")]
    [InlineData("UNAVAILABLE")]
    public async Task ConflictingBookingRejectsStatusAndOtherInformationTogether(string status)
    {
        usage.Reservations = [new(CourtUsageReader.LocalNow, CourtUsageReader.LocalNow.AddHours(1))];
        var controller = new CourtsController(context, usage);
        Login(controller, 1, "OWNER");
        Assert.IsType<ConflictObjectResult>(await controller.UpdateCourt(1, new() { Name = "Rejected name", Status = status }));
        Assert.Equal("First", (await context.Courts.FindAsync(1))!.Name);
        Assert.Equal("AVAILABLE", (await context.Courts.FindAsync(1))!.Status);
    }

    [Fact]
    public async Task CourtFormCannotChangeStatusDuringAnActiveSession()
    {
        await assignments.Assign(1, 3);
        Assert.IsType<OkObjectResult>(await operations.CheckIn(1, new() { BookingCode = "BOOK1" }));
        var controller = new CourtsController(context, usage);
        Login(controller, 1, "OWNER");
        Assert.IsType<ConflictObjectResult>(await controller.UpdateCourt(1,
            new() { Name = "Rejected", Status = "MAINTENANCE" }));
        Assert.Equal("First", (await context.Courts.FindAsync(1))!.Name);
        Assert.Equal("AVAILABLE", (await context.Courts.FindAsync(1))!.Status);
    }

    [Fact]
    public async Task InvalidStatusAndWrongOwnerCannotUpdateCourt()
    {
        var controller = new CourtsController(context, usage);
        Login(controller, 1, "OWNER");
        Assert.IsType<BadRequestObjectResult>(await controller.UpdateCourt(1, new() { Name = "Rejected", Status = "INVALID" }));
        Assert.IsType<ForbidResult>(await controller.UpdateCourt(2, new() { Name = "Rejected", Status = "MAINTENANCE" }));
        Assert.Equal("First", (await context.Courts.FindAsync(1))!.Name);
        Assert.Equal("Other", (await context.Courts.FindAsync(2))!.Name);
    }

    [Fact]
    public async Task CreationHonorsRequestedStatus()
    {
        var venue = (await context.Venues.FindAsync(1))!;
        venue.OpenTime = TimeSpan.FromHours(8);
        venue.CloseTime = TimeSpan.FromHours(20);
        await context.SaveChangesAsync();
        var controller = new CourtsController(context, usage);
        Login(controller, 1, "OWNER");
        Assert.IsType<CreatedAtActionResult>(await controller.CreateCourt(new() { VenueId = 1, SportId = 1, Name = "New", Status = "MAINTENANCE" }));
        Assert.Equal("MAINTENANCE", (await context.Courts.SingleAsync(court => court.Name == "New")).Status);
    }

    private static void Login(ControllerBase controller, int id, string role) => controller.ControllerContext = new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Role, role)], "test")) }
    };

    public void Dispose() => context.Dispose();

    private sealed class Usage(AppDbContext context) : CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance)
    {
        public bool Known { get; set; } = true;
        public bool? History { get; set; } = false;
        public IReadOnlyList<CourtReservation> Reservations { get; set; } = [];
        public CurrentBooking? Booking { get; set; } = new(101, CourtUsageReader.LocalNow.AddHours(1));
        public override Task<CourtUsageResult> ReadAsync(int courtId, DateTime from, DateTime? until = null) => Task.FromResult(new CourtUsageResult(Known, Reservations));
        public override Task<bool?> HasCourtHistoryAsync(int courtId) => Task.FromResult(History);
        public override Task<CurrentBookingResult> FindCurrentBookingAsync(int courtId, string bookingCode) => Task.FromResult(new CurrentBookingResult(Known, Booking));
    }

    // These tests isolate the court workflow after a valid contract has been established.
    private sealed class ValidVenueContracts(AppDbContext db) : IContractVenueScope
    {
        public Task<bool> OwnerEntitled(int owner, DateTime now, CancellationToken token = default) => Task.FromResult(owner == 1);

        public IQueryable<int> ActiveEmployees(int owner, DateTime now) => db.Users
            .Where(user => owner == 1 && user.Status == UserStatus.Active && user.UserRoles.Any(role => role.Role.Name == "STAFF"))
            .Select(user => user.Id);

        public IQueryable<ContractVenueAssignment> StaffAssignments(DateTime now) => db.VenueStaffAssignments
            .Where(assignment => assignment.IsActive && assignment.RevokedAt == null
                && assignment.User.Status == UserStatus.Active
                && assignment.User.UserRoles.Any(role => role.Role.Name == "STAFF"))
            .Select(assignment => new ContractVenueAssignment(assignment.VenueId, assignment.UserId));

        public Task<long?> FindAssignableContract(int owner, int staff, DateTime now) => Task.FromResult<long?>(1);

        public Task BindAssignment(int venue, int staff, long contract) => Task.CompletedTask;
    }
}
