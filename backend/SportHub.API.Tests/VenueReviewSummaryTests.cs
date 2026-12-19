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

public sealed class VenueReviewSummaryTests
{
    [Fact]
    public async Task VenueCountsIndividualPublicReviewsAndRefreshesAfterEditHideRestore()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Users.Add(new User { Id = 1, Username = "demo-reviewer" });
        db.Venues.AddRange(new Venue { Id = 1, Name = "Weighted venue", Address = "Demo" }, new Venue { Id = 2, Name = "No public reviews", Address = "Demo" });
        db.Courts.AddRange(new Court { Id = 1, VenueId = 1, Name = "A" }, new Court { Id = 2, VenueId = 1, Name = "B" }, new Court { Id = 3, VenueId = 2, Name = "C" });
        db.Bookings.AddRange(Enumerable.Range(1, 5).Select(id => new Booking { Id = id, UserId = 1 }));
        db.Reviews.AddRange(new Review { Id = 1, BookingId = 1, CourtId = 1, UserId = 1, Rating = 5 },
            new Review { Id = 2, BookingId = 2, CourtId = 2, UserId = 1, Rating = 3 },
            new Review { Id = 3, BookingId = 3, CourtId = 2, UserId = 1, Rating = 3 },
            new Review { Id = 4, BookingId = 4, CourtId = 2, UserId = 1, Rating = 3 },
            new Review { Id = 5, BookingId = 5, CourtId = 3, UserId = 1, Rating = 5, IsHidden = true });
        await db.SaveChangesAsync();
        var controller = new VenuesController(db, new(db, NullLogger<CourtUsageReader>.Instance));
        async Task<VenueDto> Read() => Assert.IsType<VenueDto>(Assert.IsType<OkObjectResult>(await controller.GetVenue(1)).Value);
        var list = Assert.IsType<List<VenueDto>>(Assert.IsType<OkObjectResult>(await controller.GetVenues(null, null, null, null)).Value);
        Assert.Equal(3.5m, list.Single(v => v.Id == 1).AverageRating); Assert.Equal(4, list.Single(v => v.Id == 1).PublicReviewCount);
        Assert.Null(list.Single(v => v.Id == 2).AverageRating); Assert.Equal(0, list.Single(v => v.Id == 2).PublicReviewCount);
        Assert.Equal(3.5m, (await Read()).AverageRating);
        var edits = new PrivateBookingReviewService(db, new(db));
        var moderation = new ReviewDirectoryService(db, TimeProvider.System);
        await edits.UpdateAsync(1, 2, 5, "Edited");
        Assert.Equal(4m, (await Read()).AverageRating);
        Assert.Equal(3.67m, (await moderation.PublicAsync(2, 0, 1)).AverageRating);
        await moderation.SetVisibilityAsync(1, 2, true, "Hidden");
        Assert.Equal(3.67m, (await Read()).AverageRating); Assert.Equal(3, (await Read()).PublicReviewCount);
        await edits.UpdateAsync(1, 2, 1, "Still hidden");
        Assert.Equal(3.67m, (await Read()).AverageRating); Assert.Equal(3, (await moderation.PublicAsync(2, 0, 1)).AverageRating);
        await moderation.SetVisibilityAsync(1, 2, false, "Restored");
        Assert.Equal(3m, (await Read()).AverageRating); Assert.Equal(4, (await Read()).PublicReviewCount);
        Assert.Equal(2.33m, (await moderation.PublicAsync(2, 0, 1)).AverageRating);
    }
}
