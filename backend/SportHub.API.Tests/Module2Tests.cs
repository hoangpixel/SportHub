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

    [Theory]
    [InlineData(null, null)]
    [InlineData(8, null)]
    [InlineData(22, 8)]
    [InlineData(8, 8)]
    public async Task CreatingCourtWithInvalidVenueHoursDoesNotPersistAnything(int? open, int? close)
    {
        var venue = (await context.Venues.FindAsync(1))!;
        venue.OpenTime = open.HasValue ? TimeSpan.FromHours(open.Value) : null;
        venue.CloseTime = close.HasValue ? TimeSpan.FromHours(close.Value) : null;
        await context.SaveChangesAsync();
        Assert.IsType<BadRequestObjectResult>(await courts.CreateCourt(new() { VenueId = 1, SportId = 1, Name = "New" }));
        Assert.Equal(2, await context.Courts.CountAsync());
        Assert.Single(await context.CourtSchedules.ToListAsync());
        Assert.Single(await context.CourtPrices.ToListAsync());
        Assert.Equal(2, await context.TimeSlots.CountAsync());
    }

    [Fact]
    public async Task CreatingCourtAddsSevenOpenDaysWithoutTimeSlotsOrPrices()
    {
        var venue = (await context.Venues.FindAsync(1))!;
        venue.OpenTime = TimeSpan.FromHours(6);
        venue.CloseTime = TimeSpan.FromHours(22);
        context.CourtPrices.RemoveRange(context.CourtPrices);
        context.TimeSlots.RemoveRange(context.TimeSlots);
        await context.SaveChangesAsync();
        var result = Assert.IsType<CreatedAtActionResult>(await courts.CreateCourt(new() { VenueId = 1, SportId = 1, Name = "New" }));
        var id = Assert.IsType<CourtSummaryDto>(result.Value).Id;
        var schedules = await context.CourtSchedules.Where(row => row.CourtId == id).OrderBy(row => row.DayOfWeek).ToListAsync();
        Assert.Equal(Enumerable.Range(1, 7), schedules.Select(row => row.DayOfWeek));
        Assert.All(schedules, row =>
        {
            Assert.True(row.IsActive);
            Assert.Equal(venue.OpenTime, row.OpenTime);
            Assert.Equal(venue.CloseTime, row.CloseTime);
        });
        Assert.Empty(await context.TimeSlots.ToListAsync());
        Assert.Empty(await context.CourtPrices.ToListAsync());
    }

    [Fact]
    public async Task LegacyInitializationRequiresValidHoursAndNeverOverwritesAnExistingSchedule()
    {
        context.CourtSchedules.RemoveRange(context.CourtSchedules);
        await context.SaveChangesAsync();
        Assert.IsType<BadRequestObjectResult>(await courts.UpdateCourtSchedule(1, [], initializeFromVenue: true));
        Assert.Empty(await context.CourtSchedules.ToListAsync());
        var venue = (await context.Venues.FindAsync(1))!;
        venue.OpenTime = TimeSpan.FromHours(6);
        venue.CloseTime = TimeSpan.FromHours(22);
        await context.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await courts.UpdateCourtSchedule(1, [], initializeFromVenue: true));
        Assert.Equal(7, await context.CourtSchedules.CountAsync());
        Assert.IsType<NoContentResult>(await courts.UpdateCourtSchedule(1, []));
        Assert.All(await context.CourtSchedules.ToListAsync(), row => Assert.False(row.IsActive));
        Assert.IsType<ConflictObjectResult>(await courts.UpdateCourtSchedule(1, [], initializeFromVenue: true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(42)]
    public async Task VenueHoursProtectBookingsAndMatchesAndPreserveCustomDays(int? matchId)
    {
        var venue = (await context.Venues.FindAsync(1))!;
        venue.OpenTime = TimeSpan.FromHours(6);
        venue.CloseTime = TimeSpan.FromHours(22);
        var inherited = await context.CourtSchedules.SingleAsync();
        var custom = new CourtSchedule { CourtId = 1, DayOfWeek = Day(date.AddDays(1)),
            OpenTime = inherited.OpenTime, CloseTime = inherited.CloseTime, UpdatedAt = DateTime.UtcNow };
        var closed = new CourtSchedule { CourtId = 1, DayOfWeek = Day(date.AddDays(2)),
            OpenTime = inherited.OpenTime, CloseTime = inherited.CloseTime, IsActive = false };
        context.CourtSchedules.AddRange(custom, closed);
        await context.SaveChangesAsync();
        var change = new UpdateVenueDto { Name = venue.Name, Address = venue.Address, IsActive = true,
            OpenTime = TimeSpan.FromHours(10), CloseTime = TimeSpan.FromHours(20) };
        usage.Reservations = [new(date.AddHours(8), date.AddHours(9), matchId)];
        Assert.IsType<ConflictObjectResult>(await venues.UpdateVenue(1, change));
        Assert.Equal(TimeSpan.FromHours(6), venue.OpenTime);
        Assert.Equal(TimeSpan.FromHours(6), inherited.OpenTime);
        usage.Reservations = [new(date.AddHours(10), date.AddHours(11), matchId)];
        Assert.IsType<NoContentResult>(await venues.UpdateVenue(1, change));
        Assert.Equal(TimeSpan.FromHours(10), inherited.OpenTime);
        Assert.Equal(TimeSpan.FromHours(6), custom.OpenTime);
        Assert.False(closed.IsActive);
        Assert.Equal(TimeSpan.FromHours(6), closed.OpenTime);
    }

    [Fact]
    public async Task GenerationWithoutPeakExplicitlyClearsPreviousConfiguration()
    {
        var existing = await context.CourtPrices.SingleAsync();
        existing.IsPeak = true;
        existing.PeakStartTime = TimeSpan.FromHours(8);
        existing.PeakEndTime = TimeSpan.FromHours(10);
        await context.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await courts.AutoGenerateCourtPrices(1, new() { DurationMinutes = 60, BasePrice = 100 }));
        context.ChangeTracker.Clear();
        Assert.All(await context.CourtPrices.ToListAsync(), price => {
            Assert.False(price.IsPeak);
            Assert.Null(price.PeakStartTime);
            Assert.Null(price.PeakEndTime);
        });
    }

    [Fact]
    public async Task CourtPriceShortcutUsesPersistedPeakInsteadOfEveningAssumption()
    {
        var price = await context.CourtPrices.SingleAsync();
        price.IsPeak = true;
        price.PeakStartTime = TimeSpan.FromHours(8);
        price.PeakEndTime = TimeSpan.FromHours(10);
        await context.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await courts.UpdateCourt(1, new() { Name = "Own court", BasePrice = 30, PeakPrice = 50 }));
        Assert.Equal(50, price.Price);
        Assert.True(price.IsPeak);
        Assert.Equal(TimeSpan.FromHours(8), price.PeakStartTime);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(90)]
    public async Task GeneratedPeakFlagsAndRangePersistEvenWithEqualPrices(int duration)
    {
        var schedule = await context.CourtSchedules.SingleAsync();
        schedule.OpenTime = TimeSpan.FromHours(20);
        schedule.CloseTime = TimeSpan.FromDays(1);
        await context.SaveChangesAsync();
        var request = new AutoGenerateCourtPricesDto { DurationMinutes = duration, BasePrice = 100, PeakPrice = 100,
            DayOfWeek = (int)date.DayOfWeek, PeakStartTime = TimeSpan.FromHours(21), PeakEndTime = TimeSpan.FromDays(1) };
        Assert.IsType<OkObjectResult>(await courts.AutoGenerateCourtPrices(1, request));
        context.ChangeTracker.Clear();
        var reloaded = Assert.IsAssignableFrom<IEnumerable<CourtPriceDto>>(
            Assert.IsType<OkObjectResult>(await courts.GetCourtPrices(1)).Value).Where(price => price.DayOfWeek == date.DayOfWeek).ToList();
        Assert.NotEmpty(reloaded);
        Assert.All(reloaded, price => {
            Assert.Equal(request.PeakStartTime, price.PeakStartTime);
            Assert.Equal(request.PeakEndTime, price.PeakEndTime);
            Assert.Equal(price.StartTime >= request.PeakStartTime, price.IsPeak);
        });
        foreach (var response in new[] { await courts.GetCourtBaseSlots(1, date), await courts.GetAvailability(1, date) })
        {
            var slots = Assert.IsType<List<CourtBaseSlotDto>>(Assert.IsType<OkObjectResult>(response).Value);
            Assert.All(slots, slot => {
                Assert.NotNull(slot.IsPeak);
                Assert.Equal(slot.StartTime >= request.PeakStartTime, slot.IsPeak);
                Assert.Equal(TimeSpan.FromDays(1), slot.PeakEndTime);
            });
            Assert.Contains(slots, slot => slot.IsPeak == true);
        }
        var json = System.Text.Json.JsonSerializer.SerializeToElement(reloaded, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        Assert.All(json.EnumerateArray(), row => Assert.True(row.TryGetProperty("isPeak", out _)));
    }

    [Fact]
    public async Task ManualPriceOnlyUpdatePreservesPeakMetadataAndCanExplicitlyConfigureLegacy()
    {
        var existing = await context.CourtPrices.SingleAsync();
        existing.IsPeak = true; existing.PeakStartTime = TimeSpan.FromHours(7); existing.PeakEndTime = TimeSpan.FromHours(9);
        await context.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await courts.UpdateCourtPrices(1, [new() { TimeSlotId = 1, Price = 0 }]));
        context.ChangeTracker.Clear();
        var saved = await context.CourtPrices.SingleAsync();
        Assert.True(saved.IsPeak); Assert.Equal(TimeSpan.FromHours(7), saved.PeakStartTime);
        Assert.Equal(TimeSpan.FromHours(9), saved.PeakEndTime); Assert.Equal(0, saved.Price);
        Assert.IsType<NoContentResult>(await courts.UpdateCourtPrices(1, [new() { TimeSlotId = 2, Price = 999, IsPeak = false }]));
        Assert.False((await context.CourtPrices.SingleAsync()).IsPeak);
    }

    [Theory]
    [InlineData(8, -1)]
    [InlineData(-1, 9)]
    [InlineData(10, 9)]
    [InlineData(9, 9)]
    [InlineData(8, 25)]
    public async Task InvalidManualPeakRangeNeverReplacesPrices(int start, int end)
    {
        Assert.IsType<BadRequestObjectResult>(await courts.UpdateCourtPrices(1, [new() { TimeSlotId = 1, Price = 200,
            PeakStartTime = start < 0 ? null : TimeSpan.FromHours(start), PeakEndTime = end < 0 ? null : TimeSpan.FromHours(end) }]));
        Assert.Equal(100, (await context.CourtPrices.SingleAsync()).Price);
    }

    [Fact]
    public async Task ManualPeakRangesRequireConsistentFlagsAndUnambiguousEffectivePeriods()
    {
        Assert.IsType<BadRequestObjectResult>(await courts.UpdateCourtPrices(1, [new() { TimeSlotId = 1, Price = 100,
            IsPeak = false, PeakStartTime = TimeSpan.FromHours(8), PeakEndTime = TimeSpan.FromHours(10) }]));
        var rows = new List<SetCourtPriceDto> {
            new() { TimeSlotId = 1, Price = 100, PeakStartTime = TimeSpan.FromHours(8), PeakEndTime = TimeSpan.FromHours(9),
                EffectiveFrom = date, EffectiveTo = date.AddDays(1) },
            new() { TimeSlotId = 2, Price = 100, PeakStartTime = TimeSpan.FromHours(9), PeakEndTime = TimeSpan.FromHours(10),
                EffectiveFrom = date.AddDays(1), EffectiveTo = date.AddDays(3) }
        };
        Assert.IsType<ConflictObjectResult>(await courts.UpdateCourtPrices(1, rows));
        Assert.Equal(100, (await context.CourtPrices.SingleAsync()).Price);
        rows[1].EffectiveFrom = date.AddDays(2);
        Assert.IsType<NoContentResult>(await courts.UpdateCourtPrices(1, rows));
        Assert.All(await context.CourtPrices.ToListAsync(), row => Assert.True(row.IsPeak));
    }

    [Fact]
    public async Task LegacyPeakIsReturnedAsUnknownAndIsNeverInferredFromPrice()
    {
        var prices = Assert.IsAssignableFrom<IEnumerable<CourtPriceDto>>(Assert.IsType<OkObjectResult>(await courts.GetCourtPrices(1)).Value);
        Assert.Null(Assert.Single(prices).IsPeak);
        var slots = Assert.IsType<List<CourtBaseSlotDto>>(Assert.IsType<OkObjectResult>(await courts.GetAvailability(1, date)).Value);
        Assert.Null(Assert.Single(slots).IsPeak);
        Assert.IsType<NoContentResult>(await courts.UpdateCourtPrices(1, [new() { TimeSlotId = 1, Price = 10000 }]));
        Assert.Null((await context.CourtPrices.SingleAsync()).IsPeak);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UpdatingCourtHonorsExplicitZeroAndPreservesOmittedPrice(bool updatePeak)
    {
        context.TimeSlots.Add(new TimeSlot { Id = 3, StartTime = TimeSpan.FromHours(18), EndTime = TimeSpan.FromHours(19) });
        context.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 3, Price = 200 });
        await context.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await courts.UpdateCourt(1, new() { Name = "Own court",
            BasePrice = updatePeak ? null : 0, PeakPrice = updatePeak ? 0 : null }));
        Assert.Equal(updatePeak ? 100 : 0, (await context.CourtPrices.SingleAsync(price => price.TimeSlotId == 1)).Price);
        Assert.Equal(updatePeak ? 0 : 200, (await context.CourtPrices.SingleAsync(price => price.TimeSlotId == 3)).Price);
        var invalid = new UpdateCourtDto { Name = "Court", BasePrice = -1 };
        Assert.False(Validator.TryValidateObject(invalid, new ValidationContext(invalid), new List<ValidationResult>(), true));
    }

    [Fact]
    public async Task CreatingCourtPreservesExplicitZeroPrice()
    {
        var venue = await context.Venues.FindAsync(1);
        venue!.OpenTime = TimeSpan.FromHours(6);
        venue.CloseTime = TimeSpan.FromHours(22);
        await context.SaveChangesAsync();
        var result = Assert.IsType<CreatedAtActionResult>(await courts.CreateCourt(new() {
            VenueId = 1, SportId = 1, Name = "Free court", BasePrice = 0, PeakPrice = 0 }));
        var created = Assert.IsType<CourtSummaryDto>(result.Value);
        var prices = await context.CourtPrices.Where(price => price.CourtId == created.Id).ToListAsync();
        Assert.NotEmpty(prices);
        Assert.All(prices, price => Assert.Equal(0m, price.Price));
    }

    [Theory]
    [InlineData(1440, 1, 17, 21)]
    [InlineData(0, 1, 17, 21)]
    [InlineData(-1, 1, 17, 21)]
    [InlineData(30, 7, 17, 21)]
    [InlineData(30, -1, 17, 21)]
    [InlineData(30, 1, 21, 17)]
    public async Task InvalidGenerationNeverDeletesExistingPrices(int duration, int day, int peakStart, int peakEnd)
    {
        var schedule = await context.CourtSchedules.SingleAsync();
        schedule.DayOfWeek = 1;
        await context.SaveChangesAsync();
        var result = await courts.AutoGenerateCourtPrices(1, new() { DurationMinutes = duration, DayOfWeek = day,
            BasePrice = 50, PeakStartTime = TimeSpan.FromHours(peakStart), PeakEndTime = TimeSpan.FromHours(peakEnd) });
        Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(100m, (await context.CourtPrices.SingleAsync()).Price);
        Assert.Equal(2, await context.TimeSlots.CountAsync());
    }

    [Fact]
    public async Task GenerationUsesSelectedDayAndPreservesZeroPrice()
    {
        (await context.CourtSchedules.SingleAsync()).DayOfWeek = 2;
        context.CourtSchedules.Add(new CourtSchedule { CourtId = 1, DayOfWeek = 1,
            OpenTime = TimeSpan.FromHours(17), CloseTime = TimeSpan.FromHours(18.5) });
        await context.SaveChangesAsync();
        var result = await courts.AutoGenerateCourtPrices(1, new() { DayOfWeek = 1, DurationMinutes = 90,
            BasePrice = 100, PeakPrice = 0, PeakStartTime = TimeSpan.FromHours(17), PeakEndTime = TimeSpan.FromHours(21) });
        Assert.IsType<OkObjectResult>(result);
        var price = await context.CourtPrices.Include(price => price.TimeSlot).SingleAsync(price => price.DayOfWeek == 1);
        Assert.Equal(0m, price.Price);
        Assert.Equal(TimeSpan.FromHours(17), price.TimeSlot!.StartTime);
        Assert.Equal(TimeSpan.FromMinutes(90), price.TimeSlot.EndTime - price.TimeSlot.StartTime);
    }

    [Fact]
    public async Task OtherOwnerCannotGeneratePricesOrDeactivateCourtOrVenue()
    {
        Assert.IsType<ForbidResult>(await courts.AutoGenerateCourtPrices(2, new() { DurationMinutes = 60, BasePrice = 10 }));
        Assert.IsType<ForbidResult>(await courts.ToggleCourtStatus(2, false));
        Assert.IsType<ForbidResult>(await venues.ToggleVenueStatus(2, false));
        Assert.NotEqual("INACTIVE", (await context.Courts.FindAsync(2))!.Status);
    }

    [Fact]
    public async Task PricePeriodsAllowDisjointRangesAndRejectOverlapsWithoutMutation()
    {
        var rows = new List<SetCourtPriceDto> {
            new() { TimeSlotId = 1, Price = 10, EffectiveFrom = date, EffectiveTo = date.AddDays(2) },
            new() { TimeSlotId = 1, Price = 20, EffectiveFrom = date.AddDays(3), EffectiveTo = date.AddDays(5) }
        };
        Assert.IsType<NoContentResult>(await courts.UpdateCourtPrices(1, rows));
        rows[1].EffectiveFrom = date.AddDays(2);
        Assert.IsType<ConflictObjectResult>(await courts.UpdateCourtPrices(1, rows));
        Assert.Equal(2, await context.CourtPrices.CountAsync());
        rows[1].EffectiveFrom = date.AddDays(6);
        Assert.IsType<BadRequestObjectResult>(await courts.UpdateCourtPrices(1, rows));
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
        Assert.IsType<ForbidResult>(await courts.AutoGenerateCourtPrices(2, new() {
            DurationMinutes = 30, BasePrice = 100, PeakPrice = 200,
            PeakStartTime = TimeSpan.FromHours(18), PeakEndTime = TimeSpan.FromDays(1) }));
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
        Assert.False(slots[0].IsPast);
        Assert.False(slots[0].IsOccupied);
        usage.Reservations = [new(date.AddHours(8.5), date.AddHours(9.5))];
        slots = Assert.IsType<List<CourtBaseSlotDto>>(Assert.IsType<OkObjectResult>(await courts.GetAvailability(1, date)).Value);
        Assert.False(Assert.Single(slots).IsAvailable);
        Assert.False(slots[0].IsPast);
        Assert.True(slots[0].IsOccupied);
    }

    [Fact]
    public async Task PastEmptySlotIsNotOccupied()
    {
        var pastDate = date.AddDays(-7);
        var slots = Assert.IsType<List<CourtBaseSlotDto>>(Assert.IsType<OkObjectResult>(await courts.GetAvailability(1, pastDate)).Value);
        var slot = Assert.Single(slots);
        Assert.True(slot.IsPast);
        Assert.False(slot.IsOccupied);
        Assert.False(slot.IsAvailable);
    }

    [Fact]
    public async Task PastOccupiedSlotRetainsOccupancy()
    {
        var pastDate = date.AddDays(-7);
        usage.Reservations = [new(pastDate.AddHours(8), pastDate.AddHours(9))];
        var slots = Assert.IsType<List<CourtBaseSlotDto>>(Assert.IsType<OkObjectResult>(await courts.GetAvailability(1, pastDate)).Value);
        var slot = Assert.Single(slots);
        Assert.True(slot.IsPast);
        Assert.True(slot.IsOccupied);
        Assert.False(slot.IsAvailable);
    }

    [Fact]
    public async Task CannotCloseVenueOrCourtWithFutureReservation()
    {
        usage.Reservations = [new(date.AddHours(8), date.AddHours(9))];
        Assert.IsType<ConflictObjectResult>(await courts.ToggleCourtStatus(1, false));
        Assert.IsType<ConflictObjectResult>(await venues.ToggleVenueStatus(1, false));
    }

    [Fact]
    public async Task OwnerCanDeleteInactiveVenueAndItsUnusedCourts()
    {
        var venue = await context.Venues.SingleAsync(item => item.Id == 1);
        venue.Status = "INACTIVE";
        await context.SaveChangesAsync();

        Assert.IsType<NoContentResult>(await venues.DeleteVenue(1));
        Assert.False(await context.Venues.AnyAsync(item => item.Id == 1));
        Assert.False(await context.Courts.AnyAsync(item => item.VenueId == 1));
        Assert.False(await context.CourtSchedules.AnyAsync(item => item.CourtId == 1));
        Assert.False(await context.CourtPrices.AnyAsync(item => item.CourtId == 1));
        Assert.IsType<NotFoundResult>(await venues.DeleteVenue(1));
    }

    [Fact]
    public async Task DeleteVenueRejectsOtherOwnersAndPreservesVenueWithCourtHistory()
    {
        Assert.IsType<ForbidResult>(await venues.DeleteVenue(2));
        usage.CourtHistory = true;

        Assert.IsType<ConflictObjectResult>(await venues.DeleteVenue(1));
        Assert.Equal("ACTIVE", await context.Venues.Where(item => item.Id == 1).Select(item => item.Status).SingleAsync());
        Assert.True(await context.Courts.AnyAsync(item => item.VenueId == 1));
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CourtDetailAndListsExposeTheConfiguredRecurringAvailability(bool enabled)
    {
        (await context.Courts.FindAsync(1))!.RecurringEnabled = enabled;
        await context.SaveChangesAsync();
        var detail = Assert.IsType<CourtDetailDto>(Assert.IsType<OkObjectResult>((await courts.GetCourt(1)).Result).Value);
        Assert.Equal(enabled, detail.RecurringEnabled);
        var page = Assert.IsType<PagedResponse<CourtSummaryDto>>(Assert.IsType<OkObjectResult>((await courts.GetCourts(new() { VenueId = 1 })).Result).Value);
        Assert.Equal(enabled, Assert.Single(page.Items).RecurringEnabled);
        var managed = Assert.IsAssignableFrom<IEnumerable<CourtSummaryDto>>(Assert.IsType<OkObjectResult>(await courts.GetManagedCourts(1)).Value);
        Assert.Equal(enabled, Assert.Single(managed).RecurringEnabled);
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
        Assert.Null(summary.PeakPrice);
        var configured = await context.CourtPrices.SingleAsync(price => price.Price == 300);
        configured.IsPeak = true;
        await context.SaveChangesAsync();
        action = await courts.GetCourts(new() { Date = date, VenueId = 1 });
        result = Assert.IsType<PagedResponse<CourtSummaryDto>>(Assert.IsType<OkObjectResult>(action.Result).Value);
        Assert.Equal(300, Assert.Single(result.Items).PeakPrice);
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
        Assert.IsType<BadRequestObjectResult>(await courts.GetAvailability(1, date.AddHours(1)));
        Assert.IsType<BadRequestObjectResult>(await courts.GetAvailability(1, null));
        Assert.IsType<BadRequestObjectResult>(await courts.GetAvailability(1, DateTime.MaxValue.Date));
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

    [Theory]
    [InlineData(nameof(TimeSlotsController.GetManagedTimeSlots))]
    [InlineData(nameof(TimeSlotsController.CreateTimeSlot))]
    [InlineData(nameof(TimeSlotsController.UpdateTimeSlot))]
    [InlineData(nameof(TimeSlotsController.DeactivateTimeSlot))]
    public void SharedTimeSlotManagementRequiresExplicitPermission(string method)
    {
        var attribute = Assert.Single(typeof(TimeSlotsController).GetMethod(method)!.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>());
        Assert.Equal(Permissions.ManageOwnCourts, attribute.Policy);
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
        public bool? CourtHistory { get; set; } = false;
        public bool? SlotHistory { get; set; } = false;
        public IReadOnlyList<CourtReservation> Reservations { get; set; } = [];
        public override Task<CourtUsageResult> ReadAsync(int courtId, DateTime from, DateTime? until = null) => Task.FromResult(new CourtUsageResult(Known, Reservations));
        public override Task<bool?> HasSlotHistoryAsync(int slotId) => Task.FromResult(SlotHistory);
        public override Task<bool?> HasCourtHistoryAsync(int courtId) => Task.FromResult(CourtHistory);
    }
}
