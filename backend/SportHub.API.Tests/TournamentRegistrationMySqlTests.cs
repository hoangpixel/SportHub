using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.Data.MySqlClient;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class TournamentMySqlFactAttribute : FactAttribute
{
    public TournamentMySqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPORTHUB_TOURNAMENT_TEST_MYSQL")))
            Skip = "Run tests/Run-TournamentValidation.ps1 against a separate disposable MySQL instance.";
    }
}

public sealed class TournamentRegistrationMySqlTests
{
    [TournamentMySqlFact]
    public async Task MigratedMySqlWorkflowCapacityRaceDuplicateRaceAndBracketLock()
    {
        var connection = Environment.GetEnvironmentVariable("SPORTHUB_TOURNAMENT_TEST_MYSQL")!;
        Assert.StartsWith("sporthub_tournament_verify_", new MySqlConnectionStringBuilder(connection).Database);
        AppDbContext Db() => new(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection).Options);
        await using var db = Db();
        Assert.False(db.Database.HasPendingModelChanges());
        await db.Database.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        await db.GetService<IMigrator>().MigrateAsync("20261110053053_AddTeamInvitations");
        await db.Database.MigrateAsync();

        var manager = new User { Username = "tournament_manager", Email = "manager@example.test" };
        var captain = new User { Username = "tournament_captain", Email = "captain@example.test" };
        var outsider = new User { Username = "tournament_outsider", Email = "outsider@example.test" };
        var staff = new Role { Name = "STAFF" };
        var userRole = new Role { Name = "USER" };
        var hasher = new PasswordHasher<User>();
        foreach (var user in new[] { manager, captain, outsider }) user.PasswordHash = hasher.HashPassword(user, "Tournament_Test_2026!");
        db.Users.AddRange(manager, captain, outsider);
        db.UserRoles.AddRange(new UserRole { User = manager, Role = staff }, new UserRole { User = outsider, Role = staff }, new UserRole { User = captain, Role = userRole });
        foreach (var name in new[] { Permissions.ManageTournaments, Permissions.ViewTournaments, Permissions.ViewTeams, Permissions.RegisterTournament })
        {
            var permission = new Permission { Name = name };
            db.RolePermissions.Add(new RolePermission { Role = staff, Permission = permission });
            if (name != Permissions.ManageTournaments)
                db.RolePermissions.Add(new RolePermission { Role = userRole, Permission = permission });
        }
        var sport = new Sport { Name = "Tournament Football", Status = "ACTIVE" };
        var otherSport = new Sport { Name = "Tournament Tennis", Status = "ACTIVE" };
        var venue = new Venue { Owner = manager, Name = "Tournament Test Arena", Address = "Test only" };
        db.Sports.AddRange(sport, otherSport);
        db.Venues.Add(venue);
        await db.SaveChangesAsync();
        var teams = Enumerable.Range(1, 5).Select(number => new Team { Name = "Tournament Team " + number, SportId = number == 5 ? otherSport.Id : sport.Id, OwnerUserId = captain.Id }).ToArray();
        db.Teams.AddRange(teams);
        await db.SaveChangesAsync();

        TournamentRegistrationService Service(AppDbContext context, int viewer, params string[] permissions) => new(context, new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, viewer.ToString()) }.Concat(permissions.Select(p => new Claim("permission", p))), "test")) }
        });
        async Task<TResult> Call<TResult>(int viewer, string permission, Func<TournamentRegistrationService, Task<TResult>> action)
        {
            await using var request = Db();
            return await action(Service(request, viewer, permission));
        }
        async Task<int> Status(Func<Task> action)
        {
            try { await action(); return 200; }
            catch (TournamentException exception) { return exception.StatusCode; }
        }
        TournamentWriteRequest Configuration() => new()
        {
            Name = "MySQL Cup", SportId = sport.Id, VenueId = venue.Id,
            RegistrationStart = TournamentRegistrationService.LocalToday.AddDays(-1), RegistrationEnd = TournamentRegistrationService.LocalToday.AddDays(1),
            StartDate = TournamentRegistrationService.LocalToday.AddDays(2), EndDate = TournamentRegistrationService.LocalToday.AddDays(3), MaxTeams = 2
        };
        var tournament = await Call(manager.Id, Permissions.ManageTournaments, s => s.CreateAsync(Configuration()));
        var one = await Call(captain.Id, Permissions.RegisterTournament, s => s.RegisterAsync(tournament.Id, teams[0].Id));
        var two = await Call(captain.Id, Permissions.RegisterTournament, s => s.RegisterAsync(tournament.Id, teams[1].Id));
        var three = await Call(captain.Id, Permissions.RegisterTournament, s => s.RegisterAsync(tournament.Id, teams[2].Id));
        Assert.Equal(403, await Status(() => Call(outsider.Id, Permissions.RegisterTournament, s => s.RegisterAsync(tournament.Id, teams[3].Id))));
        Assert.Equal(400, await Status(() => Call(captain.Id, Permissions.RegisterTournament, s => s.RegisterAsync(tournament.Id, teams[4].Id))));
        Assert.Equal(403, await Status(() => Call(outsider.Id, Permissions.ManageTournaments, s => s.ReviewAsync(tournament.Id, one.Id, "APPROVED"))));
        await Call(manager.Id, Permissions.ManageTournaments, s => s.ReviewAsync(tournament.Id, one.Id, "APPROVED"));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<int> Approve(int registrationId) { await gate.Task; return await Status(() => Call(manager.Id, Permissions.ManageTournaments, s => s.ReviewAsync(tournament.Id, registrationId, "APPROVED"))); }
        var first = Approve(two.Id); var second = Approve(three.Id); gate.SetResult();
        var results = await Task.WhenAll(first, second);
        Assert.Single(results, status => status == 200);
        Assert.Single(results, status => status == 409);
        Assert.Equal(2, await db.TournamentTeams.CountAsync(t => t.TournamentId == tournament.Id && t.RegistrationStatus == "APPROVED"));
        var pending = await db.TournamentTeams.AsNoTracking().SingleAsync(t => t.TournamentId == tournament.Id && t.RegistrationStatus == "PENDING");
        await Call(manager.Id, Permissions.ManageTournaments, s => s.ReviewAsync(tournament.Id, pending.Id, "REJECTED"));
        Assert.All(await Service(db, captain.Id).ApprovedTeamsAsync(tournament.Id), r => Assert.Equal("APPROVED", r.RegistrationStatus));
        Assert.Equal(2, (await Service(db, captain.Id).ApprovedTeamsAsync(tournament.Id)).Count);
        Assert.Empty(await Service(db, outsider.Id).RegistrationsAsync(tournament.Id));
        var reduced = Configuration(); reduced.MaxTeams = 2;
        await Call(manager.Id, Permissions.ManageTournaments, s => s.UpdateAsync(tournament.Id, reduced));

        var duplicateCup = await Call(manager.Id, Permissions.ManageTournaments, s => s.CreateAsync(Configuration()));
        var duplicateResults = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Status(() => Call(captain.Id, Permissions.RegisterTournament, s => s.RegisterAsync(duplicateCup.Id, teams[0].Id)))));
        Assert.Single(duplicateResults, status => status == 200);
        Assert.Single(duplicateResults, status => status == 409);
        Assert.Single(await db.TournamentTeams.Where(t => t.TournamentId == duplicateCup.Id).ToListAsync());
        var expiredConfig = Configuration(); expiredConfig.RegistrationEnd = TournamentRegistrationService.LocalToday.AddDays(-1);
        var expired = await Call(manager.Id, Permissions.ManageTournaments, s => s.CreateAsync(expiredConfig));
        Assert.Equal(409, await Status(() => Call(captain.Id, Permissions.RegisterTournament, s => s.RegisterAsync(expired.Id, teams[0].Id))));

        await db.Database.ExecuteSqlRawAsync("CREATE TABLE tournament_rounds (id int PRIMARY KEY AUTO_INCREMENT, tournament_id int NOT NULL)");
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO tournament_rounds(tournament_id) VALUES ({duplicateCup.Id})");
        Assert.True(await Service(db, manager.Id).HasBracketAsync(duplicateCup.Id));
        Assert.Equal(409, await Status(() => Call(captain.Id, Permissions.RegisterTournament, s => s.RegisterAsync(duplicateCup.Id, teams[1].Id))));
        var duplicateRegistration = await db.TournamentTeams.SingleAsync(t => t.TournamentId == duplicateCup.Id);
        Assert.Equal(409, await Status(() => Call(manager.Id, Permissions.ManageTournaments, s => s.ReviewAsync(duplicateCup.Id, duplicateRegistration.Id, "APPROVED"))));
        Assert.Equal(409, await Status(() => Call(manager.Id, Permissions.ManageTournaments, s => s.UpdateAsync(duplicateCup.Id, Configuration()))));
        await db.Database.ExecuteSqlRawAsync("DROP TABLE tournament_rounds");
    }
}
