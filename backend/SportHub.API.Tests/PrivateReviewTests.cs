using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class PrivateReviewTests
{
    private sealed class Fixture : IAsyncDisposable
    {
        private readonly string database = Guid.NewGuid().ToString();
        public AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(database).Options);
        public PrivateBookingReviewService Service(AppDbContext context) => new(context, new(context));
        public async Task SeedAsync(BookingStatus status = BookingStatus.Completed, bool future = false, bool checkout = true)
        {
            await using var context = Context();
            var role = new Role { Id = 1, Name = "STAFF" };
            context.Users.AddRange(new User { Id = 1, Username = "customer" }, new User { Id = 2, Username = "owner" },
                new User { Id = 3, Username = "staff", UserRoles = [new UserRole { UserId = 3, RoleId = 1, Role = role }] });
            context.Venues.Add(new Venue { Id = 1, OwnerId = 2, Name = "Review venue", Address = "Demo" });
            context.Courts.AddRange(new Court { Id = 1, VenueId = 1, Name = "Review court" }, new Court { Id = 2, VenueId = 1, Name = "Second" });
            context.TimeSlots.AddRange(new TimeSlot { Id = 1, StartTime = TimeSpan.FromHours(8), EndTime = TimeSpan.FromHours(9) },
                new TimeSlot { Id = 2, StartTime = TimeSpan.FromHours(9), EndTime = TimeSpan.FromHours(10) });
            var date = CourtUsageReader.LocalNow.Date.AddDays(future ? 2 : -2);
            context.Bookings.Add(new Booking { Id = 1, UserId = 1, BookingCode = "REVIEW1", BookingDate = date, Status = status, Subtotal = 390000, TotalAmount = 390000,
                BookingDetails = [new BookingDetail { Id = 1, CourtId = 1, TimeSlotId = 1, Date = date, Price = 140000 }, new BookingDetail { Id = 2, CourtId = 1, TimeSlotId = 2, Date = date, Price = 250000 }] });
            if (checkout)
                foreach (var detailId in new[] { 1, 2 }) context.CourtUseSessions.Add(new CourtUseSession { CourtId = 1, BookingDetailId = detailId,
                    StartedByUserId = 2, StartedAt = date.AddHours(1), ScheduledEndAt = date.AddHours(3), EndedAt = date.AddHours(4), EndedByUserId = 2 });
            await context.SaveChangesAsync();
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private static CourtOperationsController Operations(AppDbContext context, int userId, string role)
    {
        var controller = new CourtOperationsController(context, new(context, NullLogger<CourtUsageReader>.Instance), new ReviewVenueContracts(context));
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(ClaimTypes.Role, role)], "test")) } };
        return controller;
    }

    [Fact]
    public async Task CompletedOwnedBookingSavesDerivedIdentityAndCanBeReloaded()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context(); var service = fixture.Service(context);
        Assert.True((await service.GetBookingAsync(1, 1)).CanReview);
        var saved = await service.CreateAsync(1, 1, 5, "  Good court  ");
        Assert.Equal(1, saved.BookingId); Assert.Equal(1, saved.CourtId); Assert.Equal(1, saved.UserId); Assert.Equal("Good court", saved.Comment);
        await using var reload = fixture.Context();
        var detail = await fixture.Service(reload).GetBookingAsync(1, 1);
        Assert.False(detail.CanReview); Assert.Equal(saved.Id, detail.Review!.Id);
        Assert.Equal(saved, Assert.Single(await fixture.Service(reload).ListReviewsAsync(1, 0, 50)));
        Assert.Empty(await fixture.Service(reload).ListReviewsAsync(2, 0, 50));
        Assert.Empty(await fixture.Service(reload).ListBookingsAsync(2, 0, 50));
    }

    [Theory]
    [InlineData(BookingStatus.Pending)]
    [InlineData(BookingStatus.Confirmed)]
    [InlineData(BookingStatus.Cancelled)]
    [InlineData(BookingStatus.Rejected)]
    public async Task PaymentOrOtherBookingStateDoesNotUnlockReview(BookingStatus status)
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(status); await using var context = fixture.Context();
        context.Payments.Add(new Payment { BookingId = 1, Status = PaymentStatus.Success, Amount = 390000 }); await context.SaveChangesAsync();
        Assert.False((await fixture.Service(context).GetBookingAsync(1, 1)).CanReview);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Service(context).CreateAsync(1, 1, 5, null))).StatusCode);
    }

    [Fact]
    public async Task CompletedButFutureBookingAndWrongOwnerAreRejected()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(future: true); await using var context = fixture.Context(); var service = fixture.Service(context);
        Assert.False((await service.GetBookingAsync(1, 1)).CanReview);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CreateAsync(1, 1, 5, null))).StatusCode);
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CreateAsync(2, 1, 5, null))).StatusCode);
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => service.GetBookingAsync(2, 1))).StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-1)]
    public async Task InvalidStarsAreRejected(int stars)
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context();
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Service(context).CreateAsync(1, 1, stars, null))).StatusCode);
    }

    [Fact]
    public async Task CommentBoundAndEmptyCommentFollowEntityRules()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context();
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Service(context).CreateAsync(1, 1, 5, new string('x', Review.MaxCommentLength + 1)))).StatusCode);
        Assert.Null((await fixture.Service(context).CreateAsync(1, 1, 1, "  ")).Comment);
    }

    [Fact]
    public async Task ConcurrentReviewsAndReplayOnlyPersistOneRow()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync();
        async Task<int> Submit()
        {
            await using var context = fixture.Context();
            try { await fixture.Service(context).CreateAsync(1, 1, 4, "Race"); return 201; }
            catch (BookingRequestException exception) { return exception.StatusCode; }
        }
        Assert.Equal(new[] { 201, 409 }, (await Task.WhenAll(Submit(), Submit())).Order());
        Assert.Equal(409, await Submit()); await using var check = fixture.Context(); Assert.Single(await check.Reviews.ToListAsync());
    }

    [Fact]
    public async Task MultipleCourtsOrMissingSlotFailsClosed()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context(); var service = fixture.Service(context);
        var detail = (await context.BookingDetails.FindAsync(2))!; detail.CourtId = 2; await context.SaveChangesAsync();
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CreateAsync(1, 1, 5, null))).StatusCode);
        detail.CourtId = 1; detail.TimeSlotId = 999; await context.SaveChangesAsync();
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => service.CreateAsync(1, 1, 5, null))).StatusCode);
    }

    [Fact]
    public async Task CompletionRequiresEveryDetailCheckoutAndLatestEnd()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(BookingStatus.Confirmed); await using var context = fixture.Context();
        var session = await context.CourtUseSessions.OrderBy(session => session.Id).LastAsync(); session.ActiveCourtId = 1; session.EndedAt = null; await context.SaveChangesAsync();
        var lifecycle = new BookingLifecycleService(context);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => lifecycle.CompleteAsync(1, 1, true))).StatusCode);
        var operations = Operations(context, 2, "OWNER");
        Assert.IsType<NoContentResult>(await operations.Finish(1, session.Id));
        Assert.Equal(BookingStatus.Confirmed, (await context.Bookings.FindAsync(1))!.Status);
        Assert.IsType<OkObjectResult>(await operations.CompleteBooking(1, new() { BookingCode = "REVIEW1" }));
        Assert.Equal(BookingStatus.Completed, (await context.Bookings.FindAsync(1))!.Status);
    }

    [Fact]
    public async Task EarlyCheckoutStaysConfirmedAndCannotCompleteBeforeFinalSlot()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(BookingStatus.Confirmed, future: true); await using var context = fixture.Context();
        Assert.Equal(409, Assert.IsType<ObjectResult>(await Operations(context, 2, "OWNER").CompleteBooking(1, new() { BookingCode = "REVIEW1" })).StatusCode);
        Assert.Equal(BookingStatus.Confirmed, (await context.Bookings.FindAsync(1))!.Status);
        var state = await new BookingLifecycleService(context).ReadAsync(1);
        Assert.Equal(CourtUsageReader.LocalNow.Date.AddDays(2).AddHours(10), state.EndsAt);
    }

    [Fact]
    public async Task FinishingActiveSessionEarlyKeepsBookingConfirmed()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(BookingStatus.Confirmed, future: true); await using var context = fixture.Context();
        var session = await context.CourtUseSessions.OrderBy(item => item.Id).LastAsync();
        session.ActiveCourtId = 1; session.EndedAt = null; session.StartedAt = DateTime.UtcNow.AddMinutes(-5); await context.SaveChangesAsync();
        Assert.IsType<NoContentResult>(await Operations(context, 2, "OWNER").Finish(1, session.Id));
        Assert.NotNull(session.EndedAt); Assert.Null(session.ActiveCourtId);
        Assert.Equal(BookingStatus.Confirmed, (await context.Bookings.FindAsync(1))!.Status);
        Assert.Equal(409, Assert.IsType<ObjectResult>(await Operations(context, 2, "OWNER").CompleteBooking(1, new() { BookingCode = "REVIEW1" })).StatusCode);
    }

    [Fact]
    public async Task CompletionIsScopedToOwnerOrActiveAssignedStaffNotCustomer()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(BookingStatus.Confirmed); await using var context = fixture.Context();
        Assert.IsType<NotFoundResult>(await Operations(context, 1, "USER").CompleteBooking(1, new() { BookingCode = "REVIEW1" }));
        Assert.IsType<NotFoundResult>(await Operations(context, 1, "OWNER").CompleteBooking(1, new() { BookingCode = "REVIEW1" }));
        var staff = Operations(context, 3, "STAFF");
        Assert.IsType<NotFoundResult>(await staff.CompleteBooking(1, new() { BookingCode = "REVIEW1" }));
        context.VenueStaffAssignments.Add(new VenueStaffAssignment { VenueId = 1, UserId = 3 }); await context.SaveChangesAsync();
        Assert.IsType<OkObjectResult>(await staff.CompleteBooking(1, new() { BookingCode = "REVIEW1" }));
        Assert.IsType<OkObjectResult>(await staff.CompleteBooking(1, new() { BookingCode = "REVIEW1" }));
    }

    [Theory]
    [InlineData(23, 1, 1, 1)]
    [InlineData(23, 0, 1, 0)]
    [InlineData(23, 24, 1, 0)]
    [InlineData(8, 10, 0, 10)]
    public void OvernightAndMidnightEndAreNormalized(int start, int end, int addDays, int endHour)
    {
        var date = new DateTime(2026, 11, 14);
        var range = BookingTimeRange.From(date, TimeSpan.FromHours(start), TimeSpan.FromHours(end));
        Assert.Equal(date.AddDays(addDays).AddHours(endHour), range!.End);
        Assert.Null(BookingTimeRange.From(date, TimeSpan.FromHours(8), TimeSpan.FromHours(8)));
    }

    [Fact]
    public async Task OvernightDetailKeepsCompletionLockedUntilFollowingDay()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(BookingStatus.Completed); await using var context = fixture.Context();
        var detail = (await context.BookingDetails.FindAsync(2))!; detail.Date = CourtUsageReader.LocalNow.Date;
        var slot = (await context.TimeSlots.FindAsync(2))!; slot.StartTime = TimeSpan.FromHours(23); slot.EndTime = TimeSpan.FromHours(1); await context.SaveChangesAsync();
        var receipt = await fixture.Service(context).GetBookingAsync(1, 1);
        Assert.Equal(CourtUsageReader.LocalNow.Date.AddDays(1).AddHours(1), receipt.EndsAt); Assert.False(receipt.CanReview);
        Assert.Equal(409, (await Assert.ThrowsAsync<BookingRequestException>(() => fixture.Service(context).CreateAsync(1, 1, 5, null))).StatusCode);
    }

    [Fact]
    public void ReviewPostUsesExistingPermissionAndDatabaseHasUniqueBookingIndex()
    {
        var method = typeof(ReviewsController).GetMethod(nameof(ReviewsController.Create))!;
        Assert.Equal(Permissions.CreateReview, Assert.Single(method.GetCustomAttributes(typeof(AuthorizeAttribute), false).Cast<AuthorizeAttribute>()).Policy);
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL("Server=localhost;Database=model_only;User=unused;").Options);
        var entity = context.Model.FindEntityType(typeof(Review))!;
        Assert.Contains(entity.GetIndexes(), index => index.IsUnique && index.Properties.Single().Name == nameof(Review.BookingId));
        Assert.Equal(Review.MaxCommentLength, entity.FindProperty(nameof(Review.Comment))!.GetMaxLength());
    }

    [Fact]
    public async Task OwnerEditsExistingReviewAndKeepsCreationAndModerationMetadata()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context();
        var service = fixture.Service(context);
        var original = await service.CreateAsync(1, 1, 5, "Before");
        var row = await context.Reviews.SingleAsync(); row.CreatedAt = DateTime.UtcNow.AddYears(-2);
        row.IsHidden = true; row.ModerationReason = "Admin reason"; row.ModeratedByUserId = 3; row.ModeratedAtUtc = DateTime.UtcNow.AddDays(-1);
        await context.SaveChangesAsync(); var created = row.CreatedAt; var moderated = row.ModeratedAtUtc;
        var edited = await service.UpdateAsync(1, 1, 3, "  Edited by owner  ");
        Assert.Equal(original.Id, edited.Id); Assert.Equal(3, edited.Rating); Assert.Equal("Edited by owner", edited.Comment);
        Assert.Equal(created, edited.CreatedAt); Assert.True(edited.IsHidden); Assert.NotNull(edited.UpdatedAtUtc);
        Assert.Equal(DateTimeKind.Utc, edited.UpdatedAtUtc!.Value.Kind);
        Assert.Single(await context.Reviews.ToListAsync()); Assert.Equal("Admin reason", row.ModerationReason);
        Assert.Equal(moderated, row.ModeratedAtUtc); Assert.Equal(3, row.ModeratedByUserId);
        Assert.Equal(0, (await new ReviewDirectoryService(context, TimeProvider.System).PublicAsync(1, 0, 20)).Total);
        await new ReviewDirectoryService(context, TimeProvider.System).SetVisibilityAsync(3, row.Id, false, "Restored by admin");
        var publicReview = Assert.Single((await new ReviewDirectoryService(context, TimeProvider.System).PublicAsync(1, 0, 20)).Items);
        Assert.Equal(3, publicReview.Rating); Assert.Equal(edited.UpdatedAtUtc, publicReview.UpdatedAtUtc);
        Assert.Equal(edited.UpdatedAtUtc, (await service.UpdateAsync(1, 1, 3, "Edited by owner")).UpdatedAtUtc);
    }

    [Fact]
    public async Task EditRejectsOtherOwnersMissingReviewsAndInvalidValues()
    {
        await using var fixture = new Fixture(); await fixture.SeedAsync(); await using var context = fixture.Context(); var service = fixture.Service(context);
        Assert.Equal(404, (await Assert.ThrowsAsync<BookingRequestException>(() => service.UpdateAsync(1, 1, 3, null))).StatusCode);
        var saved = await service.CreateAsync(1, 1, 5, "Original");
        Assert.Equal(403, (await Assert.ThrowsAsync<BookingRequestException>(() => service.UpdateAsync(2, 1, 3, "Not mine"))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.UpdateAsync(1, 1, 0, null))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.UpdateAsync(1, 1, 6, null))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.UpdateAsync(1, 1, 4, new string('x', 2001)))).StatusCode);
        Assert.Null((await context.Reviews.SingleAsync()).UpdatedAtUtc);
        Assert.Equal(Permissions.CreateReview, Assert.Single(typeof(ReviewsController).GetMethod(nameof(ReviewsController.Update))!
            .GetCustomAttributes(typeof(AuthorizeAttribute), false).Cast<AuthorizeAttribute>()).Policy);
    }
    private sealed class ReviewVenueContracts(AppDbContext db) : IContractVenueScope
    {
        public Task<bool> OwnerEntitled(int owner, DateTime now, CancellationToken token = default) => Task.FromResult(true);
        public IQueryable<int> ActiveEmployees(int owner, DateTime now) => db.Users.Select(user => user.Id);
        public IQueryable<ContractVenueAssignment> StaffAssignments(DateTime now) => db.VenueStaffAssignments
            .Where(assignment => assignment.IsActive && assignment.RevokedAt == null)
            .Select(assignment => new ContractVenueAssignment(assignment.VenueId, assignment.UserId));
        public Task<long?> FindAssignableContract(int owner, int staff, DateTime now) => Task.FromResult<long?>(1);
        public Task BindAssignment(int venue, int staff, long contract) => Task.CompletedTask;
    }
}

