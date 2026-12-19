using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class CourtReservationTests : IDisposable
{
    private readonly AppDbContext context;
    private readonly Usage usage;
    private readonly Store store;
    private readonly CourtReservationsController controller;
    private readonly DateTime date = CourtUsageReader.LocalNow.Date.AddDays(1);

    public CourtReservationTests()
    {
        context = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        context.Users.Add(new User { Id = 1, Username = "customer", Profile = new() { Phone = "0901234567" } });
        context.Venues.Add(new Venue { Id = 1, OwnerId = 2, Name = "Venue", Address = "A" });
        context.Sports.Add(new Sport { Id = 1, Name = "Fixture Sport", Status = "ACTIVE" });
        context.Courts.Add(new Court { Id = 1, VenueId = 1, SportId = 1, Name = "Court" });
        context.TimeSlots.Add(new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) });
        context.CourtSchedules.Add(new CourtSchedule { CourtId = 1, DayOfWeek = date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek, OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(22) });
        context.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 1, Price = 100 });
        context.SaveChanges();
        usage = new(context);
        store = new(context);
        controller = new(context, usage, store) { ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1")], "test")) } } };
    }

    private ReserveCourtDto Request() => new() { Date = date, TimeSlotIds = [1], RequestId = Guid.NewGuid(), ExpectedTotal = 100 };

    [Fact]
    public async Task CreatesPendingBookingWithServerPriceSnapshot()
    {
        Assert.Equal(201, Assert.IsType<ObjectResult>(await controller.Reserve(1, Request())).StatusCode);
        Assert.Equal(100, Assert.Single(store.SavedSlots!).Price);
    }

    [Fact]
    public async Task PriceChangeRequiresReconfirmation()
    {
        var request = Request(); request.ExpectedTotal = 1;
        Assert.IsType<ConflictObjectResult>(await controller.Reserve(1, request));
        Assert.Null(store.SavedSlots);
    }

    [Fact]
    public async Task BookingOrMatchConflictPreventsInsert()
    {
        usage.Reservations = [new(date.AddHours(8.5), date.AddHours(10))];
        Assert.IsType<ConflictObjectResult>(await controller.Reserve(1, Request()));
        Assert.Null(store.SavedSlots);
    }

    [Fact]
    public async Task UnknownOccupancyPreventsInsert()
    {
        usage.Known = false;
        Assert.Equal(503, Assert.IsType<ObjectResult>(await controller.Reserve(1, Request())).StatusCode);
        Assert.Null(store.SavedSlots);
    }

    [Fact]
    public async Task DuplicateOrUnpricedSlotsAreRejected()
    {
        var duplicate = Request(); duplicate.TimeSlotIds = [1, 1];
        Assert.IsType<BadRequestObjectResult>(await controller.Reserve(1, duplicate));
        var unpriced = Request(); unpriced.TimeSlotIds = [2];
        Assert.IsType<ConflictObjectResult>(await controller.Reserve(1, unpriced));
        Assert.Null(store.SavedSlots);
    }

    [Fact]
    public async Task IdempotencyReturnsOriginalButRejectsDifferentRequest()
    {
        var request = Request();
        var first = Assert.IsType<ObjectResult>(await controller.Reserve(1, request));
        var second = Assert.IsType<OkObjectResult>(await controller.Reserve(1, request));
        Assert.Equal(first.Value, second.Value);
        request.Note = "different";
        Assert.IsType<ConflictObjectResult>(await controller.Reserve(1, request));
        Assert.Equal(1, store.Inserts);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(90)]
    public async Task OverlappingRealSlotsAreRejectedBeforePersistence(int duration)
    {
        context.TimeSlots.Add(new TimeSlot { Id = 2, StartTime = TimeSpan.FromHours(8.5), EndTime = TimeSpan.FromHours(8.5).Add(TimeSpan.FromMinutes(duration)) });
        context.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 2, Price = 200 });
        await context.SaveChangesAsync();
        var request = Request(); request.TimeSlotIds = [2, 1]; request.ExpectedTotal = 300;
        Assert.IsType<ConflictObjectResult>(await controller.Reserve(1, request));
        Assert.Equal(0, store.Inserts);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(90)]
    public async Task ContiguousSlotsAreSortedAndKeepServerPrices(int duration)
    {
        context.TimeSlots.Add(new TimeSlot { Id = 2, StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(9).Add(TimeSpan.FromMinutes(duration)) });
        context.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 2, Price = 0 });
        await context.SaveChangesAsync();
        var request = Request(); request.TimeSlotIds = [2, 1];
        Assert.Equal(201, Assert.IsType<ObjectResult>(await controller.Reserve(1, request)).StatusCode);
        Assert.Equal(new[] { 1, 2 }, store.SavedSlots!.Select(slot => slot.TimeSlotId));
        Assert.Equal(100, store.SavedSlots!.Sum(slot => slot.Price));
    }

    [Theory]
    [InlineData(8, 9, "INACTIVE")]
    [InlineData(9, 8, "ACTIVE")]
    [InlineData(8, 8, "ACTIVE")]
    [InlineData(-1, 9, "ACTIVE")]
    [InlineData(8, 25, "ACTIVE")]
    public async Task InactiveAndMalformedRealSlotsCannotBePersisted(int startHour, int endHour, string status)
    {
        var slot = (await context.TimeSlots.FindAsync(1))!;
        slot.StartTime = TimeSpan.FromHours(startHour); slot.EndTime = TimeSpan.FromHours(endHour); slot.Status = status;
        await context.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await controller.Reserve(1, Request()));
        Assert.Null(store.SavedSlots);
    }

    [Fact]
    public async Task PastTimeAndInactiveCourtCannotBeReserved()
    {
        var past = Request(); past.Date = date.AddDays(-7);
        Assert.IsType<ConflictObjectResult>(await controller.Reserve(1, past));
        (await context.Courts.FindAsync(1))!.Status = "MAINTENANCE";
        await context.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await controller.Reserve(1, Request()));
    }

    public void Dispose() => context.Dispose();

    private sealed class Usage(AppDbContext context) : CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance)
    {
        public bool Known { get; set; } = true;
        public IReadOnlyList<CourtReservation> Reservations { get; set; } = [];
        public override Task<CourtUsageResult> ReadAsync(int courtId, DateTime from, DateTime? until = null) => Task.FromResult(new CourtUsageResult(Known, Reservations));
    }

    private sealed class Store(AppDbContext context) : CourtBookingStore(context)
    {
        private ExistingCourtBooking? existing;
        public IReadOnlyList<CourtBaseSlotDto>? SavedSlots { get; private set; }
        public int Inserts { get; private set; }
        public override Task<ExistingCourtBooking?> FindAsync(string code) => Task.FromResult(existing);
        public override Task<CourtBookingReceipt> CreateAsync(int userId, int courtId, DateTime date, string code, string? note, IReadOnlyList<CourtBaseSlotDto> slots, BookingQuote? quote = null, string? contactPhone = null)
        {
            Inserts++;
            SavedSlots = slots;
            var receipt = new CourtBookingReceipt(1, code, "PENDING", slots.Sum(slot => slot.Price)) { ContactPhone = contactPhone };
            existing = new(receipt, userId, date, note, slots.Select(slot => slot.TimeSlotId).ToList(), courtId) { RequestVoucherCode = quote?.VoucherCode, RequestTotalAmount = receipt.TotalAmount };
            return Task.FromResult(receipt);
        }
    }
}
