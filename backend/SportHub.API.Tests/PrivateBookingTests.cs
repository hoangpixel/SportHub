using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MySql.Data.MySqlClient;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs.Booking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public class PrivateBookingTests
{
    private static AdminBookingsController AdminController(AppDbContext context, int actorId, bool canCreate = true, string role = "ADMIN")
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, actorId.ToString()),
            new(ClaimTypes.Role, role), new("permission", Permissions.ManageBookings)
        };
        if (canCreate) claims.Add(new("permission", Permissions.CreateBooking));
        return new(context, PendingBookingPolicy.Default)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new(new ClaimsIdentity(claims, "test")) } }
        };
    }

    [Fact]
    public async Task AdminCreationPersistsCustomerAndActorSeparatelyAndReplaysOnlyForSameActor()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var source = fixture.Request();
        var request = new AdminCreateBookingRequest
        {
            CustomerId = fixture.SecondUserId, CourtId = source.CourtId, Date = source.Date,
            TimeSlotIds = source.TimeSlotIds, RequestId = source.RequestId, ExpectedTotal = source.ExpectedTotal,
            Phone = "+84 901 234 567"
        };
        var controller = AdminController(context, fixture.FirstUserId);
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        var result = Assert.IsType<ObjectResult>(await controller.Create(request, writer));
        Assert.Equal(201, result.StatusCode);
        var receipt = Assert.IsType<CourtBookingReceipt>(result.Value);
        var stored = await context.Bookings.Include(booking => booking.BookingDetails).SingleAsync();
        Assert.Equal(fixture.SecondUserId, stored.UserId);
        Assert.Equal(fixture.FirstUserId, stored.CreatedByUserId);
        Assert.Equal(BookingStatus.Pending, stored.Status);
        Assert.Equal(390m, stored.TotalAmount);
        Assert.Equal("0901234567", stored.ContactPhone);
        Assert.Equal("0912345678", (await context.UserProfiles.SingleAsync(profile => profile.UserId == fixture.SecondUserId)).Phone);
        Assert.Equal(2, stored.BookingDetails.Count);
        Assert.Empty(await context.Payments.ToListAsync());
        Assert.Equal(fixture.SecondUserId, receipt.CustomerId);
        Assert.Equal(fixture.FirstUserId, receipt.CreatedByUserId);
        var replay = Assert.IsType<ObjectResult>(await controller.Create(request, writer));
        Assert.Equal(200, replay.StatusCode);
        Assert.Equal(receipt.Id, Assert.IsType<CourtBookingReceipt>(replay.Value).Id);
        var otherActor = AdminController(context, fixture.SecondUserId);
        Assert.Equal(409, Assert.IsType<ObjectResult>(await otherActor.Create(request, writer)).StatusCode);
        Assert.Single(await context.Bookings.ToListAsync());
    }

    [Fact]
    public async Task OwnerCreatesForCustomerOnlyWithinOwnedVenues()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var controller = AdminController(context, fixture.FirstUserId, role: "OWNER");
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        var source = fixture.Request();
        var request = new AdminCreateBookingRequest
        {
            CustomerId = fixture.SecondUserId, CourtId = source.CourtId, Date = source.Date,
            TimeSlotIds = source.TimeSlotIds, RequestId = source.RequestId, ExpectedTotal = source.ExpectedTotal
        };
        var otherCourt = new Court { Name = "Other owner's court", Venue = new Venue
            { OwnerId = fixture.SecondUserId, Name = "Other venue", Address = "Test" } };
        context.Courts.Add(otherCourt);
        await context.SaveChangesAsync();
        var options = Assert.IsType<OkObjectResult>(await controller.CreateOptions());
        var optionData = JsonSerializer.SerializeToElement(options.Value);
        Assert.Single(optionData.GetProperty("venues").EnumerateArray());
        var ownCourt = request.CourtId;
        request.CourtId = otherCourt.Id;
        Assert.IsType<NotFoundObjectResult>(await controller.Quote(request, writer));
        Assert.IsType<NotFoundObjectResult>(await controller.Create(request, writer));
        Assert.Empty(await context.Bookings.ToListAsync());
        request.CourtId = ownCourt;
        Assert.IsType<OkObjectResult>(await controller.Quote(request, writer));
        Assert.Equal(201, Assert.IsType<ObjectResult>(await controller.Create(request, writer)).StatusCode);
        var booking = await context.Bookings.SingleAsync();
        Assert.Equal(fixture.SecondUserId, booking.UserId);
        Assert.Equal(fixture.FirstUserId, booking.CreatedByUserId);
    }

    [Theory]
    [InlineData("USER")]
    [InlineData("STAFF")]
    public async Task OtherRolesCannotUseManagedCustomerCreation(string role)
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var controller = AdminController(context, fixture.FirstUserId, role: role);
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        Assert.IsType<ForbidResult>(await controller.CreateOptions());
        Assert.IsType<ForbidResult>(await controller.Quote(new(), writer));
        Assert.IsType<ForbidResult>(await controller.Create(new(), writer));
        Assert.Empty(await context.Bookings.ToListAsync());
    }

    [Fact]
    public async Task ReadOnlyAdminCannotSearchCustomersQuoteOrCreateForCustomer()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var controller = AdminController(context, fixture.FirstUserId, canCreate: false);
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        var listed = Assert.IsType<OkObjectResult>(await controller.List(new AdminBookingsQuery(), CancellationToken.None));
        var listData = JsonSerializer.SerializeToElement(listed.Value);
        Assert.False(listData.GetProperty("CanCreateForCustomer").GetBoolean());
        Assert.True(string.CompareOrdinal(listData.GetProperty("From").GetString(), listData.GetProperty("To").GetString()) <= 0);
        Assert.IsType<ForbidResult>(await controller.CreateOptions());
        Assert.IsType<ForbidResult>(await controller.Quote(new(), writer));
        Assert.IsType<ForbidResult>(await controller.Create(new(), writer));
        Assert.Empty(await context.Bookings.ToListAsync());
    }

    [Fact]
    public async Task AdminListCanShowTheNewestBookingBeforeLaterPlayDates()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var playDate = new DateTime(2026, 12, 7);
        context.Bookings.AddRange(Enumerable.Range(1, 20).Select(id =>
            new Booking { Id = id, UserId = fixture.SecondUserId, BookingDate = playDate.AddDays(1) }));
        context.Bookings.Add(new Booking { Id = 21, UserId = fixture.SecondUserId, BookingDate = playDate });
        await context.SaveChangesAsync();

        var controller = AdminController(context, fixture.FirstUserId);
        var query = new AdminBookingsQuery { DateFrom = new(2026, 12, 1), DateTo = new(2026, 12, 31) };
        var byPlayDate = Assert.IsType<OkObjectResult>(await controller.List(query, CancellationToken.None));
        var scheduledRows = JsonSerializer.SerializeToElement(byPlayDate.Value).GetProperty("Items");
        Assert.DoesNotContain(scheduledRows.EnumerateArray(), item => item.GetProperty("Id").GetInt32() == 21);

        query.NewestFirst = true;
        var newestFirst = Assert.IsType<OkObjectResult>(await controller.List(query, CancellationToken.None));
        var newestRows = JsonSerializer.SerializeToElement(newestFirst.Value).GetProperty("Items");
        Assert.Equal(Enumerable.Range(2, 20).Reverse(), newestRows.EnumerateArray().Select(item => item.GetProperty("Id").GetInt32()));
    }

    [Fact]
    public async Task AdminCreationRejectsStaleTotalAndInactiveCustomerWithoutWriting()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var source = fixture.Request();
        var request = new AdminCreateBookingRequest
        {
            CustomerId = fixture.SecondUserId, CourtId = source.CourtId, Date = source.Date,
            TimeSlotIds = source.TimeSlotIds, RequestId = source.RequestId, ExpectedTotal = 1
        };
        var controller = AdminController(context, fixture.FirstUserId);
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        Assert.Equal(409, Assert.IsType<ObjectResult>(await controller.Create(request, writer)).StatusCode);
        request.ExpectedTotal = null;
        Assert.IsType<BadRequestObjectResult>(await controller.Create(request, writer));
        request.ExpectedTotal = 390;
        (await context.Users.SingleAsync(user => user.Id == fixture.SecondUserId)).Status = UserStatus.Inactive;
        await context.SaveChangesAsync();
        Assert.Equal(403, Assert.IsType<ObjectResult>(await controller.Create(request, writer)).StatusCode);
        Assert.Empty(await context.Bookings.ToListAsync());
        Assert.Empty(await context.BookingDetails.ToListAsync());
    }

    [Fact]
    public async Task AdminAndCustomerRacingUseTheSameCourtLockAndOnlyOneBookingIsCreated()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var source = fixture.Request();
        var request = new AdminCreateBookingRequest
        {
            CustomerId = fixture.SecondUserId, CourtId = source.CourtId, Date = source.Date,
            TimeSlotIds = source.TimeSlotIds, RequestId = Guid.NewGuid(), ExpectedTotal = source.ExpectedTotal
        };
        var controller = AdminController(context, fixture.FirstUserId);
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        var adminTask = controller.Create(request, writer);
        var customerTask = fixture.SubmitAsync(false, fixture.FirstUserId, source);
        await Task.WhenAll(adminTask, customerTask);
        var codes = new[] { Assert.IsType<ObjectResult>(await adminTask).StatusCode!.Value, (await customerTask).Status }.Order().ToArray();
        Assert.Equal(new[] { 201, 409 }, codes);
        Assert.Single(await context.Bookings.ToListAsync());
    }

    private sealed class CheckInClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(CourtUsageReader.LocalNow.Date.AddHours(-7).AddMinutes(-1), TimeSpan.Zero);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BothApisPersistMultipleSlotsWithServerPrices(bool venueApi)
    {
        await using var fixture = await Fixture.CreateAsync();
        await CheckPricesAsync(fixture, venueApi);
    }

    [Fact]
    public async Task TwoCustomersRacingAcrossApisGetOneBooking()
    {
        await using var fixture = await Fixture.CreateAsync();
        await CheckRaceAsync(fixture);
    }

    [Theory]
    [InlineData(false, 8, 9.5, "ACTIVE")]
    [InlineData(true, 8, 9.5, "ACTIVE")]
    [InlineData(false, 8, 9, "INACTIVE")]
    [InlineData(true, 8, 9, "INACTIVE")]
    [InlineData(false, 8, 8, "ACTIVE")]
    [InlineData(true, 8, 8, "ACTIVE")]
    [InlineData(false, -1, 9, "ACTIVE")]
    [InlineData(true, -1, 9, "ACTIVE")]
    [InlineData(false, 8, 25, "ACTIVE")]
    [InlineData(true, 8, 25, "ACTIVE")]
    public async Task BothApisRejectMalformedOrOverlappingConfiguredSlots(bool venueApi, double startHour, double endHour, string status)
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var slot = await context.TimeSlots.SingleAsync(item => item.Id == fixture.SlotIds[0]);
        slot.StartTime = TimeSpan.FromHours(startHour);
        slot.EndTime = TimeSpan.FromHours(endHour);
        slot.Status = status;
        await context.SaveChangesAsync();
        Assert.Equal(409, (await fixture.SubmitAsync(venueApi, fixture.FirstUserId, fixture.Request())).Status);
        Assert.Empty(await context.Bookings.ToListAsync());
        Assert.Empty(await context.BookingDetails.ToListAsync());
    }

    [Fact]
    public async Task RepeatedConfirmationAcrossApisReturnsSamePersistedBooking()
    {
        await using var fixture = await Fixture.CreateAsync();
        await CheckReplayAsync(fixture);
    }

    [Fact]
    public async Task MatchAndUnknownOccupancyFailClosed()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var usage = new FakeExternalUsage(context) { Reservations = [new(fixture.Date.AddHours(8.5), fixture.Date.AddHours(10))] };
        var writer = new PrivateBookingWriter(context, usage, new(context));
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => writer.CreateAsync(fixture.FirstUserId, fixture.Request()))).StatusCode);
        usage.Known = false;
        Assert.Equal(503, (await Assert.ThrowsAsync<BookingRequestException>(() => writer.CreateAsync(fixture.FirstUserId, fixture.Request()))).StatusCode);
        Assert.Empty(await context.Bookings.ToListAsync());
    }

    [Fact]
    public async Task ReusedKeyCannotChangeUserOrPayloadButPriceChangesDoNotDuplicate()
    {
        await using var fixture = await Fixture.CreateAsync();
        var request = fixture.Request();
        var first = await fixture.SubmitAsync(false, fixture.FirstUserId, request);
        Assert.Equal(201, first.Status);
        Assert.Equal(409, (await fixture.SubmitAsync(true, fixture.SecondUserId, request)).Status);
        var changed = fixture.Request(request.RequestId); changed.Note = "different";
        Assert.Equal(409, (await fixture.SubmitAsync(false, fixture.FirstUserId, changed)).Status);
        await using var context = fixture.Context();
        (await context.CourtPrices.FirstAsync(price => price.CourtId == fixture.CourtId)).Price = 999;
        await context.SaveChangesAsync();
        Assert.Equal(first.Id, (await fixture.SubmitAsync(true, fixture.FirstUserId, request)).Id);
        Assert.Single(await context.Bookings.ToListAsync());
    }

    [Fact]
    public async Task CancelledAndRejectedBookingsReleaseSlotsAndHistoryUsesEfSchema()
    {
        await using var fixture = await Fixture.CreateAsync();
        await fixture.SubmitAsync(false, fixture.FirstUserId, fixture.Request());
        await using var context = fixture.Context();
        var usage = new FakeExternalUsage(context);
        Assert.Equal(2, (await usage.ReadAsync(fixture.CourtId, fixture.Date, fixture.Date.AddDays(1))).Reservations.Count);
        var booking = await context.Bookings.SingleAsync();
        booking.Status = BookingStatus.Cancelled;
        await context.SaveChangesAsync();
        Assert.Empty((await usage.ReadAsync(fixture.CourtId, fixture.Date)).Reservations);
        booking.Status = BookingStatus.Rejected;
        await context.SaveChangesAsync();
        Assert.Empty((await usage.ReadAsync(fixture.CourtId, fixture.Date)).Reservations);
        Assert.True(await usage.HasSlotHistoryAsync(fixture.SlotIds[0]));
        Assert.True(await usage.HasCourtHistoryAsync(fixture.CourtId));
    }

    [Fact]
    public async Task BadSlotsPriceAndRequestIdentityCannotWrite()
    {
        await using var fixture = await Fixture.CreateAsync();
        var duplicate = fixture.Request(); duplicate.TimeSlotIds = [fixture.SlotIds[0], fixture.SlotIds[0]];
        Assert.Equal(400, (await fixture.SubmitAsync(false, fixture.FirstUserId, duplicate)).Status);
        var noKey = fixture.Request(); noKey.RequestId = Guid.Empty;
        Assert.Equal(400, (await fixture.SubmitAsync(true, fixture.FirstUserId, noKey)).Status);
        var unpriced = fixture.Request(); unpriced.TimeSlotIds = [int.MaxValue];
        Assert.Equal(409, (await fixture.SubmitAsync(false, fixture.FirstUserId, unpriced)).Status);
        var stale = fixture.Request(); stale.ExpectedTotal = 0;
        Assert.Equal(409, (await fixture.SubmitAsync(true, fixture.FirstUserId, stale)).Status);
        var notMidnight = fixture.Request(); notMidnight.Date = fixture.Date.AddHours(1);
        Assert.Equal(400, (await fixture.SubmitAsync(false, fixture.FirstUserId, notMidnight)).Status);
        await using var context = fixture.Context();
        Assert.Empty(await context.Bookings.ToListAsync());
    }

    [Fact]
    public async Task BookingIdentityComesFromAuthenticatedClaimsAndInactiveUsersCannotWrite()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var usage = new FakeExternalUsage(context);
        var service = new BookingService(context, usage, new(context, usage, new(context)));
        var controller = new BookingController(service, new(context, usage, new(context))) { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
        Assert.IsType<ForbidResult>(await controller.CreateBooking(fixture.Request()));
        Assert.Equal("CREATE_BOOKING", typeof(BookingController).GetMethod(nameof(BookingController.CreateBooking))!
            .GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>().Single().Policy);
        (await context.Users.FindAsync(fixture.SecondUserId))!.Status = UserStatus.Inactive;
        await context.SaveChangesAsync();
        Assert.Equal(403, (await fixture.SubmitAsync(false, fixture.SecondUserId, fixture.Request())).Status);
        Assert.Equal(201, (await fixture.SubmitAsync(false, fixture.FirstUserId, fixture.Request())).Status);
        Assert.Equal(fixture.FirstUserId, (await context.Bookings.AsNoTracking().SingleAsync()).UserId);
    }

    [Fact]
    public async Task HttpJwtPolicyAndBothCreationContractsUseTheSameBooking()
    {
        await using var fixture = await Fixture.CreateAsync();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddControllers().AddApplicationPart(typeof(BookingController).Assembly);
        builder.Services.AddScoped(_ => fixture.Context());
        builder.Services.AddScoped<CourtUsageReader, FakeExternalUsage>();
        builder.Services.AddScoped<CourtBookingStore>();
        builder.Services.AddScoped<PrivateBookingWriter>();
        builder.Services.AddScoped<IBookingService, BookingService>();
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes("uc07-test-only-signing-key-32-bytes-minimum"));
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = false, ValidateAudience = false, IssuerSigningKey = key, ClockSkew = TimeSpan.Zero
            });
        builder.Services.AddAuthorization(options => options.AddPolicy(Permissions.CreateBooking,
            policy => policy.RequireAuthenticatedUser().RequireClaim("permission", Permissions.CreateBooking)));
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            var request = fixture.Request();
            using var anonymous = await client.PostAsJsonAsync("/api/bookings", request);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
            string Token(bool permission)
            {
                var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, fixture.SecondUserId.ToString()) };
                if (permission) claims.Add(new("permission", Permissions.CreateBooking));
                return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(claims: claims,
                    expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new(key, SecurityAlgorithms.HmacSha256)));
            }
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(false));
            using var forbidden = await client.PostAsJsonAsync("/api/bookings", request);
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Token(true));
            using var quoted = await client.PostAsJsonAsync("/api/bookings/quote", request);
            Assert.Equal(HttpStatusCode.OK, quoted.StatusCode);
            Assert.Equal(390m, (await quoted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("subtotal").GetDecimal());
            using var created = await client.PostAsJsonAsync("/api/bookings", request);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            var first = await created.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(fixture.SecondUserId, first.GetProperty("userId").GetInt32());
            Assert.Equal("PENDING", first.GetProperty("status").GetString());
            Assert.Equal(390m, first.GetProperty("totalAmount").GetDecimal());
            using var replay = await client.PostAsJsonAsync($"/api/courts/{fixture.CourtId}/reservations", request);
            Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
            var second = await replay.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(first.GetProperty("id").GetInt32(), second.GetProperty("id").GetInt32());
            using var occupied = await client.GetAsync($"/api/courts/{fixture.CourtId}/availability?date={fixture.Date:yyyy-MM-dd}");
            occupied.EnsureSuccessStatusCode();
            var slots = await occupied.Content.ReadFromJsonAsync<JsonElement>();
            Assert.All(slots.EnumerateArray(), slot => Assert.False(slot.GetProperty("isAvailable").GetBoolean()));
        }
        finally
        {
            await app.StopAsync();
        }
    }

    [Fact]
    public async Task EfStoreTransitionsAndCheckInLookupUseTheSameBooking()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var slot = await context.TimeSlots.FindAsync(fixture.SlotIds[0]);
        slot!.StartTime = TimeSpan.Zero;
        slot.EndTime = TimeSpan.FromDays(1);
        await context.SaveChangesAsync();
        var policy = new PendingBookingPolicy(new CheckInClock(), new());
        var store = new CourtBookingStore(context, policy);
        var receipt = await store.CreateAsync(fixture.FirstUserId, fixture.CourtId, CourtUsageReader.LocalNow.Date,
            "SH" + Guid.NewGuid().ToString("N"), "check-in", [new() { TimeSlotId = slot.Id, StartTime = slot.StartTime, EndTime = slot.EndTime, Price = 140 }]);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => store.TransitionAsync(receipt.Id, "CONFIRMED"))).StatusCode);
        var paidBooking = (await context.Bookings.FindAsync(receipt.Id))!;
        paidBooking.Status = BookingStatus.Confirmed;
        context.Payments.Add(new Payment { BookingId = receipt.Id, Amount = receipt.TotalAmount,
            Status = PaymentStatus.Success, IsMock = true, PaidAt = policy.UtcNow });
        await context.SaveChangesAsync();
        Assert.Single(await context.Payments.Where(payment => payment.BookingId == receipt.Id && payment.Status == PaymentStatus.Success).ToListAsync());
        Assert.False(await store.TransitionAsync(receipt.Id, "REJECTED"));
        var current = await new FakeExternalUsage(context).FindCurrentBookingAsync(fixture.CourtId, receipt.BookingCode);
        Assert.True(current.IsKnown);
        Assert.Equal((await context.BookingDetails.SingleAsync()).Id, current.Booking!.DetailId);
        Assert.Equal("CONFIRMED", (await store.FindAsync(receipt.BookingCode))!.Receipt.Status);
    }

    [PrivateBookingMySqlFact]
    public async Task MySqlMultiSlotRaceAndReplayOnExistingDisposableDatabase()
    {
        var connection = Environment.GetEnvironmentVariable("SPORTHUB_UC07_TEST_MYSQL")!;
        Assert.StartsWith("sporthub_uc07_verify_", new MySqlConnectionStringBuilder(connection).Database);
        await using var fixture = await Fixture.CreateAsync(connection);
        await CheckPricesAsync(fixture, false);
        await CancelFixtureHoldsAsync(fixture);
        fixture.Date = fixture.Date.AddDays(7);
        await CheckPricesAsync(fixture, true);
        await CancelFixtureHoldsAsync(fixture);
        fixture.Date = fixture.Date.AddDays(7);
        await CheckRaceAsync(fixture);
        await CancelFixtureHoldsAsync(fixture);
        fixture.Date = fixture.Date.AddDays(7);
        await CheckReplayAsync(fixture);
    }

    private static async Task CancelFixtureHoldsAsync(Fixture fixture)
    {
        await using var db = fixture.Context();
        var holds = await db.Bookings.Where(b => (b.UserId == fixture.FirstUserId || b.UserId == fixture.SecondUserId)
            && b.Status == BookingStatus.Pending).ToListAsync();
        foreach (var hold in holds) await new PendingBookingService(db, PendingBookingPolicy.Default).CancelAsync(hold.UserId!.Value, hold.Id);
    }

    [Fact]
    public async Task SameAccountRacingDifferentCourtsHasOneHoldAndCanBookAfterCancelAndExpiry()
    {
        await using var fixture = await Fixture.CreateAsync();
        await CheckAccountHoldRaceAsync(fixture);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("123")]
    public async Task PersonalBookingRequiresAValidProfilePhone(string? phone)
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Context();
        (await db.UserProfiles.SingleAsync(p => p.UserId == fixture.FirstUserId)).Phone = phone; await db.SaveChangesAsync();
        var writer = new PrivateBookingWriter(db, new FakeExternalUsage(db), new(db));
        var failure = await Assert.ThrowsAsync<BookingRequestException>(() => writer.CreateAsync(fixture.FirstUserId, fixture.Request()));
        Assert.Equal(400, failure.StatusCode); Assert.Empty(await db.Bookings.ToListAsync());
    }

    [Fact]
    public async Task RequestPhoneIsAcceptedWhenProfilePhoneIsEmpty()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Context();
        (await db.UserProfiles.SingleAsync(profile => profile.UserId == fixture.FirstUserId)).Phone = null;
        await db.SaveChangesAsync();
        var writer = new PrivateBookingWriter(db, new FakeExternalUsage(db), new(db));
        var request = fixture.Request();
        request.Phone = "+84 901 234 567";
        var created = await writer.CreateAsync(fixture.FirstUserId, request);
        Assert.Equal("0901234567", created.Receipt.ContactPhone);
        Assert.Equal("0901234567", (await db.Bookings.SingleAsync()).ContactPhone);
        Assert.Null((await db.UserProfiles.SingleAsync(profile => profile.UserId == fixture.FirstUserId)).Phone);
    }

    [Fact]
    public async Task RequestPhoneOverridesProfileAndIsIdempotentByNormalizedPhone()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Context();
        var writer = new PrivateBookingWriter(db, new FakeExternalUsage(db), new(db));
        var request = fixture.Request();
        request.Phone = "+84 901 234 567";
        var created = await writer.CreateAsync(fixture.FirstUserId, request);
        Assert.Equal("0901234567", created.Receipt.ContactPhone);
        Assert.Equal("0901234567", (await db.UserProfiles.SingleAsync(profile => profile.UserId == fixture.FirstUserId)).Phone);
        Assert.Equal("0901234567", (await db.Bookings.SingleAsync()).ContactPhone);

        var replay = await writer.CreateAsync(fixture.FirstUserId, request);
        Assert.True(replay.Replayed);
        Assert.Equal(created.Receipt.Id, replay.Receipt.Id);
        request.Phone = "093 123 4567";
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => writer.CreateAsync(fixture.FirstUserId, request))).StatusCode);
        Assert.Single(await db.Bookings.ToListAsync());
        Assert.Equal("0901234567", (await db.UserProfiles.SingleAsync(profile => profile.UserId == fixture.FirstUserId)).Phone);
    }

    [Fact]
    public async Task ProfilePhoneIsUsedWhenRequestPhoneIsOmitted()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Context();
        (await db.UserProfiles.SingleAsync(profile => profile.UserId == fixture.FirstUserId)).Phone = "+84 901 234 567";
        await db.SaveChangesAsync();
        var writer = new PrivateBookingWriter(db, new FakeExternalUsage(db), new(db));
        var result = await writer.CreateAsync(fixture.FirstUserId, fixture.Request());
        Assert.Equal("0901234567", result.Receipt.ContactPhone);
        Assert.Equal("+84 901 234 567", (await db.UserProfiles.SingleAsync(profile => profile.UserId == fixture.FirstUserId)).Phone);
    }

    [Theory]
    [InlineData("")]
    [InlineData("123")]
    public async Task InvalidProvidedPhoneIsRejectedWithoutProfileFallback(string phone)
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var db = fixture.Context();
        var writer = new PrivateBookingWriter(db, new FakeExternalUsage(db), new(db));
        var request = fixture.Request();
        request.Phone = phone;
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() =>
            writer.CreateAsync(fixture.FirstUserId, request))).StatusCode);
        Assert.Empty(await db.Bookings.ToListAsync());
        Assert.Equal("0901234567", (await db.UserProfiles.SingleAsync(profile => profile.UserId == fixture.FirstUserId)).Phone);
    }

    [Fact]
    public void OpenPlayRequestBindsTheJsonPhoneProperty()
    {
        var request = JsonSerializer.Deserialize<CreateOpenPlayRequest>(
            """{"phone":"+84 901 234 567","initialPlayers":3}""", new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal("+84 901 234 567", request!.Phone);
        Assert.Equal(3, request.InitialPlayers);
    }

    [Fact]
    public async Task OpenPlayCreationUsesPendingBookingFlowAndAddsTheHost()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        var options = new OpenPlayBookingOptions("Cuối tuần", "Mọi trình độ", 2, 4, fixture.Date.AddHours(7));

        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() =>
            writer.CreateAsync(fixture.FirstUserId, fixture.Request(), openPlay: options with { Level = "Không hợp lệ" }))).StatusCode);
        Assert.Empty(await context.Bookings.ToListAsync());

        var request = fixture.Request();
        request.Phone = "+84 901 234 567";
        var result = await writer.CreateAsync(fixture.FirstUserId, request, openPlay: options);
        var booking = await context.Bookings.Include(item => item.BookingDetails)
            .Include(item => item.Participants).SingleAsync();

        Assert.Equal("OPEN_PLAY", booking.BookingType);
        Assert.Equal("0901234567", booking.ContactPhone);
        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Equal(390m, booking.TotalAmount);
        Assert.Equal("Cuối tuần", booking.OpenPlayTitle);
        Assert.Equal("Mọi trình độ", booking.OpenPlayLevel);
        Assert.Equal(2, booking.MinPlayers);
        Assert.Equal(4, booking.MaxPlayers);
        var host = Assert.Single(booking.Participants);
        Assert.Equal(fixture.FirstUserId, host.UserId);
        Assert.Equal("JOINED", host.Status);
        Assert.Equal(booking.Id, result.Receipt.Id);
        Assert.Empty(await context.Payments.ToListAsync());
    }

    [Fact]
    public async Task OpenPlayCreationPreallocatesSlotsAndReplaysTheSameGroupRequest()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        var request = fixture.Request();
        request.Phone = "+84 901 234 567";
        var options = new OpenPlayBookingOptions("Cuối tuần", "Mọi trình độ", 2, 4,
            fixture.Date.AddHours(7), InitialPlayers: 3);

        var created = await writer.CreateAsync(fixture.FirstUserId, request, openPlay: options);
        var replay = await writer.CreateAsync(fixture.FirstUserId, request, openPlay: options);
        var booking = await context.Bookings.Include(item => item.Participants).SingleAsync();

        Assert.True(replay.Replayed);
        Assert.Equal(created.Receipt.Id, replay.Receipt.Id);
        Assert.Equal(3, booking.Participants.Count);
        Assert.Single(booking.Participants, participant => participant.UserId == fixture.FirstUserId);
        var companions = booking.Participants.Where(participant => participant.UserId == null).ToList();
        Assert.Equal(2, companions.Count);
        Assert.All(companions, participant =>
        {
            Assert.Equal(fixture.FirstUserId, participant.AddedByUserId);
            Assert.Equal("0901234567", participant.GuestPhone);
            Assert.Equal("JOINED", participant.Status);
        });
    }

    [Fact]
    public async Task CurrentHoldEndpointUsesAuthenticatedOwnerAndCreateConflictReturnsItsId()
    {
        await using var fixture = await Fixture.CreateAsync();
        var created = await fixture.SubmitAsync(false, fixture.FirstUserId, fixture.Request());
        await using var db = fixture.Context();
        var usage = new FakeExternalUsage(db);
        var writer = new PrivateBookingWriter(db, usage, new(db));
        BookingController Controller(int userId) => new(new BookingService(db, usage, writer), writer)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { User = new(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test")) } }
        };
        var own = Assert.IsType<OkObjectResult>(await Controller(fixture.FirstUserId).CurrentPersonalHold());
        Assert.Equal(created.Id, JsonSerializer.SerializeToElement(own.Value).GetProperty("bookingId").GetInt32());
        var other = Assert.IsType<OkObjectResult>(await Controller(fixture.SecondUserId).CurrentPersonalHold());
        Assert.Equal(JsonValueKind.Null, JsonSerializer.SerializeToElement(other.Value).GetProperty("bookingId").ValueKind);
        var conflict = Assert.IsType<ObjectResult>(await Controller(fixture.FirstUserId).CreateBooking(fixture.Request()));
        Assert.Equal(409, conflict.StatusCode);
        Assert.Equal(created.Id, JsonSerializer.SerializeToElement(conflict.Value).GetProperty("pendingBookingId").GetInt32());
        var selfCreated = await Assert.ThrowsAsync<BookingRequestException>(() => writer.CreateAsync(fixture.FirstUserId, fixture.Request(), fixture.FirstUserId));
        Assert.Equal(created.Id, selfCreated.PendingBookingId);
        Assert.Equal(1, await db.Bookings.CountAsync());
    }

    [PrivateBookingMySqlFact]
    public async Task MySqlSameAccountDifferentCourtsSerializesAcrossIndependentContexts()
    {
        var connection = Environment.GetEnvironmentVariable("SPORTHUB_UC07_TEST_MYSQL")!;
        Assert.StartsWith("sporthub_uc07_verify_", new MySqlConnectionStringBuilder(connection).Database);
        await using var fixture = await Fixture.CreateAsync(connection, ensureSchema: true);
        await CheckAccountHoldRaceAsync(fixture);
    }

    private static async Task CheckAccountHoldRaceAsync(Fixture fixture)
    {
        int otherCourtId;
        await using (var seed = fixture.Context())
        {
            var source = await seed.Courts.SingleAsync(c => c.Id == fixture.CourtId);
            var second = new Court { Name = "Account hold court 2", VenueId = source.VenueId, SportId = source.SportId };
            seed.Courts.Add(second);
            var schedules = await seed.CourtSchedules.Where(s => s.CourtId == fixture.CourtId).AsNoTracking().ToListAsync();
            foreach (var schedule in schedules) seed.CourtSchedules.Add(new() { Court = second, DayOfWeek = schedule.DayOfWeek,
                OpenTime = schedule.OpenTime, CloseTime = schedule.CloseTime });
            var prices = await seed.CourtPrices.Where(p => p.CourtId == fixture.CourtId).AsNoTracking().ToListAsync();
            foreach (var price in prices) seed.CourtPrices.Add(new() { Court = second, TimeSlotId = price.TimeSlotId, Price = price.Price,
                DayOfWeek = price.DayOfWeek });
            await seed.SaveChangesAsync(); otherCourtId = second.Id;
        }
        var a = fixture.Request(); var b = fixture.Request(); b.CourtId = otherCourtId;
        async Task<(bool Created, int Id)> Submit(CreateBookingRequest request)
        {
            await using var db = fixture.Context();
            // Real booking reads/transactions, only external match sources are stubbed.
            CourtUsageReader usage = new FakeExternalUsage(db);
            var writer = new PrivateBookingWriter(db, usage, new(db));
            try { return (true, (await writer.CreateAsync(fixture.FirstUserId, request)).Receipt.Id); }
            catch (BookingRequestException error) when (error.PendingBookingId.HasValue)
            { Assert.Equal(409, error.StatusCode); return (false, error.PendingBookingId.Value); }
        }
        var results = await Task.WhenAll(Submit(a), Submit(b));
        Assert.Single(results, r => r.Created);
        Assert.Equal(results[0].Id, results[1].Id);
        await using (var check = fixture.Context())
        {
            var ownBooking = await check.Bookings.SingleAsync(booking => booking.UserId == fixture.FirstUserId);
            Assert.Equal(results[0].Id, ownBooking.Id);
            Assert.Equal("0901234567", ownBooking.ContactPhone);
            var writer = new PrivateBookingWriter(check, new FakeExternalUsage(check), new(check));
            Assert.Equal(results[0].Id, await writer.CurrentPersonalHoldAsync(fixture.FirstUserId));
            Assert.Null(await writer.CurrentPersonalHoldAsync(fixture.SecondUserId));
            await new PendingBookingService(check, PendingBookingPolicy.Default).CancelAsync(fixture.FirstUserId, results[0].Id);
            Assert.Null(await writer.CurrentPersonalHoldAsync(fixture.FirstUserId));
            var history = await new PrivateBookingReviewService(check, new BookingLifecycleService(check)).GetBookingAsync(fixture.FirstUserId, results[0].Id);
            Assert.NotEmpty(history.Slots);
            Assert.Equal(fixture.Date, history.Slots[0].Date);
            Assert.Contains(history.Slots[0].CourtId, new[] { fixture.CourtId, otherCourtId });
        }
        var next = fixture.Request(); next.CourtId = otherCourtId;
        var afterCancel = await Submit(next); Assert.True(afterCancel.Created);
        await using (var expire = fixture.Context())
        {
            var booking = await expire.Bookings.SingleAsync(x => x.Id == afterCancel.Id);
            booking.HoldExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1); await expire.SaveChangesAsync();
        }
        var afterExpiry = await Submit(fixture.Request()); Assert.True(afterExpiry.Created);
        Assert.NotEqual(afterCancel.Id, afterExpiry.Id);
    }

    private static async Task CheckPricesAsync(Fixture fixture, bool venueApi)
    {
        var result = await fixture.SubmitAsync(venueApi, fixture.SecondUserId, fixture.Request());
        Assert.Equal(201, result.Status);
        Assert.Equal(390m, result.Total);
        await using var context = fixture.Context();
        var booking = await context.Bookings.Include(booking => booking.BookingDetails).SingleAsync(booking => booking.Id == result.Id);
        Assert.Equal(fixture.SecondUserId, booking.UserId);
        Assert.Equal(BookingStatus.Pending, booking.Status);
        Assert.Equal(390m, booking.Subtotal);
        Assert.Equal(0m, booking.Discount);
        Assert.Equal(new[] { 140m, 250m }, booking.BookingDetails.OrderBy(detail => detail.TimeSlotId).Select(detail => detail.Price));
        Assert.All(booking.BookingDetails, detail => Assert.Equal(fixture.Date, detail.Date));
    }

    private static async Task CheckRaceAsync(Fixture fixture)
    {
        var results = await Task.WhenAll(fixture.SubmitAsync(false, fixture.FirstUserId, fixture.Request()),
            fixture.SubmitAsync(true, fixture.SecondUserId, fixture.Request()));
        Assert.Single(results, result => result.Status == 201);
        Assert.Single(results, result => result.Status == 409);
        await using var context = fixture.Context();
        Assert.Single(await context.Bookings.Where(booking => booking.BookingDate == fixture.Date
            && booking.BookingDetails.Any(detail => detail.CourtId == fixture.CourtId)).ToListAsync());
    }

    private static async Task CheckReplayAsync(Fixture fixture)
    {
        var request = fixture.Request();
        var results = await Task.WhenAll(fixture.SubmitAsync(false, fixture.FirstUserId, request),
            fixture.SubmitAsync(true, fixture.FirstUserId, request));
        Assert.All(results, result => Assert.InRange(result.Status, 200, 201));
        Assert.Equal(results[0].Id, results[1].Id);
        Assert.Equal(390m, results[1].Total);
        await using var context = fixture.Context();
        Assert.Single(await context.Bookings.Where(booking => booking.BookingDate == fixture.Date
            && booking.BookingDetails.Any(detail => detail.CourtId == fixture.CourtId)).ToListAsync());
    }

    private sealed class PrivateBookingMySqlFactAttribute : FactAttribute
    {
        public PrivateBookingMySqlFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPORTHUB_UC07_TEST_MYSQL")))
                Skip = "Requires an explicitly supplied, already migrated disposable sporthub_uc07_verify_* DB with matches/session tables. Does not create or migrate DBs.";
        }
    }

    private sealed class FakeExternalUsage(AppDbContext context) : CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance)
    {
        public bool Known { get; set; } = true;
        public IReadOnlyList<CourtReservation> Reservations { get; set; } = [];
        protected override async Task<CourtUsageResult> ReadExternalAsync(int courtId, DateTime from, DateTime? until)
        {
            await Task.Yield();
            return new(Known, Reservations);
        }
    }

    [Theory]
    [InlineData(DiscountType.Percent, 20, 78, 312)]
    [InlineData(DiscountType.FixedAmount, 50, 50, 340)]
    [InlineData(DiscountType.FixedAmount, 500, 390, 0)]
    public async Task VoucherQuoteAndPendingBookingUseServerPricesWithoutUsage(DiscountType type, int value, int discount, int total)
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var voucher = new Voucher { Code = "SAVE20", DiscountType = type, DiscountValue = value,
            MinAmount = 300, ExpiryDate = CourtUsageReader.LocalNow.AddDays(1), UsageLimit = 2 };
        context.Vouchers.Add(voucher);
        await context.SaveChangesAsync();
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        var request = fixture.Request();
        request.VoucherCode = " save20 ";
        request.ExpectedTotal = total;
        var quote = await writer.QuoteAsync(fixture.FirstUserId, request);
        Assert.Equal(390, quote.Subtotal);
        Assert.Equal(discount, quote.Discount);
        Assert.Equal(total, quote.TotalAmount);
        Assert.Equal("SAVE20", quote.VoucherCode);
        Assert.Empty(context.Bookings);
        var result = await writer.CreateAsync(fixture.FirstUserId, request);
        var saved = await context.Bookings.Include(booking => booking.BookingDetails).SingleAsync();
        Assert.Equal(390, saved.Subtotal);
        Assert.Equal(discount, saved.Discount);
        Assert.Equal(total, saved.TotalAmount);
        Assert.Equal(390, saved.BookingDetails.Sum(detail => detail.Price));
        Assert.Equal(voucher.Id, saved.VoucherId);
        Assert.Equal("SAVE20", result.Receipt.VoucherCode);
        Assert.Equal(saved.Subtotal, result.Receipt.Subtotal);
        Assert.Equal(saved.Discount, result.Receipt.Discount);
        Assert.Equal(BookingStatus.Pending, saved.Status);
        Assert.Empty(context.VoucherUsages);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("minimum")]
    [InlineData("quota")]
    [InlineData("zero-quota")]
    [InlineData("percent-over-100")]
    [InlineData("negative-value")]
    [InlineData("unknown-type")]
    public async Task InvalidVoucherCannotQuoteOrCreateBooking(string scenario)
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var voucher = new Voucher { Code = "SAVE20", DiscountType = DiscountType.Percent, DiscountValue = 20,
            MinAmount = 0, ExpiryDate = CourtUsageReader.LocalNow.AddDays(1), UsageLimit = 1 };
        if (scenario == "expired") voucher.ExpiryDate = CourtUsageReader.LocalNow.AddSeconds(-1);
        if (scenario == "minimum") voucher.MinAmount = 1000;
        if (scenario == "zero-quota") voucher.UsageLimit = 0;
        if (scenario == "percent-over-100") voucher.DiscountValue = 101;
        if (scenario == "negative-value") voucher.DiscountValue = -10;
        if (scenario == "unknown-type") voucher.DiscountType = (DiscountType)99;
        context.Vouchers.Add(voucher);
        await context.SaveChangesAsync();
        if (scenario == "quota")
        {
            context.VoucherUsages.Add(new() { VoucherId = voucher.Id, UserId = fixture.FirstUserId,
                Booking = new() { UserId = fixture.FirstUserId, BookingDate = fixture.Date }, UsedAt = DateTime.UtcNow });
            await context.SaveChangesAsync();
        }
        var before = await context.Bookings.CountAsync();
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        var request = fixture.Request();
        request.VoucherCode = "SAVE20";
        Assert.Equal(422, (await Assert.ThrowsAsync<BookingRequestException>(() => writer.QuoteAsync(fixture.FirstUserId, request))).StatusCode);
        Assert.Equal(422, (await Assert.ThrowsAsync<BookingRequestException>(() => writer.CreateAsync(fixture.FirstUserId, request))).StatusCode);
        Assert.Equal(before, await context.Bookings.CountAsync());
    }

    [Fact]
    public async Task VoucherReplayReturnsStoredMoneyAfterExpiryAndRejectsChangedVoucher()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var voucher = new Voucher { Code = "SAVE20", DiscountType = DiscountType.Percent, DiscountValue = 20,
            ExpiryDate = CourtUsageReader.LocalNow.AddDays(1), UsageLimit = 1 };
        context.Vouchers.Add(voucher);
        await context.SaveChangesAsync();
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        var request = fixture.Request();
        request.VoucherCode = "SAVE20";
        request.ExpectedTotal = 312;
        var first = await writer.CreateAsync(fixture.FirstUserId, request);
        voucher.ExpiryDate = CourtUsageReader.LocalNow.AddDays(-1);
        voucher.DiscountValue = 50;
        foreach (var price in await context.CourtPrices.ToListAsync()) price.Price += 100;
        await context.SaveChangesAsync();
        var replay = await writer.CreateAsync(fixture.FirstUserId, request);
        Assert.True(replay.Replayed);
        Assert.Equal(first.Receipt, replay.Receipt);
        Assert.Equal(390, replay.Receipt.Subtotal);
        Assert.Equal(78, replay.Receipt.Discount);
        request.VoucherCode = null;
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => writer.CreateAsync(fixture.FirstUserId, request))).StatusCode);
        request.VoucherCode = "OTHER";
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => writer.CreateAsync(fixture.FirstUserId, request))).StatusCode);
        Assert.Single(context.Bookings);
        Assert.Empty(context.VoucherUsages);
    }

    [Fact]
    public async Task RemovingVoucherQuotesFullPriceAndDoesNotReserveUsage()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        context.Vouchers.Add(new() { Code = "SAVE20", DiscountType = DiscountType.Percent, DiscountValue = 20,
            ExpiryDate = CourtUsageReader.LocalNow.AddDays(1), UsageLimit = 1 });
        await context.SaveChangesAsync();
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        var request = fixture.Request();
        request.VoucherCode = "SAVE20";
        Assert.Equal(312, (await writer.QuoteAsync(fixture.FirstUserId, request)).TotalAmount);
        request.VoucherCode = "  ";
        var removed = await writer.QuoteAsync(fixture.FirstUserId, request);
        Assert.Null(removed.VoucherCode);
        Assert.Equal(0, removed.Discount);
        Assert.Equal(390, removed.TotalAmount);
        var created = await writer.CreateAsync(fixture.FirstUserId, request);
        Assert.Equal(390, created.Receipt.TotalAmount);
        Assert.Null((await context.Bookings.SingleAsync()).VoucherId);
        Assert.Empty(context.VoucherUsages);
    }

    [Fact]
    public async Task VoucherRoundingUsesTwoDecimalHalfUp()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        context.Vouchers.Add(new() { Code = "ROUND", DiscountType = DiscountType.Percent, DiscountValue = 12.35m,
            ExpiryDate = CourtUsageReader.LocalNow.AddDays(1), UsageLimit = 1 });
        await context.SaveChangesAsync();
        var request = fixture.Request();
        request.VoucherCode = "ROUND";
        var quote = await new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context)).QuoteAsync(fixture.FirstUserId, request);
        Assert.Equal(48.17m, quote.Discount);
        Assert.Equal(341.83m, quote.TotalAmount);
    }

    [Fact]
    public async Task UnknownMalformedOrAmbiguousVoucherCannotWriteBooking()
    {
        await using var fixture = await Fixture.CreateAsync();
        await using var context = fixture.Context();
        var writer = new PrivateBookingWriter(context, new FakeExternalUsage(context), new(context));
        var request = fixture.Request();
        request.VoucherCode = "MISSING";
        Assert.Equal(422, (await Assert.ThrowsAsync<BookingRequestException>(() => writer.QuoteAsync(fixture.FirstUserId, request))).StatusCode);
        request.VoucherCode = "@@";
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => writer.CreateAsync(fixture.FirstUserId, request))).StatusCode);
        context.Vouchers.AddRange(new Voucher { Code = "DUP", DiscountType = DiscountType.Percent, DiscountValue = 20 },
            new Voucher { Code = "dup", DiscountType = DiscountType.Percent, DiscountValue = 10 });
        await context.SaveChangesAsync();
        request.VoucherCode = "DUP";
        Assert.Equal(503, (await Assert.ThrowsAsync<BookingRequestException>(() => writer.CreateAsync(fixture.FirstUserId, request))).StatusCode);
        Assert.Empty(context.Bookings);
    }

    private sealed class Fixture(DbContextOptions<AppDbContext> options, bool relational) : IAsyncDisposable
    {
        private bool ownsSchema;
        public DateTime Date { get; set; } = CourtUsageReader.LocalNow.Date.AddDays(2);
        public int CourtId { get; private set; }
        public int FirstUserId { get; private set; }
        public int SecondUserId { get; private set; }
        public List<int> SlotIds { get; private set; } = [];
        public AppDbContext Context() => new(options);
        public CreateBookingRequest Request(Guid? key = null) => new()
        {
            CourtId = CourtId, Date = Date, TimeSlotIds = [.. SlotIds], RequestId = key ?? Guid.NewGuid(), ExpectedTotal = 390m
        };
        public static async Task<Fixture> CreateAsync(string? connection = null, bool ensureSchema = false)
        {
            var builder = new DbContextOptionsBuilder<AppDbContext>();
            if (connection == null) builder.UseInMemoryDatabase(Guid.NewGuid().ToString()); else builder.UseMySQL(connection);
            var fixture = new Fixture(builder.Options, connection != null);
            await using var context = fixture.Context();
            if (connection != null && ensureSchema) fixture.ownsSchema = await context.Database.EnsureCreatedAsync();
            else if (connection != null) Assert.Empty(await context.Database.GetPendingMigrationsAsync());
            var suffix = Guid.NewGuid().ToString("N");
            var owner = new User { Username = "uc07_owner_" + suffix, Email = suffix + "@owner.test", Profile = new() { Phone = "0901234567" } };
            var customer = new User { Username = "uc07_customer_" + suffix, Email = suffix + "@customer.test", Profile = new() { Phone = "0912345678" } };
            var sport = new Sport { Name = "UC07_" + suffix };
            var venue = new Venue { Owner = owner, Name = "UC07", Address = "Test" };
            var court = new Court { Venue = venue, Sport = sport, Name = "UC07" };
            var existingSlots = connection == null ? new List<TimeSlot>() : await context.TimeSlots.ToListAsync();
            var slots = new[]
            {
                existingSlots.SingleOrDefault(slot => slot.StartTime == TimeSpan.FromHours(8) && slot.EndTime == TimeSpan.FromHours(9))
                    ?? new TimeSlot { StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) },
                existingSlots.SingleOrDefault(slot => slot.StartTime == TimeSpan.FromHours(9) && slot.EndTime == TimeSpan.FromHours(10))
                    ?? new TimeSlot { StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(10) }
            };
            Assert.All(slots, slot => Assert.Equal("ACTIVE", slot.Status));
            context.Users.Add(customer);
            context.Courts.Add(court);
            context.CourtSchedules.Add(new() { Court = court, DayOfWeek = fixture.Date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)fixture.Date.DayOfWeek,
                OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(22) });
            context.CourtPrices.AddRange(new CourtPrice { Court = court, TimeSlot = slots[0], Price = 100 },
                new CourtPrice { Court = court, TimeSlot = slots[0], Price = 140, DayOfWeek = fixture.Date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)fixture.Date.DayOfWeek },
                new CourtPrice { Court = court, TimeSlot = slots[1], Price = 250 });
            await context.SaveChangesAsync();
            fixture.CourtId = court.Id; fixture.FirstUserId = owner.Id; fixture.SecondUserId = customer.Id;
            fixture.SlotIds = slots.Select(slot => slot.Id).ToList();
            return fixture;
        }
        public async Task<(int Status, int Id, decimal Total)> SubmitAsync(bool venueApi, int userId, CreateBookingRequest request)
        {
            await using var context = Context();
            CourtUsageReader usage = relational ? new CourtUsageReader(context, NullLogger<CourtUsageReader>.Instance) : new FakeExternalUsage(context);
            var store = new CourtBookingStore(context);
            ControllerBase controller = venueApi ? new CourtReservationsController(context, usage, store)
                : new BookingController(new BookingService(context, usage, new(context, usage, store)), new(context, usage, store));
            controller.ControllerContext = new() { HttpContext = new DefaultHttpContext
            {
                User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test"))
            } };
            var action = venueApi ? await ((CourtReservationsController)controller).Reserve(request.CourtId, new()
            {
                Date = request.Date, TimeSlotIds = request.TimeSlotIds, ExpectedTotal = request.ExpectedTotal ?? 0,
                RequestId = request.RequestId, Note = request.Note
            }) : await ((BookingController)controller).CreateBooking(request);
            var result = Assert.IsAssignableFrom<ObjectResult>(action);
            return result.Value switch
            {
                CourtBookingReceipt receipt => (result.StatusCode ?? 200, receipt.Id, receipt.TotalAmount),
                BookingResponse receipt => (result.StatusCode ?? 200, receipt.Id, receipt.TotalAmount),
                _ => (result.StatusCode ?? 500, 0, 0)
            };
        }
        public async ValueTask DisposeAsync()
        {
            if (!ownsSchema) return;
            await using var context = Context();
            Assert.StartsWith("sporthub_uc07_verify_", context.Database.GetDbConnection().Database);
            await context.Database.EnsureDeletedAsync();
        }
    }
}

