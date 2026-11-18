using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class TournamentRegistrationTests : IDisposable
{
    private readonly AppDbContext context = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly HttpContextAccessor http = new() { HttpContext = new DefaultHttpContext() };
    private TournamentRegistrationService Service => new(context, http);

    public TournamentRegistrationTests()
    {
        context.Users.AddRange(new User { Id = 1, Username = "manager" }, new User { Id = 2, Username = "captain" }, new User { Id = 3, Username = "other" });
        context.Sports.AddRange(new Sport { Id = 1, Name = "Football", Status = "ACTIVE" }, new Sport { Id = 2, Name = "Tennis", Status = "ACTIVE" });
        context.Teams.AddRange(Enumerable.Range(1, 4).Select(id => new Team { Id = id, OwnerUserId = 2, SportId = id == 4 ? 2 : 1, Name = "Team " + id }));
        context.Tournaments.Add(new Tournament { Id = 1, CreatedBy = 1, SportId = 1, Name = "Cup", RegistrationStart = TournamentRegistrationService.LocalToday.AddDays(-1), RegistrationEnd = TournamentRegistrationService.LocalToday.AddDays(1), StartDate = TournamentRegistrationService.LocalToday.AddDays(2), EndDate = TournamentRegistrationService.LocalToday.AddDays(3), MaxTeams = 2 });
        context.SaveChanges();
        Login(2, Permissions.RegisterTournament);
    }

    private void Login(int id, params string[] permissions) => http.HttpContext!.User = new ClaimsPrincipal(new ClaimsIdentity(
        new[] { new Claim(ClaimTypes.NameIdentifier, id.ToString()) }.Concat(permissions.Select(p => new Claim("permission", p))), "test"));

    private static async Task Error(int status, Func<Task> action) => Assert.Equal(status, (await Assert.ThrowsAsync<TournamentException>(action)).StatusCode);

    [Fact]
    public async Task CaptainRegistersPendingAndDuplicateIsRejected()
    {
        var result = await Service.RegisterAsync(1, 1);
        Assert.Equal("PENDING", result.RegistrationStatus);
        Assert.Equal(1, result.TeamId);
        await Error(409, () => Service.RegisterAsync(1, 1));
        Assert.Single(context.TournamentTeams);
    }

    [Fact]
    public async Task OrdinaryMemberAndWrongCaptainCannotRegister()
    {
        context.TeamMembers.Add(new TeamMember { TeamId = 1, UserId = 3, TeamRole = "MEMBER" });
        await context.SaveChangesAsync();
        Login(3, Permissions.RegisterTournament);
        await Error(403, () => Service.RegisterAsync(1, 1));
    }

    [Fact]
    public async Task ActiveCaptainMemberCanRegister()
    {
        context.TeamMembers.Add(new TeamMember { TeamId = 1, UserId = 3, TeamRole = "CAPTAIN" });
        await context.SaveChangesAsync();
        Login(3, Permissions.RegisterTournament);
        Assert.Equal("PENDING", (await Service.RegisterAsync(1, 1)).RegistrationStatus);
    }

    [Theory]
    [InlineData(-3, -1)]
    [InlineData(1, 3)]
    public async Task ExpiredOrFutureWindowIsRejected(int start, int end)
    {
        var tournament = context.Tournaments.Single();
        tournament.RegistrationStart = TournamentRegistrationService.LocalToday.AddDays(start);
        tournament.RegistrationEnd = TournamentRegistrationService.LocalToday.AddDays(end);
        await context.SaveChangesAsync();
        await Error(409, () => Service.RegisterAsync(1, 1));
    }

    [Fact]
    public async Task DeadlineIncludesEntireVietnamCalendarDay()
    {
        context.Tournaments.Single().RegistrationEnd = TournamentRegistrationService.LocalToday;
        await context.SaveChangesAsync();
        Assert.Equal("PENDING", (await Service.RegisterAsync(1, 1)).RegistrationStatus);
    }

    [Fact]
    public async Task WrongSportAndMissingPermissionAreRejected()
    {
        await Error(400, () => Service.RegisterAsync(1, 4));
        Login(2);
        await Error(403, () => Service.RegisterAsync(1, 1));
    }

    [Fact]
    public async Task OnlyManagerOfThisTournamentCanReviewOrUpdate()
    {
        var registration = await Service.RegisterAsync(1, 1);
        Login(3, Permissions.ManageTournaments);
        await Error(403, () => Service.ReviewAsync(1, registration.Id, "APPROVED"));
        await Error(403, () => Service.UpdateAsync(1, Request()));
        Login(1);
        await Error(403, () => Service.ReviewAsync(1, registration.Id, "APPROVED"));
    }

    [Fact]
    public async Task ReviewCapacityAndApprovedHandoffExcludePendingAndRejected()
    {
        var one = await Service.RegisterAsync(1, 1);
        var two = await Service.RegisterAsync(1, 2);
        var three = await Service.RegisterAsync(1, 3);
        Login(1, Permissions.ManageTournaments);
        await Service.ReviewAsync(1, one.Id, "APPROVED");
        await Service.ReviewAsync(1, two.Id, "APPROVED");
        await Error(409, () => Service.ReviewAsync(1, three.Id, "APPROVED"));
        await Service.ReviewAsync(1, three.Id, "REJECTED");
        await Error(409, () => Service.ReviewAsync(1, three.Id, "APPROVED"));
        Assert.Equal(new[] { 1, 2 }, (await Service.ApprovedTeamsAsync(1)).Select(t => t.TeamId));
        Assert.Equal(2, (await Service.DetailsAsync(1)).ApprovedTeamsCount);
    }

    [Fact]
    public async Task RegistrationVisibilityIsScopedAndAnonymousCannotReadApplications()
    {
        await Service.RegisterAsync(1, 1);
        Assert.Single(await Service.RegistrationsAsync(1));
        Login(3, Permissions.ManageTournaments);
        Assert.Empty(await Service.RegistrationsAsync(1));
        Login(1, Permissions.ManageTournaments);
        Assert.Single(await Service.RegistrationsAsync(1));
        http.HttpContext!.User = new ClaimsPrincipal();
        await Error(401, () => Service.RegistrationsAsync(1));
        Assert.Empty(await Service.ApprovedTeamsAsync(1));
    }

    private static TournamentWriteRequest Request() => new()
    {
        Name = "New Cup", SportId = 1, RegistrationStart = TournamentRegistrationService.LocalToday,
        RegistrationEnd = TournamentRegistrationService.LocalToday.AddDays(1), StartDate = TournamentRegistrationService.LocalToday.AddDays(2),
        EndDate = TournamentRegistrationService.LocalToday.AddDays(3), MaxTeams = 8, EntryFee = 125000
    };

    [Fact]
    public async Task CreateUpdateAndValidationPreserveSingleTournamentModel()
    {
        Login(1, Permissions.ManageTournaments);
        var created = await Service.CreateAsync(Request());
        var request = Request(); request.Name = "Updated"; request.EntryFee = 0;
        var updated = await Service.UpdateAsync(created.Id, request);
        Assert.Equal("Updated", updated.Name);
        Assert.Equal(0, updated.EntryFee);
        Assert.Equal(1, updated.CreatedBy);
        request.RegistrationEnd = request.StartDate.AddDays(1);
        await Error(400, () => Service.UpdateAsync(created.Id, request));
        Assert.Equal(2, context.Tournaments.Count());
    }

    [Fact]
    public async Task CannotChangeSportAfterRegistrationOrRegisterCancelledTournament()
    {
        await Service.RegisterAsync(1, 1);
        Login(1, Permissions.ManageTournaments);
        var request = Request(); request.SportId = 2;
        await Error(409, () => Service.UpdateAsync(1, request));
        request.SportId = 1; request.Status = "CANCELLED";
        await Service.UpdateAsync(1, request);
        Login(2, Permissions.RegisterTournament);
        await Error(409, () => Service.RegisterAsync(1, 2));
    }

    public void Dispose() => context.Dispose();

    [Fact]
    public async Task FeeValidationWorksWithVietnameseLocale()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
            Login(1, Permissions.ManageTournaments);
            Assert.Equal(125000, (await Service.CreateAsync(Request())).EntryFee);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = previous; }
    }
}
