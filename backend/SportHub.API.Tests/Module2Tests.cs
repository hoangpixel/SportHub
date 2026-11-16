using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.DTOs.Common;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class Module2Tests : IDisposable
{
    private readonly AppDbContext context;
    private readonly FakeUsage usage;
    private readonly CourtsController courts;
    private readonly VenuesController venues;
    private readonly DateTime date = CourtUsageReader.LocalNow.Date.AddDays(2);

    public Module2Tests()
    {
        context = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        usage = new(context);
        courts = new(context, usage);
        venues = new(context, usage);
        AsUser(courts, 1, "OWNER");
        AsUser(venues, 1, "OWNER");
        context.Venues.AddRange(new Venue { Id = 1, OwnerId = 1, Name = "Own venue", Address = "12 Alpha Road", City = "City A" },
            new Venue { Id = 2, OwnerId = 2, Name = "Other venue", Address = "34 Beta Road" });
        context.Sports.Add(new Sport { Id = 1, Name = "Tennis" });
        context.Courts.AddRange(new Court { Id = 1, VenueId = 1, SportId = 1, Name = "Own court", Capacity = 4 },
            new Court { Id = 2, VenueId = 2, SportId = 1, Name = "Other court" });
        context.TimeSlots.AddRange(new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) },
            new TimeSlot { Id = 2, StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(10) });
        context.CourtSchedules.Add(new CourtSchedule { CourtId = 1, DayOfWeek = Day(date), OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(22) });
        context.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 1, Price = 100 });
        context.SaveChanges();
    }

    [Fact]
    public void OwnershipRequiresOwnerRoleAndMatchingIdentity()
    {
        Assert.True(VenueAccess.CanManage(courts.User, 1));
        Assert.False(VenueAccess.CanManage(courts.User, 2));
        AsUser(courts, 1, "STAFF");
        Assert.False(VenueAccess.CanManage(courts.User, 1));
        AsUser(courts, 9, "ADMIN");
        Assert.True(VenueAccess.CanManage(courts.User, 2));
    }

    [Fact]
    public async Task OwnerCannotReadOrWriteAnotherOwnersCourt()
    {
        Assert.IsType<ForbidResult>(await courts.GetCourtSchedule(2));
        Assert.IsType<ForbidResult>(await courts.GetCourtPrices(2));
        Assert.IsType<ForbidResult>(await courts.UpdateCourt(2, new() { Name = "Changed" }));
        Assert.IsType<ForbidResult>(await courts.UpdateCourtSchedule(2, new()));
        Assert.IsType<ForbidResult>(await courts.UpdateCourtPrices(2, new()));
        Assert.IsType<ForbidResult>(await courts.ToggleCourtStatus(2, false));
        Assert.IsType<ForbidResult>(await courts.CreateCourt(new() { Name = "New", VenueId = 2, SportId = 1 }));
        Assert.Equal("Other court", (await context.Courts.FindAsync(2))!.Name);
    }

    [Fact]
    public async Task OwnerCannotImpersonateAnotherOwner()
    {
        Assert.IsType<ForbidResult>(await venues.GetOwnerVenues(2));
        Assert.IsType<ForbidResult>(await venues.CreateVenue(new() { OwnerId = 2, Name = "New", Address = "Address" }));
        Assert.IsType<ForbidResult>(await venues.UpdateVenue(2, new() { Name = "Changed", Address = "Address" }));
        Assert.IsType<ForbidResult>(await venues.ToggleVenueStatus(2, false));
        var result = Assert.IsType<OkObjectResult>(await venues.GetOwnerVenues(null));
        Assert.All(Assert.IsType<List<VenueDto>>(result.Value), venue => Assert.Equal(1, venue.OwnerId));
    }

    [Fact]
    public async Task BaseSlotsExcludeUnpricedAndExpiredSlots()
    {
        var result = Assert.IsType<OkObjectResult>(await courts.GetCourtBaseSlots(1, date));
        var slots = Assert.IsType<List<CourtBaseSlotDto>>(result.Value);
        Assert.Single(slots);
        Assert.Equal(100, slots[0].Price);
        context.CourtPrices.Single().EffectiveTo = date.AddDays(-1);
        await context.SaveChangesAsync();
        Assert.Empty(Assert.IsType<List<CourtBaseSlotDto>>(Assert.IsType<OkObjectResult>(await courts.GetCourtBaseSlots(1, date)).Value));
    }

    [Fact]
    public async Task SpecificDayPriceOverridesGeneralPrice()
    {
        context.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 1, DayOfWeek = Day(date), Price = 250 });
        await context.SaveChangesAsync();
        var slots = Assert.IsType<List<CourtBaseSlotDto>>(Assert.IsType<OkObjectResult>(await courts.GetCourtBaseSlots(1, date)).Value);
        Assert.Equal(250, Assert.Single(slots).Price);
    }

    [Fact]
    public async Task MaintenanceCourtHasNoBookableSlots()
    {
        (await context.Courts.FindAsync(1))!.Status = "MAINTENANCE";
        await context.SaveChangesAsync();
        Assert.Empty(Assert.IsType<List<CourtBaseSlotDto>>(Assert.IsType<OkObjectResult>(await courts.GetCourtBaseSlots(1, date)).Value));
    }

    [Fact]
    public async Task UnknownBookingIntegrationFailsClosed()
    {
        usage.Known = false;
        Assert.Equal(503, Assert.IsType<ObjectResult>(await courts.GetAvailability(1, date)).StatusCode);
        Assert.Equal(503, Assert.IsType<ObjectResult>(await courts.ToggleCourtStatus(1, false)).StatusCode);
        Assert.Equal("AVAILABLE", (await context.Courts.FindAsync(1))!.Status);
    }

    [Fact]
    public async Task OccupancyUsesHalfOpenIntervals()
    {
        usage.Reservations = [new(date.AddHours(9), date.AddHours(10))];
        var slots = Assert.IsType<List<CourtBaseSlotDto>>(Assert.IsType<OkObjectResult>(await courts.GetAvailability(1, date)).Value);
        Assert.True(Assert.Single(slots).IsAvailable);
        usage.Reservations = [new(date.AddHours(8.5), date.AddHours(9.5))];
        slots = Assert.IsType<List<CourtBaseSlotDto>>(Assert.IsType<OkObjectResult>(await courts.GetAvailability(1, date)).Value);
        Assert.False(Assert.Single(slots).IsAvailable);
    }

    [Fact]
    public async Task CannotCloseVenueOrCourtWithFutureReservation()
    {
        usage.Reservations = [new(date.AddHours(8), date.AddHours(9))];
        Assert.IsType<ConflictObjectResult>(await courts.ToggleCourtStatus(1, false));
        Assert.IsType<ConflictObjectResult>(await venues.ToggleVenueStatus(1, false));
    }

    [Fact]
    public async Task ScheduleValidationDoesNotEraseExistingRows()
    {
        var rows = new List<SetCourtScheduleDto>
        {
            new() { DayOfWeek = date.DayOfWeek, OpenTime = TimeSpan.FromHours(8), CloseTime = TimeSpan.FromHours(10) },
            new() { DayOfWeek = date.DayOfWeek, OpenTime = TimeSpan.FromHours(10), CloseTime = TimeSpan.FromHours(12) }
        };
        Assert.IsType<BadRequestObjectResult>(await courts.UpdateCourtSchedule(1, rows));
        Assert.Equal(TimeSpan.FromHours(6), context.CourtSchedules.Single().OpenTime);
    }

    [Fact]
    public async Task ShrinkingScheduleProtectsExistingReservations()
    {
        usage.Reservations = [new(date.AddHours(8), date.AddHours(9))];
        Assert.IsType<ConflictObjectResult>(await courts.UpdateCourtSchedule(1,
            [new() { DayOfWeek = date.DayOfWeek, OpenTime = TimeSpan.FromHours(10), CloseTime = TimeSpan.FromHours(20) }]));
        Assert.Equal(TimeSpan.FromHours(6), context.CourtSchedules.Single().OpenTime);
    }

    [Fact]
    public async Task OverlappingPricePeriodsAreRejectedWithoutDeletingPrices()
    {
        Assert.IsType<ConflictObjectResult>(await courts.UpdateCourtPrices(1,
            [new() { TimeSlotId = 1, Price = 10 }, new() { TimeSlotId = 1, Price = 20, EffectiveFrom = date }]));
        Assert.Equal(100, context.CourtPrices.Single().Price);
    }

    [Fact]
    public async Task MissingTimeSlotIsRejected()
    {
        Assert.IsType<BadRequestObjectResult>(await courts.UpdateCourtPrices(1, [new() { TimeSlotId = 999, Price = 50 }]));
    }

    [Fact]
    public async Task AddressSearchAndPaginationUseRealData()
    {
        var action = await courts.GetCourts(new() { Keyword = "Alpha", City = "City A", MinCapacity = 4, PageSize = 1 });
        var result = Assert.IsType<PagedResponse<CourtSummaryDto>>(Assert.IsType<OkObjectResult>(action.Result).Value);
        Assert.Equal(1, result.TotalItems);
        Assert.Equal(1, Assert.Single(result.Items).Id);
    }

    [Fact]
    public async Task PriceRangeMustMatchOnePriceNotTwoDifferentPrices()
    {
        context.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 2, Price = 500 });
        await context.SaveChangesAsync();
        var action = await courts.GetCourts(new() { MinPrice = 200, MaxPrice = 400 });
        var result = Assert.IsType<PagedResponse<CourtSummaryDto>>(Assert.IsType<OkObjectResult>(action.Result).Value);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task DatePriceFilterUsesSpecificDayOverride()
    {
        context.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 1, DayOfWeek = Day(date), Price = 500 });
        await context.SaveChangesAsync();
        var action = await courts.GetCourts(new() { Date = date, MaxPrice = 200 });
        var result = Assert.IsType<PagedResponse<CourtSummaryDto>>(Assert.IsType<OkObjectResult>(action.Result).Value);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task PriceSummaryUsesSpecificDayOverride()
    {
        context.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 1, DayOfWeek = Day(date), Price = 500 });
        await context.SaveChangesAsync();
        var action = await courts.GetCourts(new() { Date = date, VenueId = 1 });
        var result = Assert.IsType<PagedResponse<CourtSummaryDto>>(Assert.IsType<OkObjectResult>(action.Result).Value);
        Assert.Equal(500, Assert.Single(result.Items).MinPrice);
    }

    [Fact]
    public async Task PriceSummaryUsesOnlyApplicableEffectivePrices()
    {
        context.CourtPrices.AddRange(
            new CourtPrice
            {
                CourtId = 1,
                TimeSlotId = 1,
                DayOfWeek = Day(date),
                Price = 500,
                EffectiveFrom = date.AddDays(1)
            },
            new CourtPrice
            {
                CourtId = 1,
                TimeSlotId = 1,
                DayOfWeek = Day(date),
                Price = 300,
                EffectiveFrom = date.AddDays(-1),
                EffectiveTo = date
            });
        await context.SaveChangesAsync();

        var action = await courts.GetCourts(new() { Date = date, VenueId = 1 });
        var result = Assert.IsType<PagedResponse<CourtSummaryDto>>(Assert.IsType<OkObjectResult>(action.Result).Value);
        var summary = Assert.Single(result.Items);

        Assert.Equal(300, summary.BasePrice);
        Assert.Equal(300, summary.PeakPrice);
    }

    [Fact]
    public async Task SavingSchedulePreservesExistingRowIdentity()
    {
        var originalId = context.CourtSchedules.Single().Id;
        Assert.IsType<NoContentResult>(await courts.UpdateCourtSchedule(1,
            [new() { DayOfWeek = date.DayOfWeek, OpenTime = TimeSpan.FromHours(5), CloseTime = TimeSpan.FromHours(23) }]));
        Assert.Equal(originalId, context.CourtSchedules.Single().Id);
        Assert.Equal(TimeSpan.FromHours(5), context.CourtSchedules.Single().OpenTime);
    }

    [Fact]
    public async Task CanSaveNonoverlappingPricePeriods()
    {
        Assert.IsType<NoContentResult>(await courts.UpdateCourtPrices(1,
            [new() { TimeSlotId = 1, Price = 10, EffectiveTo = date.AddDays(-1) },
             new() { TimeSlotId = 1, Price = 20, EffectiveFrom = date }]));
        Assert.Equal(2, context.CourtPrices.Count());
        var slots = Assert.IsType<List<CourtBaseSlotDto>>(Assert.IsType<OkObjectResult>(await courts.GetCourtBaseSlots(1, date)).Value);
        Assert.Equal(20, Assert.Single(slots).Price);
    }

    [Fact]
    public void MySqlCanTranslateCourtPriceSummary()
    {
        using var mysql = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=127.0.0.1;Database=module2_translation_only;User=unused;Password=unused;").Options);
        var projection = (System.Linq.Expressions.Expression<Func<Court, CourtSummaryDto>>)typeof(CourtsController)
            .GetMethod("Summary", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [date])!;
        var sql = mysql.Courts.Select(projection).OrderBy(court => court.MinPrice).Take(12).ToQueryString();
        Assert.Contains("court_prices", sql);
        Assert.Contains("effective_from", sql);
    }

    [Fact]
    public async Task InvalidDateAndPriceRangesReturnBadRequest()
    {
        Assert.IsType<BadRequestObjectResult>(await courts.GetAvailability(1, date.AddYears(-50)));
        Assert.IsType<BadRequestObjectResult>(await courts.GetCourtBaseSlots(1, null));
        Assert.IsType<BadRequestObjectResult>((await courts.GetCourts(new() { OnlyAvailable = true })).Result);
        Assert.IsType<BadRequestObjectResult>((await courts.GetCourts(new() { MinPrice = 100, MaxPrice = 10 })).Result);
    }

    [Fact]
    public void DtoValidationRejectsInvalidPaginationAndNegativePrices()
    {
        var invalidPage = new CourtQueryParameters { PageNumber = 0 };
        var negativePrice = new SetCourtPriceDto { TimeSlotId = 1, Price = -1 };
        Assert.False(Validator.TryValidateObject(invalidPage, new(invalidPage), new List<ValidationResult>(), true));
        Assert.False(Validator.TryValidateObject(negativePrice, new(negativePrice), new List<ValidationResult>(), true));
    }

    [Theory]
    [InlineData(nameof(TimeSlotsController.GetManagedTimeSlots))]
    [InlineData(nameof(TimeSlotsController.CreateTimeSlot))]
    [InlineData(nameof(TimeSlotsController.UpdateTimeSlot))]
    [InlineData(nameof(TimeSlotsController.DeactivateTimeSlot))]
    public async Task SharedTimeSlotMutationsRequireAdminOrOwner(string method)
    {
        var methodInfo = typeof(TimeSlotsController).GetMethod(method)!;
        Assert.True(methodInfo.GetCustomAttributes(typeof(AuthorizeAttribute), true).Any());

        var controller = new TimeSlotsController(context, usage);
        foreach (var role in new[] { "USER", "STAFF" })
        {
            AsUser(controller, 99, role);
            IActionResult? unprivilegedResult = method switch
            {
                nameof(TimeSlotsController.GetManagedTimeSlots) => (await controller.GetManagedTimeSlots()).Result,
                nameof(TimeSlotsController.CreateTimeSlot) => (await controller.CreateTimeSlot(new() { StartTime = TimeSpan.FromHours(11), EndTime = TimeSpan.FromHours(12) })).Result,
                nameof(TimeSlotsController.UpdateTimeSlot) => (await controller.UpdateTimeSlot(1, new() { StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) })).Result,
                nameof(TimeSlotsController.DeactivateTimeSlot) => await controller.DeactivateTimeSlot(1),
                _ => throw new ArgumentOutOfRangeException(nameof(method), method, null)
        };
        Assert.IsType<ForbidResult>(unprivilegedResult);
        }

        foreach (var role in new[] { "ADMIN", "OWNER" })
        {
            AsUser(controller, 1, role);
            IActionResult? adminResult = method switch
            {
                nameof(TimeSlotsController.GetManagedTimeSlots) => (await controller.GetManagedTimeSlots()).Result,
                nameof(TimeSlotsController.CreateTimeSlot) => (await controller.CreateTimeSlot(new() { StartTime = TimeSpan.FromHours(11), EndTime = TimeSpan.FromHours(12) })).Result,
                nameof(TimeSlotsController.UpdateTimeSlot) => (await controller.UpdateTimeSlot(1, new() { StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) })).Result,
                nameof(TimeSlotsController.DeactivateTimeSlot) => await controller.DeactivateTimeSlot(1),
                _ => throw new ArgumentOutOfRangeException(nameof(method), method, null)
        };
        Assert.IsNotType<ForbidResult>(adminResult);
        }
    }

    [Fact]
    public async Task TimeSlotMutationsWithoutAuthenticationReturnForbid()
    {
        var controller = new TimeSlotsController(context, usage);
        Assert.IsType<ForbidResult>((await controller.GetManagedTimeSlots()).Result);
        Assert.IsType<ForbidResult>((await controller.CreateTimeSlot(new() { StartTime = TimeSpan.FromHours(12), EndTime = TimeSpan.FromHours(13) })).Result);
        Assert.IsType<ForbidResult>((await controller.UpdateTimeSlot(1, new() { StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) })).Result);
        Assert.IsType<ForbidResult>(await controller.DeactivateTimeSlot(1));
    }

    [Fact]
    public async Task ReferencedSlotCannotChangeTimes()
    {
        var controller = new TimeSlotsController(context, usage);
        AsUser(controller, 1, "ADMIN");
        var action = await controller.UpdateTimeSlot(1, new() { StartTime = TimeSpan.FromHours(7), EndTime = TimeSpan.FromHours(8) });
        Assert.IsType<ConflictObjectResult>(action.Result);
        Assert.Equal(TimeSpan.FromHours(8), (await context.TimeSlots.FindAsync(1))!.StartTime);
    }

    [Fact]
    public async Task HistoricalSlotCannotBeDeactivated()
    {
        usage.SlotHistory = true;
        var controller = new TimeSlotsController(context, usage);
        AsUser(controller, 1, "ADMIN");
        Assert.IsType<ConflictObjectResult>(await controller.DeactivateTimeSlot(2));
    }

    [Fact]
    public async Task CanReactivateSlotWithoutOverlappingActiveSlot()
    {
        (await context.TimeSlots.FindAsync(2))!.Status = "INACTIVE";
        await context.SaveChangesAsync();
        var controller = new TimeSlotsController(context, usage);
        AsUser(controller, 1, "ADMIN");
        var result = await controller.UpdateTimeSlot(2, new() { StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(10), IsActive = true });
        Assert.IsType<OkObjectResult>(result.Result);
    }

    [Fact]
    public async Task SharedSlotsRejectDuplicatesButAllowDifferentDurationsAndMidnightEnd()
    {
        var controller = new TimeSlotsController(context, usage);
        AsUser(controller, 1, "OWNER");
        var duplicate = await controller.CreateTimeSlot(new() { StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) });
        Assert.IsType<ConflictObjectResult>(duplicate.Result);
        var differentDuration = await controller.CreateTimeSlot(new() { StartTime = TimeSpan.FromHours(8.5), EndTime = TimeSpan.FromHours(9.5) });
        Assert.IsType<CreatedAtActionResult>(differentDuration.Result);
        var midnight = await controller.CreateTimeSlot(new() { StartTime = TimeSpan.FromHours(23), EndTime = TimeSpan.FromHours(24) });
        Assert.IsType<CreatedAtActionResult>(midnight.Result);
    }

    [Fact]
    public async Task UnknownSlotHistoryPreventsModification()
    {
        usage.SlotHistory = null;
        var controller = new TimeSlotsController(context, usage);
        AsUser(controller, 1, "ADMIN");
        Assert.Equal(503, Assert.IsType<ObjectResult>(await controller.DeactivateTimeSlot(2)).StatusCode);
        Assert.Equal("ACTIVE", (await context.TimeSlots.FindAsync(2))!.Status);
    }

    [Fact]
    public async Task InactiveSlotStillReservesItsUniqueTimeRange()
    {
        (await context.TimeSlots.FindAsync(2))!.Status = "INACTIVE";
        context.TimeSlots.Add(new TimeSlot { Id = 3, StartTime = TimeSpan.FromHours(12), EndTime = TimeSpan.FromHours(13) });
        await context.SaveChangesAsync();
        var controller = new TimeSlotsController(context, usage);
        AsUser(controller, 1, "OWNER");
        Assert.IsType<ConflictObjectResult>((await controller.CreateTimeSlot(new()
            { StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(10) })).Result);
        Assert.IsType<ConflictObjectResult>((await controller.UpdateTimeSlot(3, new()
            { StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(10), IsActive = false })).Result);
    }

    [Fact]
    public async Task UnusedSlotCanChangeToAnOverlappingDuration()
    {
        var controller = new TimeSlotsController(context, usage);
        AsUser(controller, 1, "OWNER");
        Assert.IsType<OkObjectResult>((await controller.UpdateTimeSlot(2, new()
            { StartTime = TimeSpan.FromHours(8.5), EndTime = TimeSpan.FromHours(9.5), IsActive = true })).Result);
    }

    [Fact]
    public void MissingTimeAndPriceFieldsDoNotSilentlyBecomeZero()
    {
        Assert.Throws<System.Text.Json.JsonException>(() => System.Text.Json.JsonSerializer.Deserialize<CreateTimeSlotDto>("{\"EndTime\":\"09:00:00\"}"));
        Assert.Throws<System.Text.Json.JsonException>(() => System.Text.Json.JsonSerializer.Deserialize<SetCourtPriceDto>("{\"TimeSlotId\":1}"));
    }

    private static int Day(DateTime value) => value.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)value.DayOfWeek;
    private static void AsUser(ControllerBase controller, int id, string role) => controller.ControllerContext = new()
    {
        HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim(ClaimTypes.Role, role)], "test")) }
    };

    public void Dispose() => context.Dispose();

    private sealed class FakeUsage(AppDbContext context) : CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance)
    {
        public bool Known { get; set; } = true;
        public bool? SlotHistory { get; set; } = false;
        public IReadOnlyList<CourtReservation> Reservations { get; set; } = [];
        public override Task<CourtUsageResult> ReadAsync(int courtId, DateTime from, DateTime? until = null) => Task.FromResult(new CourtUsageResult(Known, Reservations));
        public override Task<bool?> HasSlotHistoryAsync(int slotId) => Task.FromResult(SlotHistory);
    }
}
