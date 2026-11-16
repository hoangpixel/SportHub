using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class ReviewDirectoryTests
{
    private static AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    [Fact]
    public async Task PublicPaginationAndModerationRecomputeAverageWithoutLeakingBookingOrUser()
    {
        await using var context = Context();
        context.Users.Add(new User { Id = 1, Username = "private-account", Email = "private@example.invalid" });
        context.Venues.Add(new Venue { Id = 1, OwnerId = 1, Name = "Demo", Address = "Demo" });
        context.Courts.Add(new Court { Id = 1, VenueId = 1, Name = "Demo court" });
        context.Bookings.AddRange(new Booking { Id = 1, UserId = 1 }, new Booking { Id = 2, UserId = 1 });
        context.Reviews.AddRange(new Review { Id = 1, BookingId = 1, UserId = 1, CourtId = 1, Rating = 5, Comment = "Great" },
            new Review { Id = 2, BookingId = 2, UserId = 1, CourtId = 1, Rating = 1, Comment = "Needs work" });
        await context.SaveChangesAsync(); var service = new ReviewDirectoryService(context, TimeProvider.System);
        var page = await service.PublicAsync(1, 0, 1); Assert.Equal(2, page.Total); Assert.Single(page.Items); Assert.Equal(3, page.AverageRating);
        var publicFields = typeof(PublicReviewReceipt).GetProperties().Select(property => property.Name).ToArray();
        Assert.DoesNotContain("BookingId", publicFields); Assert.DoesNotContain("UserId", publicFields); Assert.DoesNotContain("Email", publicFields);
        Assert.Equal("Khach da choi", page.Items[0].Author);
        await service.SetVisibilityAsync(1, 2, true, "Test moderation");
        page = await service.PublicAsync(1, 0, 10); Assert.Equal(1, page.Total); Assert.Equal(5, page.AverageRating);
        Assert.Equal(2, (await service.ManagedAsync(0, 20)).Total);
        await service.SetVisibilityAsync(1, 2, false, "Restored"); Assert.Equal(3, (await service.PublicAsync(1, 0, 10)).AverageRating);
        Assert.Equal(2, await context.Reviews.CountAsync());
    }
    [Fact]
    public async Task ManagedPaginationOrdersBeforeProjectionAndRetainsHiddenReviews()
    {
        await using var context = Context();
        context.Users.Add(new User { Id = 1, Username = "review-manager" });
        context.Venues.Add(new Venue { Id = 1, OwnerId = 1, Name = "Managed venue", Address = "Demo" });
        context.Courts.Add(new Court { Id = 1, VenueId = 1, Name = "Managed court" });
        context.Bookings.AddRange(Enumerable.Range(1, 3).Select(identifier => new Booking { Id = identifier, UserId = 1 }));
        context.Reviews.AddRange(Enumerable.Range(1, 3).Select(identifier => new Review
            { Id = identifier, BookingId = identifier, UserId = 1, CourtId = 1, Rating = identifier, IsHidden = identifier == 2 }));
        await context.SaveChangesAsync();
        var service = new ReviewDirectoryService(context, TimeProvider.System);
        var page = await service.ManagedAsync(1, 1);
        Assert.Equal(3, page.Total); Assert.Equal(1, page.Skip); Assert.Equal(1, page.Take);
        var item = Assert.Single(page.Items);
        Assert.Equal(2, item.Id); Assert.True(item.IsHidden);
        Assert.Equal("Managed venue", item.VenueName); Assert.Equal("Managed court", item.CourtName);
        Assert.Empty((await service.ManagedAsync(3, 1)).Items);
    }

    [Fact]
    public async Task RejectsInvalidPageModerationReasonAndMissingCourt()
    {
        await using var context = Context(); var service = new ReviewDirectoryService(context, TimeProvider.System);
        await Assert.ThrowsAsync<BookingRequestException>(() => service.PublicAsync(1, -1, 10));
        await Assert.ThrowsAsync<BookingRequestException>(() => service.ManagedAsync(0, 101));
        Assert.Equal(404, (await Assert.ThrowsAsync<BookingRequestException>(() => service.PublicAsync(999, 0, 10))).StatusCode);
        await Assert.ThrowsAsync<BookingRequestException>(() => service.SetVisibilityAsync(1, 1, true, " "));
        await Assert.ThrowsAsync<BookingRequestException>(() => service.SetVisibilityAsync(1, 1, true, new string('x', 501)));
        await Assert.ThrowsAsync<BookingRequestException>(() => service.SetVisibilityAsync(1, 1, true, "Valid reason"));
    }
}
