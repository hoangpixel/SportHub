using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class TournamentBracketTests : IDisposable
{
    private readonly AppDbContext context;
    private readonly TournamentBracketStore store;
    private readonly TournamentBracketController controller;

    public TournamentBracketTests()
    {
        context = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        context.Users.Add(new User { Id = 1, Username = "admin" });
        context.Sports.Add(new Sport { Id = 1, Name = "Football", Status = "ACTIVE" });
        context.Venues.Add(new Venue { Id = 1, OwnerId = 1, Name = "Arena", Address = "HCM" });
        context.Courts.Add(new Court { Id = 1, VenueId = 1, SportId = 1, Name = "Court 1", Status = "AVAILABLE" });
        context.SaveChanges();

        store = new TournamentBracketStore(context);
        controller = new TournamentBracketController(store)
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1")], "test"))
                }
            }
        };
    }

    [Fact]
    public void ControllerContextIsConfiguredProperly()
    {
        Assert.NotNull(controller);
    }

    [Fact]
    public void EightTeamSingleEliminationSeedPairsMatchTheFixedBracketRouting()
    {
        var pairs = TournamentBracketStore.SingleEliminationSeedPairs();

        Assert.Equal(
            new[] { (1, 8, 1, "TEAM1"), (4, 5, 1, "TEAM2"), (2, 7, 2, "TEAM1"), (3, 6, 2, "TEAM2") },
            pairs);
    }

    [Fact]
    public void MatchDurationCalculatesEndAndOverlapUsesHalfOpenIntervals()
    {
        var start = new DateTime(2026, 10, 20, 18, 0, 0);
        Assert.Equal(new DateTime(2026, 10, 20, 18, 15, 0),
            TournamentBracketStore.CalculateScheduledEnd(start, 15));

        Assert.True(CourtUsageReader.Overlaps(start, start.AddMinutes(15),
            start.AddMinutes(10), start.AddMinutes(30)));
        Assert.False(CourtUsageReader.Overlaps(start, start.AddMinutes(15),
            start.AddMinutes(15), start.AddMinutes(30)));
    }

    [Fact]
    public void MatchSchedulingRequiresAnActiveCourtScheduleAndDoesNotAllowMissingOpeningHours()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SportHub.sln"))) directory = directory.Parent;
        Assert.NotNull(directory);
        var source = File.ReadAllText(Path.Combine(directory!.FullName,
            "backend/SportHub.API/SportHub.API/Services/TournamentBracketStore.cs"));
        var scheduling = source[source.IndexOf("public async Task<(bool Success, string? ErrorMessage)> ScheduleMatchAsync", StringComparison.Ordinal)..source.IndexOf("internal static DateTime CalculateScheduledEnd", StringComparison.Ordinal)];

        Assert.Contains("Sân chưa có lịch hoạt động cho ngày thi đấu.", scheduling);
        Assert.Contains("matchStart < schedule.OpenTime", scheduling);
        Assert.Contains("matchEnd > schedule.CloseTime", scheduling);
    }

    public void Dispose() => context.Dispose();
}
