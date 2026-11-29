using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class HomePublicDataTests
{
    private static AppDbContext Database() => new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    [Fact]
    public void ContactPhoneMigrationMatchesModelAndGeneratesAnAdditiveColumn()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL("Server=localhost;Database=sporthub_uc07_verify_model;Uid=unused;Pwd=unused;").Options);
        Assert.False(db.Database.HasPendingModelChanges());
        var script = db.GetService<IMigrator>().GenerateScript("20261128030000_AddOwnerContracts", "20261130010000_AddBookingContactPhone");
        Assert.Contains("ContactPhone", script); Assert.DoesNotContain("DROP TABLE", script);
    }
    [Theory]
    [InlineData("0901234567", "0901234567")]
    [InlineData("+84 901 234 567", "0901234567")]
    [InlineData("(090) 123-4567", "0901234567")]
    [InlineData("02812345678", "02812345678")]
    [InlineData("123", null)]
    [InlineData("09012abc67", null)]
    [InlineData("", null)]
    public void PhonePolicy(string input, string? expected) => Assert.Equal(expected, ContactPhone.Normalize(input));

    [Fact]
    public async Task ReferencePricesUseEffectiveSlotsPeakAndRegularWithoutMixingUnits()
    {
        await using var db = Database();
        var today = new DateTime(2026, 11, 30);
        var venue = new Venue { Name = "Price range", Owner = new User { Username = "owner" } };
        var court = new Court { Name = "Sân 1", Venue = venue, Sport = new Sport { Name = "Badminton" } };
        for (var day = 1; day <= 7; day++) court.CourtSchedules.Add(new() { DayOfWeek = day, OpenTime = TimeSpan.FromHours(6), CloseTime = TimeSpan.FromHours(22) });
        CourtPrice Price(double start, double end, decimal price, bool peak = false) => new() {
            TimeSlot = new() { StartTime = TimeSpan.FromHours(start), EndTime = TimeSpan.FromHours(end) }, Price = price, IsPeak = peak };
        var regular = Price(16, 16.5, 1); court.CourtPrices.Add(regular);
        // Every weekday overrides this cheap base row. It must not leak into the range.
        for (var day = 1; day <= 7; day++) court.CourtPrices.Add(new() { TimeSlot = regular.TimeSlot, Price = 120000, DayOfWeek = day });
        court.CourtPrices.Add(Price(17, 17.5, 150000, true));
        court.CourtPrices.Add(Price(18, 19, 200000));
        var expired = Price(19, 19.5, 1); expired.EffectiveTo = today.AddDays(-1); court.CourtPrices.Add(expired);
        var future = Price(19.5, 20, 999999); future.EffectiveFrom = today.AddDays(1); court.CourtPrices.Add(future);
        var inactive = Price(20, 20.5, 2); inactive.Status = "INACTIVE"; court.CourtPrices.Add(inactive);
        var closed = Price(23, 23.5, 3); court.CourtPrices.Add(closed);
        var unavailable = new Court { Name = "Maintenance", Venue = venue, Sport = court.Sport, Status = "MAINTENANCE" };
        unavailable.CourtPrices.Add(Price(16, 16.5, 0));
        db.Courts.AddRange(court, unavailable); await db.SaveChangesAsync();
        var dto = new VenueDto { Id = venue.Id };
        await VenueReferencePricing.PopulateAsync(db, [dto], today);
        Assert.Equal(new[] { new VenuePriceRange(30, 120000, 150000), new VenuePriceRange(60, 200000, 200000) }, dto.PriceRanges);
        var missing = new VenueDto { Id = -1 }; await VenueReferencePricing.PopulateAsync(db, [missing], today); Assert.Empty(missing.PriceRanges);
    }

    [Fact]
    public async Task PublicFeedIsLatestThreeVisibleReviewsWithOnlyPublicIdentity()
    {
        await using var db = Database();
        var court = new Court { Name = "Public court", Venue = new() { Name = "Public venue", Owner = new() { Username = "owner" } }, Sport = new() { Name = "Badminton" } };
        var user = new User { Username = "private-login", Email = "secret@example.test", Profile = new() { FullName = "Tên công khai", AvatarUrl = "/public-avatar.jpg", Phone = "0901234567" } };
        db.Courts.Add(court); db.Users.Add(user); await db.SaveChangesAsync();
        var service = new ReviewDirectoryService(db, TimeProvider.System);
        Assert.Empty(await service.LatestPublicAsync());
        for (var i = 1; i <= 5; i++) db.Reviews.Add(new() { CourtId = court.Id, User = user, Rating = i, Comment = "Review " + i,
            CreatedAt = new DateTime(2026, 11, 30).AddMinutes(i), IsHidden = i == 5,
            Booking = new() { User = user, Status = BookingStatus.Completed } });
        await db.SaveChangesAsync();
        var feed = await service.LatestPublicAsync();
        Assert.Equal(new[] { "Review 4", "Review 3", "Review 2" }, feed.Select(r => r.Comment));
        Assert.All(feed, r => { Assert.Equal("Tên công khai", r.Author); Assert.Equal("/public-avatar.jpg", r.AvatarUrl); });
        var json = JsonSerializer.Serialize(feed); Assert.DoesNotContain("secret@example.test", json); Assert.DoesNotContain("0901234567", json); Assert.DoesNotContain("private-login", json);
        Assert.Single(await service.LatestPublicAsync(1));
        for (var i = 6; i <= 17; i++) db.Reviews.Add(new() { CourtId = court.Id, User = user, Rating = 5, Comment = "Review " + i,
            CreatedAt = new DateTime(2026, 11, 30).AddMinutes(i), Booking = new() { User = user, Status = BookingStatus.Completed } });
        await db.SaveChangesAsync();
        Assert.Equal(10, (await service.LatestPublicAsync(10)).Count);
        Assert.Equal(3, (await service.LatestPublicAsync()).Count);
        Assert.Equal("Review 17", (await service.LatestPublicAsync(10))[0].Comment);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.LatestPublicAsync(11))).StatusCode);
        Assert.Equal(400, (await Assert.ThrowsAsync<BookingRequestException>(() => service.LatestPublicAsync(0))).StatusCode);
        db.Reviews.RemoveRange(await db.Reviews.Where(r => !r.IsHidden && r.Rating > 1).ToListAsync()); await db.SaveChangesAsync();
        Assert.Single(await service.LatestPublicAsync());
    }
}
