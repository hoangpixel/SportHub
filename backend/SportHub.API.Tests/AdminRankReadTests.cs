using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class AdminRankReadTests
{
    [Fact]
    public void AdminRankReadRequiresAccountViewPermission()
    {
        var method = typeof(UserSportRankController).GetMethod(nameof(UserSportRankController.AdminRanks))!;
        Assert.Equal(Permissions.ViewUsers, method.GetCustomAttribute<AuthorizeAttribute>()?.Policy);
        Assert.NotNull(method.GetCustomAttribute<HttpGetAttribute>());
    }

    [Fact]
    public async Task AdminRankReadReturnsProfileAndStatsForTheRequestedSportAndTier()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Sports.AddRange(new Sport { Id = 1, Name = "Tennis" }, new Sport { Id = 2, Name = "Football" });
        db.Users.AddRange(
            new User
            {
                Id = 1, Username = "an", Email = "an@example.invalid",
                Profile = new UserProfile { FullName = "Nguyễn An", AvatarUrl = "https://example.invalid/an.png" }
            },
            new User { Id = 2, Username = "binh", Email = "binh@example.invalid" });
        db.UserSportRanks.AddRange(
            new UserSportRank(1, 1) { RankTier = RankTier.GOLD, RatingPoints = 910, Wins = 2 },
            new UserSportRank(1, 2) { RankTier = RankTier.GOLD, RatingPoints = 1210 },
            new UserSportRank(2, 1) { RankTier = RankTier.IRON, RatingPoints = 0 });
        await db.SaveChangesAsync();
        var controller = new UserSportRankController(null!, null!);
        var result = Assert.IsType<OkObjectResult>(await controller.AdminRanks(db, 1, RankTier.GOLD, "@example.invalid"));
        var json = JsonSerializer.SerializeToElement(result.Value);
        var row = Assert.Single(json.GetProperty("items").EnumerateArray());
        Assert.Equal("Nguyễn An", row.GetProperty("FullName").GetString());
        Assert.Equal("an@example.invalid", row.GetProperty("Email").GetString());
        Assert.Equal("https://example.invalid/an.png", row.GetProperty("AvatarUrl").GetString());
        Assert.Equal("Tennis", row.GetProperty("SportName").GetString());
        Assert.Equal("GOLD", row.GetProperty("RankTier").GetString());
        Assert.Equal(910, row.GetProperty("RatingPoints").GetInt32());
        Assert.Equal(2, row.GetProperty("Wins").GetInt32());
        Assert.Equal(3, await db.UserSportRanks.CountAsync());
        Assert.IsType<BadRequestResult>(await controller.AdminRanks(db, 0, null, null));
    }
}
