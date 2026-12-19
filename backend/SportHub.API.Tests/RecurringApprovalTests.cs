using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class RecurringApprovalTests : IAsyncDisposable
{
    private readonly AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2030, 1, 1, 2, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private readonly Clock clock = new();
    private RecurringBookingService Service => new(db, new KnownUsage(db), PendingBookingPolicy.Default, clock);
    private DateTime start => clock.Now.UtcDateTime.AddHours(7).Date.AddDays(7);

    private sealed class KnownUsage(AppDbContext db) : CourtUsageReader(db, NullLogger<CourtUsageReader>.Instance)
    {
        protected override Task<CourtUsageResult> ReadExternalAsync(int courtId, DateTime from, DateTime? until) => Task.FromResult(new CourtUsageResult(true, []));
    }

    private async Task<RecurringRequestView> Submit()
    {
        db.Users.AddRange(new User { Id = 1, Username = "customer" }, new User { Id = 10, Username = "owner" });
        db.Venues.Add(new Venue { Id = 1, OwnerId = 10, Name = "Club", Address = "Test" });
        db.Sports.Add(new Sport { Id = 1, Name = "Fixture Sport", Status = "ACTIVE" });
        db.Courts.Add(new Court { Id = 1, VenueId = 1, SportId = 1, Name = "Court", RecurringEnabled = true, RecurringMinSessions = 2, RecurringDiscountOne = 5 });
        db.TimeSlots.AddRange(new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(18), EndTime = TimeSpan.FromHours(19) },
            new TimeSlot { Id = 2, StartTime = TimeSpan.FromHours(19), EndTime = TimeSpan.FromHours(20) });
        db.CourtSchedules.Add(new CourtSchedule { CourtId = 1, DayOfWeek = (int)start.DayOfWeek == 0 ? 7 : (int)start.DayOfWeek, OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(22) });
        db.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 1, Price = 100000 });
        db.CourtPrices.Add(new CourtPrice { CourtId = 1, TimeSlotId = 2, Price = 120000 });
        await db.SaveChangesAsync();
        return await Service.SubmitAsync(1, new(1, start, 1, [(int)start.DayOfWeek == 0 ? 7 : (int)start.DayOfWeek], [1]), "0901234567", "Weekly practice");
    }

    [Theory]
    [InlineData(10, false)]
    [InlineData(99, true)]
    public async Task ManagerApprovalCreatesOnePendingGroupAtRequestedPriceAndOneCodePerSession(int actorId, bool admin)
    {
        var request = await Submit();
        var approved = await Service.ApproveAsync(actorId, request.Id, request.OfferVersion, admin);
        Assert.Equal("ACCEPTED", approved.Status);
        Assert.Null(approved.OfferedQuote);
        var group = Assert.Single(await db.BookingGroups.ToListAsync());
        Assert.Equal("PENDING", group.Status);
        Assert.Equal(request.RequestedQuote.TotalAmount, group.TotalAmount);
        Assert.Equal(clock.GetUtcNow().UtcDateTime.AddHours(24), group.ExpiresAt);
        var groupDetail = await Service.GroupDetailAsync(group.Id);
        Assert.Equal(DateTimeKind.Utc, groupDetail.Group.ServerNowUtc.Kind);
        Assert.Equal(DateTimeKind.Utc, groupDetail.Group.HoldExpiresAtUtc.Kind);
        Assert.Equal(group.ExpiresAt, groupDetail.Group.HoldExpiresAtUtc);
        var sessions = groupDetail.Sessions;
        Assert.Equal(request.RequestedQuote.Sessions.Count, sessions.Count);
        Assert.Equal(sessions.Count, sessions.Select(row => row.BookingCode).Distinct().Count());
        Assert.All(sessions, session => {
            Assert.Equal("PENDING", session.Status);
            Assert.Equal($"BG-{group.Id}-{session.BookingDate:yyyyMMdd}", session.BookingCode);
            Assert.Equal(group.ExpiresAt, session.HoldExpiresAtUtc);
        });
        Assert.All(await db.Bookings.ToListAsync(), booking => {
            Assert.Equal("0901234567", booking.ContactPhone);
            Assert.Equal("Weekly practice", booking.Note);
        });
        Assert.Equal(group.Id, (await Service.ApproveAsync(actorId, request.Id, request.OfferVersion, admin)).BookingGroupId);
        Assert.Single(await db.BookingGroups.ToListAsync());
        Assert.Equal(sessions.Count, await db.Bookings.CountAsync());
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.RejectAsync(actorId, request.Id, request.OfferVersion, "Too late", true, isAdmin: admin))).StatusCode);

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = new string('k', 64) }).Build();
        var codes = new BookingCheckInCode(configuration, clock);
        var attendance = new BookingAttendanceService(db, null!, codes, clock);
        Assert.Equal(404, (await Assert.ThrowsAsync<BookingRequestException>(() => attendance.CustomerCode(sessions[0].Id, 1, default))).StatusCode);
        // Payment confirmation uses the same CONFIRMED booking state as single bookings.
        var paidSession = await db.Bookings.SingleAsync(row => row.Id == sessions[0].Id);
        paidSession.Status = BookingStatus.Confirmed;
        await db.SaveChangesAsync();
        var qr = await attendance.CustomerCode(paidSession.Id, 1, default);
        Assert.Equal(paidSession.Id, codes.Read(qr.Value));
        Assert.Equal(404, (await Assert.ThrowsAsync<BookingRequestException>(() => attendance.CustomerCode(paidSession.Id, 99, default))).StatusCode);
    }

    [Theory]
    [InlineData("foreign-owner", 403)]
    [InlineData("version", 409)]
    [InlineData("expired", 409)]
    [InlineData("offered", 409)]
    [InlineData("price", 409)]
    [InlineData("conflict", 409)]
    public async Task ApprovalRejectsScopeOrScheduleChangesWithoutCreatingGroups(string change, int status)
    {
        var request = await Submit();
        var stored = await db.RecurringBookingRequests.SingleAsync();
        if (change == "expired") stored.ExpiresAt = clock.GetUtcNow().UtcDateTime.AddSeconds(-1);
        if (change == "offered") stored.Status = "OFFERED";
        if (change == "price") (await db.CourtPrices.SingleAsync(row => row.TimeSlotId == 1)).Price += 1000;
        if (change == "conflict") db.Bookings.Add(new Booking { UserId = 1, BookingDate = start, Status = BookingStatus.Confirmed,
            BookingDetails = [new BookingDetail { CourtId = 1, TimeSlotId = 1, Date = start, Price = 100000 }] });
        await db.SaveChangesAsync();
        var before = await db.Bookings.CountAsync();
        var failure = await Assert.ThrowsAsync<BookingRequestException>(() => Service.ApproveAsync(change == "foreign-owner" ? 99 : 10, request.Id, change == "version" ? 99 : request.OfferVersion, false));
        Assert.Equal(status, failure.StatusCode);
        Assert.Empty(await db.BookingGroups.ToListAsync());
        Assert.Equal(before, await db.Bookings.CountAsync());
    }

    [Fact]
    public async Task RejectionRequiresOwnerScopeOrAdminAndAReasonAndCannotUndoApproval()
    {
        var request = await Submit();
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.RejectAsync(99, request.Id, 0, "Unavailable", true))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.RejectAsync(99, request.Id, 0, "", true, isAdmin: true))).StatusCode);
        var result = await Service.RejectAsync(99, request.Id, 0, "Unavailable", true, isAdmin: true);
        Assert.Equal("REJECTED", result.Status);
        Assert.Equal("Unavailable", result.RejectionReason);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.ApproveAsync(10, request.Id, 0, false))).StatusCode);
        Assert.Empty(await db.BookingGroups.ToListAsync());
    }

    [Theory]
    [InlineData("STAFF")]
    [InlineData("USER")]
    public async Task DecisionRoutesDenyRolesWithoutManagementAuthority(string role)
    {
        var controller = new RecurringBookingsController(Service) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "99"), new Claim(ClaimTypes.Role, role)], "test"))
        } } };
        Assert.IsType<ForbidResult>(await controller.Approve(1, new(0, null)));
        Assert.IsType<ForbidResult>(await controller.ManagerReject(1, new(0, "Reason")));
        Assert.IsType<ForbidResult>(await controller.OfferQuote(1, new(new(1, start, 1, [1], [1]), 5, 0)));
    }

    [Fact]
    public async Task SubmissionNeedsThreeDaysAndManagerResponseIsAtMost48Hours()
    {
        var request = await Submit();
        Assert.Equal(clock.Now.UtcDateTime.AddHours(48), request.ExpiresAt);
        var early = request.RequestedSelection with { StartDate = clock.Now.UtcDateTime.AddHours(7).Date.AddDays(2) };
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.SubmitAsync(1, early, "0901234567", null))).StatusCode);
        Assert.Single(await db.RecurringBookingRequests.ToListAsync());
        var threeDays = clock.Now.UtcDateTime.AddHours(7).Date.AddDays(3);
        var day = threeDays.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)threeDays.DayOfWeek;
        db.CourtSchedules.Add(new CourtSchedule { CourtId = 1, DayOfWeek = day, OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(22) });
        await db.SaveChangesAsync();
        var closeRequest = await Service.SubmitAsync(1, early with { StartDate = threeDays, Weekdays = [day] }, "0901234567", null);
        Assert.Equal(threeDays.AddHours(18 - 7 - 48), closeRequest.ExpiresAt);
        Assert.True(closeRequest.ExpiresAt < clock.Now.UtcDateTime.AddHours(48));
        clock.Now = clock.Now.AddHours(48);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.ApproveAsync(10, request.Id, 0, false))).StatusCode);
    }

    [Fact]
    public async Task AdjustedOfferUses24HoursAndOnlyCustomerAcceptanceReservesTheChangedSchedule()
    {
        var request = await Submit();
        var changed = request.RequestedSelection with { TimeSlotIds = [2] };
        var quote = await Service.OfferQuoteAsync(99, request.Id, changed, 10, 0, true);
        var offer = await Service.OfferAsync(99, request.Id, changed, 10, null, "Đổi sang 19 giờ", 0, quote.Revision, isAdmin: true);
        Assert.Equal("OFFERED", offer.Status);
        Assert.Equal(clock.Now.UtcDateTime.AddHours(24), offer.ExpiresAt);
        Assert.Empty(await db.BookingGroups.ToListAsync()); Assert.Empty(await db.Bookings.ToListAsync());
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.AcceptAsync(1, request.Id, 0))).StatusCode);
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.AcceptAsync(10, request.Id, offer.OfferVersion))).StatusCode);
        var accepted = await Service.AcceptAsync(1, request.Id, offer.OfferVersion);
        Assert.Equal("ACCEPTED", accepted.Status);
        Assert.Equal(quote.TotalAmount, (await db.BookingGroups.SingleAsync()).TotalAmount);
        Assert.All(await db.BookingDetails.ToListAsync(), detail => Assert.Equal(2, detail.TimeSlotId));
        Assert.Equal(clock.Now.UtcDateTime.AddHours(24), (await db.BookingGroups.SingleAsync()).ExpiresAt);
        Assert.Equal(accepted.BookingGroupId, (await Service.AcceptAsync(1, request.Id, offer.OfferVersion)).BookingGroupId);
        Assert.Single(await db.BookingGroups.ToListAsync());
    }

    [Fact]
    public async Task OfferScopePackageVersionAndPriceAreCheckedAndExpiredOffersCannotBeAccepted()
    {
        var request = await Submit();
        var selection = request.RequestedSelection;
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.OfferQuoteAsync(99, request.Id, selection, 5, 0, false))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.OfferQuoteAsync(10, request.Id, selection with { Months = 2 }, 5, 0, false))).StatusCode);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.OfferQuoteAsync(10, request.Id, selection, 5, 1, false))).StatusCode);
        var quote = await Service.OfferQuoteAsync(10, request.Id, selection, 5, 0, false);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.OfferAsync(10, request.Id, selection, 5, null, null, 0, "old-quote"))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.OfferAsync(10, request.Id, selection, 5, clock.Now.UtcDateTime.AddDays(2), null, 0, quote.Revision))).StatusCode);
        var offer = await Service.OfferAsync(10, request.Id, selection, 5, null, null, 0, quote.Revision);
        clock.Now = new DateTimeOffset(offer.ExpiresAt, TimeSpan.Zero);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.AcceptAsync(1, request.Id, offer.OfferVersion))).StatusCode);
        Assert.Empty(await db.BookingGroups.ToListAsync());
    }

    [Fact]
    public async Task PaymentWindowIsCapped48HoursBeforeActualFirstSlotAndExpiryReleasesEverySession()
    {
        var request = await Submit();
        var firstStartUtc = start.AddHours(18 - 7);
        var stored = await db.RecurringBookingRequests.SingleAsync();
        // A persisted request submitted three days ahead still has a shorter payment window near the cutoff.
        clock.Now = new DateTimeOffset(firstStartUtc.AddHours(-54), TimeSpan.Zero);
        stored.CreatedAt = firstStartUtc.AddHours(-72);
        stored.ExpiresAt = clock.Now.UtcDateTime.AddHours(24);
        await db.SaveChangesAsync();
        await Service.ApproveAsync(10, request.Id, 0, false);
        var group = await db.BookingGroups.SingleAsync();
        Assert.Equal(firstStartUtc.AddHours(-48), group.ExpiresAt);
        Assert.Equal(TimeSpan.FromHours(6), group.ExpiresAt - clock.Now.UtcDateTime);
        clock.Now = new DateTimeOffset(group.ExpiresAt, TimeSpan.Zero);
        Assert.Equal(1, await Service.ExpireAsync());
        Assert.Equal("EXPIRED", group.Status);
        Assert.All(await db.Bookings.ToListAsync(), booking => Assert.Equal(BookingStatus.Cancelled, booking.Status));
    }

    [Fact]
    public async Task PerSessionOverridesAndExclusionsArePricedAndInvalidOverrideDatesAreRejected()
    {
        var request = await Submit();
        var second = request.RequestedQuote.Sessions[1].Date;
        var selection = request.RequestedSelection with { Replacements = new Dictionary<DateTime, IReadOnlyCollection<int>> { [start] = new[] { 2 } }, ExcludedDates = [second] };
        var quote = await Service.OfferQuoteAsync(10, request.Id, selection, 5, 0, false);
        Assert.Equal(request.RequestedQuote.Sessions.Count - 1, quote.Sessions.Count);
        Assert.Equal(2, Assert.Single(quote.Sessions[0].TimeSlotIds));
        Assert.Equal(120000, quote.Sessions[0].Subtotal);
        Assert.DoesNotContain(quote.Sessions, session => session.Date == second);
        Assert.Equal(quote.TotalAmount, quote.Sessions.Sum(session => session.Total));
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.OfferQuoteAsync(10, request.Id, selection with { ExcludedDates = [start] }, 5, 0, false))).StatusCode);
        var offer = await Service.OfferAsync(10, request.Id, selection, 5, null, null, 0, quote.Revision);
        await Service.AcceptAsync(1, request.Id, offer.OfferVersion);
        Assert.DoesNotContain(await db.BookingDetails.ToListAsync(), detail => detail.Date == second);
    }

    [Fact]
    public async Task OlderRequestedRowsCannotBypassThe48HourResponseLimitThroughAnOldStoredDeadline()
    {
        var request = await Submit();
        var stored = await db.RecurringBookingRequests.SingleAsync();
        stored.CreatedAt = clock.Now.UtcDateTime.AddHours(-49);
        stored.ExpiresAt = clock.Now.UtcDateTime.AddDays(7);
        await db.SaveChangesAsync();
        Assert.Equal("EXPIRED", (await Service.ViewAsync(request.Id)).Status);
        Assert.Empty((await Service.AdminRequestsAsync(0, 10, "REQUESTED")).Items);
        Assert.Single((await Service.AdminRequestsAsync(0, 10, "EXPIRED")).Items);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => Service.ApproveAsync(10, request.Id, 0, false))).StatusCode);
        Assert.Empty(await db.BookingGroups.ToListAsync());
    }

    public ValueTask DisposeAsync() => db.DisposeAsync();
}
