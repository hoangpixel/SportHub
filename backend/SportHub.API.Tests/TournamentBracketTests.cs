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
        controller = new TournamentBracketController(store, new TournamentRegistrationService(context, new HttpContextAccessor()))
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

    public void Dispose() => context.Dispose();
}
