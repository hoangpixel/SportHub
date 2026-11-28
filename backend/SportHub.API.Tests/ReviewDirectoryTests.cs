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

    [Fact]
    public async Task ManagedCombinesFiltersBeforeTotalAndPaginationIncludingHiddenRatings()
    {
        await using var context = Context();
        context.Venues.AddRange(new Venue { Id = 1, Name = "First", Address = "Demo" },
            new Venue { Id = 2, Name = "Historical", Address = "Demo", Status = "INACTIVE" });
        context.Courts.AddRange(new Court { Id = 1, VenueId = 1, Name = "Football" },
            new Court { Id = 2, VenueId = 1, Name = "VIP A" }, new Court { Id = 3, VenueId = 2, Name = "Historical court", Status = "INACTIVE" });
        context.Reviews.AddRange(
            new Review { Id = 1, BookingId = 1, CourtId = 1, Rating = 5 },
            new Review { Id = 2, BookingId = 2, CourtId = 2, Rating = 4 },
            new Review { Id = 3, BookingId = 3, CourtId = 3, Rating = 3 },
            new Review { Id = 4, BookingId = 4, CourtId = 2, Rating = 4, IsHidden = true },
            new Review { Id = 5, BookingId = 5, CourtId = 2, Rating = 5, IsHidden = true },
            new Review { Id = 6, BookingId = 6, CourtId = 3, Rating = 3, IsHidden = true });
        await context.SaveChangesAsync();
        var service = new ReviewDirectoryService(context, TimeProvider.System);
        Assert.Equal(6, (await service.ManagedAsync(0, 20)).Total);
        Assert.Equal(4, (await service.ManagedAsync(0, 20, venueId: 1)).Total);
        Assert.Equal(3, (await service.ManagedAsync(0, 20, courtId: 2)).Total);
        var page = await service.ManagedAsync(1, 1, venueId: 1, courtId: 2, rating: 4);
        Assert.Equal(2, page.Total); Assert.Equal(2, Assert.Single(page.Items).Id);
        Assert.True(Assert.Single((await service.ManagedAsync(0, 1, 1, 2, 4)).Items).IsHidden);
        var threeStars = await service.ManagedAsync(0, 20, rating: 3);
        Assert.Equal(2, threeStars.Total); Assert.Contains(threeStars.Items, r => r.IsHidden); Assert.Contains(threeStars.Items, r => !r.IsHidden);
        Assert.Equal(0, (await service.ManagedAsync(0, 20, 2, 2, 4)).Total);
        Assert.Empty((await service.ManagedAsync(0, 20, rating: 1)).Items);
        Assert.Equal(2, (await service.ManagedAsync(5, 1, 1, 2, 4)).Total);
        Assert.Empty((await service.ManagedAsync(5, 1, 1, 2, 4)).Items);
        var options = await service.FilterOptionsAsync();
        Assert.Equal(2, options.Venues.Count); Assert.Equal(3, options.Courts.Count);
        Assert.Equal(2, options.Courts.Single(c => c.Id == 3).VenueId);
    }

    [Theory]
    [InlineData(0, null, null)]
    [InlineData(-1, null, null)]
    [InlineData(null, 0, null)]
    [InlineData(null, -1, null)]
    [InlineData(null, null, 0)]
    [InlineData(null, null, 6)]
    public async Task ManagedRejectsInvalidFilters(int? venueId, int? courtId, int? rating)
    {
        await using var context = Context();
        var service = new ReviewDirectoryService(context, TimeProvider.System);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() =>
            service.ManagedAsync(0, 20, venueId, courtId, rating))).StatusCode);
    }
}
