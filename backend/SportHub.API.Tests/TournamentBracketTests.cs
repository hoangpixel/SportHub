using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySql.Data.MySqlClient;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

[Collection("MySQL schema migrations")]
public sealed class TournamentBracketTests
{
    [MySqlVerificationFact]
    public async Task GeneratesEightTeamGroupStageAndRejectsRegeneration()
    {
        await using var fixture = await Fixture.CreateAsync();
        var tournament = await fixture.CreateTournamentAsync(approved: 8);
        Assert.IsType<OkObjectResult>(await fixture.Controller.GenerateBracket(tournament));
        var rounds = await fixture.Store.GetBracketAsync(tournament);
        Assert.Equal(new[] { "Group A", "Group B" }, rounds.Select(round => round.GroupName));
        Assert.All(rounds, round => Assert.Equal(6, round.Matches.Count));
        Assert.All(rounds.SelectMany(round => round.Matches), match => Assert.Null(match.NextMatchId));
        Assert.IsType<BadRequestObjectResult>(await fixture.Controller.GenerateBracket(tournament));
        Assert.Equal(rounds.SelectMany(round => round.Matches).Select(match => match.Id),
            (await fixture.Store.GetBracketAsync(tournament)).SelectMany(round => round.Matches).Select(match => match.Id));
    }

    [MySqlVerificationFact]
    public async Task RejectsInvalidBracketInputsWithoutWritingRounds()
    {
        await using var fixture = await Fixture.CreateAsync();
        foreach (var tournament in new[]
        {
            await fixture.CreateTournamentAsync(approved: 2),
            await fixture.CreateTournamentAsync(approved: 8, status: "REGISTRATION_OPEN"),
            await fixture.CreateTournamentAsync(approved: 8, bracket: "ROUND_ROBIN"),
            await fixture.CreateTournamentAsync(approved: 8, maxTeams: 5)
        })
        {
            Assert.IsType<BadRequestObjectResult>(await fixture.Controller.GenerateBracket(tournament));
            Assert.Empty(await fixture.Store.GetBracketAsync(tournament));
        }
    }

    [MySqlVerificationFact]
    public async Task GeneratesExpectedGroupMatchesForFourToSevenTeams()
    {
        await using var fixture = await Fixture.CreateAsync();
        for (var count = 4; count < 8; count++)
        {
            var tournament = await fixture.CreateTournamentAsync(approved: count);
            Assert.IsType<OkObjectResult>(await fixture.Controller.GenerateBracket(tournament));
            var rounds = await fixture.Store.GetBracketAsync(tournament);
            var matches = rounds.SelectMany(round => round.Matches).ToArray();
            Assert.Equal(new[] { 6, 10, 6, 9 }[count - 4], matches.Length);
            Assert.All(matches, match => Assert.Null(match.NextMatchId));
            Assert.Equal(count, matches.SelectMany(match => new[] { match.Team1Id, match.Team2Id }).Distinct().Count());
        }
    }

    [MySqlVerificationFact]
    public async Task ThreeTeamsPlayEachOpponentAndReceiveRoundRobinPoints()
    {
        await using var fixture = await Fixture.CreateAsync();
        var tournament = await fixture.CreateTournamentAsync(approved: 3);
        Assert.IsType<OkObjectResult>(await fixture.Controller.GenerateBracket(tournament));
        var matches = (await fixture.Store.GetBracketAsync(tournament)).SelectMany(round => round.Matches).ToArray();
        Assert.Equal(3, matches.Length);
        Assert.All(matches, match => Assert.Null(match.NextMatchId));
        Assert.Equal(3, matches.Select(match =>
            (Math.Min(match.Team1Id!.Value, match.Team2Id!.Value), Math.Max(match.Team1Id.Value, match.Team2Id.Value))).Distinct().Count());
        Assert.All(await fixture.Store.GetRoundRobinStandingsAsync(tournament), row => Assert.Equal(0, row.Points));
    }

    [Theory]
    [InlineData(10, 10)]
    [InlineData(11, 10)]
    [InlineData(23, 24)]
    public async Task RejectsInvalidAndOvernightIntervals(int startHour, int endHour)
    {
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var result = await ControllerFor(new(context), 1).ScheduleMatch(1, new()
        {
            CourtId = 1,
            ScheduledStartAt = Fixture.Day.AddHours(startHour),
            ScheduledEndAt = Fixture.Day.AddHours(endHour)
        });
        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task ScheduleRequiresManageMatchesPolicy()
    {
        var action = typeof(TournamentBracketController).GetMethod(nameof(TournamentBracketController.ScheduleMatch))!;
        var policy = Assert.Single(action.GetCustomAttributes(typeof(AuthorizeAttribute), false).Cast<AuthorizeAttribute>()).Policy;
        Assert.Equal(Permissions.ManageMatches, policy);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddPermissionPolicies();
        await using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "ADMIN")], "test"));
        Assert.False((await authorization.AuthorizeAsync(user, null, policy!)).Succeeded);
    }

    [MySqlVerificationFact]
    public async Task RequiresAvailableCourtActiveSundayHoursAndConfiguredDuration()
    {
        await using var fixture = await Fixture.CreateAsync();
        var tournament = await fixture.CreateTournamentAsync();
        var match = await fixture.AddMatchAsync(tournament, 1);
        var day = Fixture.Day;
        var court = fixture.Court;

        Assert.IsType<ForbidResult>(await ControllerFor(fixture.Store, 0).ScheduleMatch(match,
            Request(court.Id, day.AddHours(9), day.AddHours(10))));
        Assert.IsType<NotFoundObjectResult>(await fixture.ScheduleAsync(match, day.AddHours(9), day.AddHours(10), int.MaxValue));
        court.Status = "MAINTENANCE";
        await fixture.Context.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await fixture.ScheduleAsync(match, day.AddHours(9), day.AddHours(10)));
        court.Status = "AVAILABLE";
        await fixture.Context.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await fixture.ScheduleAsync(match, day.AddHours(9), day.AddHours(10)));
        var schedule = new CourtSchedule
        {
            CourtId = court.Id, DayOfWeek = 7, OpenTime = TimeSpan.FromHours(9),
            CloseTime = TimeSpan.FromHours(12), IsActive = false
        };
        fixture.Context.CourtSchedules.Add(schedule);
        await fixture.Context.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await fixture.ScheduleAsync(match, day.AddHours(9), day.AddHours(10)));
        schedule.IsActive = true;
        await fixture.Context.SaveChangesAsync();
        Assert.IsType<ConflictObjectResult>(await fixture.ScheduleAsync(match, day.AddHours(8.5), day.AddHours(9.5)));
        Assert.IsType<ConflictObjectResult>(await fixture.ScheduleAsync(match, day.AddHours(11.5), day.AddHours(12.5)));
        Assert.IsType<BadRequestObjectResult>(await fixture.ScheduleAsync(match, day.AddHours(9), day.AddHours(10.5)));
        Assert.Null((await fixture.ReadMatchAsync(tournament, match)).CourtId);

        var utcStart = DateTime.SpecifyKind(day.AddHours(2), DateTimeKind.Utc);
        Assert.IsType<OkObjectResult>(await fixture.ScheduleAsync(match, utcStart, utcStart.AddHours(1)));
        var scheduled = await fixture.ReadMatchAsync(tournament, match);
        Assert.Equal(court.Id, scheduled.CourtId);
        Assert.Equal(day.AddHours(9), scheduled.ScheduledStartAt);
        Assert.Equal(day.AddHours(10), scheduled.ScheduledEndAt);
    }

    [MySqlVerificationFact]
    public async Task SchedulingFiveMinuteMatchLocksTournamentDuration()
    {
        await using var fixture = await Fixture.CreateAsync();
        var tournament = await fixture.CreateTournamentAsync(status: "ONGOING");
        var match = await fixture.AddMatchAsync(tournament, 1);
        var service = new TournamentRegistrationService(fixture.Context, new(fixture.Context), TimeProvider.System, null!);
        Assert.True((await fixture.Store.GetTournamentByIdAsync(tournament))!.CanEditMatchDuration);
        await service.UpdateMatchDurationAsync(tournament, new() { MatchDurationMinutes = 5 }, fixture.OwnerId);

        fixture.Context.CourtSchedules.Add(new CourtSchedule
        {
            CourtId = fixture.Court.Id, DayOfWeek = 7, OpenTime = TimeSpan.FromHours(23),
            CloseTime = new TimeSpan(23, 59, 0), IsActive = true
        });
        await fixture.Context.SaveChangesAsync();
        var start = Fixture.Day.AddHours(23).AddMinutes(20);
        Assert.IsType<BadRequestObjectResult>(await fixture.ScheduleAsync(match, start, start.AddMinutes(10)));
        Assert.IsType<OkObjectResult>(await fixture.ScheduleAsync(match, start, start.AddMinutes(5)));
        Assert.False((await fixture.Store.GetTournamentByIdAsync(tournament))!.CanEditMatchDuration);
        await Assert.ThrowsAsync<SportHub.API.Exceptions.ConflictException>(() =>
            service.UpdateMatchDurationAsync(tournament, new() { MatchDurationMinutes = 10 }, fixture.OwnerId));
        Assert.Equal(5, (await fixture.Store.GetTournamentByIdAsync(tournament))!.MatchDurationMinutes);
        Assert.Equal(start.AddMinutes(5), (await fixture.ReadMatchAsync(tournament, match)).ScheduledEndAt);
    }

    [MySqlVerificationFact]
    public async Task MatchCanBeScheduledOnNewCourtWithoutPrices()
    {
        await using var fixture = await Fixture.CreateAsync();
        var venue = (await fixture.Context.Venues.FindAsync(fixture.Court.VenueId))!;
        venue.OpenTime = TimeSpan.FromHours(8);
        venue.CloseTime = TimeSpan.FromHours(20);
        await fixture.Context.SaveChangesAsync();
        var usage = new CourtUsageReader(fixture.Context, Microsoft.Extensions.Logging.Abstractions.NullLogger<CourtUsageReader>.Instance);
        var controller = new CourtsController(fixture.Context, usage)
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, fixture.OwnerId.ToString()), new Claim(ClaimTypes.Role, "OWNER")], "test")) }
            }
        };
        var created = Assert.IsType<CreatedAtActionResult>(await controller.CreateCourt(new()
        {
            VenueId = venue.Id, SportId = fixture.Court.SportId, Name = "New tournament court"
        }));
        var court = Assert.IsType<SportHub.API.DTOs.CourtSummaryDto>(created.Value);
        Assert.Equal(7, await fixture.Context.CourtSchedules.CountAsync(row => row.CourtId == court.Id && row.IsActive));
        Assert.False(await fixture.Context.CourtPrices.AnyAsync(row => row.CourtId == court.Id));

        var tournament = await fixture.CreateTournamentAsync();
        var match = await fixture.AddMatchAsync(tournament, 1);
        Assert.IsType<OkObjectResult>(await fixture.ScheduleAsync(match, Fixture.Day.AddHours(9), Fixture.Day.AddHours(10), court.Id));
        Assert.Equal(court.Id, (await fixture.ReadMatchAsync(tournament, match)).CourtId);
        var venues = new VenuesController(fixture.Context, usage) { ControllerContext = controller.ControllerContext };
        Assert.IsType<ConflictObjectResult>(await venues.UpdateVenue(venue.Id, new()
        {
            Name = venue.Name, Address = venue.Address, IsActive = true,
            OpenTime = TimeSpan.FromHours(10), CloseTime = venue.CloseTime
        }));
        Assert.Equal(TimeSpan.FromHours(8), venue.OpenTime);
    }

    [MySqlVerificationFact]
    public async Task RejectsBookingAndMatchOverlapsButAllowsAdjacentIntervals()
    {
        await using var fixture = await Fixture.CreateAsync();
        var day = Fixture.Day;
        fixture.Context.CourtSchedules.Add(new CourtSchedule
        {
            CourtId = fixture.Court.Id, DayOfWeek = 7, OpenTime = TimeSpan.FromHours(8), CloseTime = TimeSpan.FromHours(22)
        });
        var open = TimeSpan.FromHours(9);
        var close = TimeSpan.FromHours(10);
        var slot = await fixture.Context.TimeSlots.FirstOrDefaultAsync(s => s.StartTime == open && s.EndTime == close);
        if (slot is null)
        {
            slot = new TimeSlot { StartTime = open, EndTime = close };
            fixture.Context.TimeSlots.Add(slot);
        }
        await fixture.Context.SaveChangesAsync();
        await using (var transaction = await CourtWriteLock.BeginAsync(fixture.Context, fixture.Court.Id))
        {
            var bookings = new CourtBookingStore(fixture.Context);
            var booking = await bookings.CreateAsync(fixture.OwnerId, fixture.Court.Id, day, Guid.NewGuid().ToString("N"), null,
                [new() { TimeSlotId = slot.Id, StartTime = open, EndTime = close, Price = 100 }]);
            var paidBooking = await fixture.Context.Bookings.SingleAsync(item => item.Id == booking.Id);
            paidBooking.Status = BookingStatus.Confirmed;
            fixture.Context.Payments.Add(new Payment
            {
                BookingId = booking.Id, Amount = booking.TotalAmount, Status = PaymentStatus.Success,
                IsMock = true, PaidAt = DateTime.UtcNow
            });
            await fixture.Context.SaveChangesAsync();
            await transaction!.CommitAsync();
        }
        var tournament = await fixture.CreateTournamentAsync();
        var target = await fixture.AddMatchAsync(tournament, 1);
        await fixture.AddMatchAsync(tournament, 2, "SCHEDULED", day.AddHours(11));
        await fixture.AddMatchAsync(tournament, 3, "IN_PROGRESS", day.AddHours(13));
        foreach (var hour in new[] { 9.5, 11.5, 12.5 })
            Assert.IsType<ConflictObjectResult>(await fixture.ScheduleAsync(target, day.AddHours(hour), day.AddHours(hour + 1)));
        Assert.Null((await fixture.ReadMatchAsync(tournament, target)).CourtId);
        Assert.IsType<OkObjectResult>(await fixture.ScheduleAsync(target, day.AddHours(10), day.AddHours(11)));
        Assert.Equal(day.AddHours(10), (await fixture.ReadMatchAsync(tournament, target)).ScheduledStartAt);
    }

    private static ScheduleMatchRequest Request(int courtId, DateTime start, DateTime end) =>
        new() { CourtId = courtId, ScheduledStartAt = start, ScheduledEndAt = end };

    private static TournamentBracketController ControllerFor(TournamentBracketStore store, int userId) => new(store)
    {
        ControllerContext = new()
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test"))
            }
        }
    };

    private sealed class Fixture(AppDbContext context, User owner, Sport sport, Venue venue, Court court) : IAsyncDisposable
    {
        public static readonly DateTime Day = new(2030, 1, 6); // Sunday
        public AppDbContext Context => context;
        public Court Court => court;
        public int OwnerId => owner.Id;
        public TournamentBracketStore Store { get; } = new(context);
        public TournamentBracketController Controller => ControllerFor(Store, owner.Id);

        public static async Task<Fixture> CreateAsync()
        {
            var connection = Environment.GetEnvironmentVariable("SPORTHUB_TEST_MYSQL")!;
            Assert.StartsWith("sporthub_module2_verify_", new MySqlConnectionStringBuilder(connection).Database);
            var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection).Options);
            var suffix = Guid.NewGuid().ToString("N")[..12];
            var names = new[] { Permissions.ManageTournaments, Permissions.ManageMatches };
            var permissions = await context.Permissions.Where(permission => names.Contains(permission.Name)).ToListAsync();
            permissions.AddRange(names.Where(name => permissions.All(permission => permission.Name != name))
                .Select(name => new Permission { Name = name }).ToArray());
            var role = new Role { Name = "UC10_" + suffix };
            await context.Database.ExecuteSqlRawAsync("INSERT INTO Roles(Name,CreatedAt) VALUES('ADMIN',UTC_TIMESTAMP()) ON DUPLICATE KEY UPDATE Name='ADMIN'");
            var admin = await context.Roles.SingleAsync(item => item.Name == "ADMIN");
            var owner = new User
            {
                Username = "uc10_" + suffix, Email = suffix + "@example.test",
                UserRoles = [new UserRole { Role = role }, new UserRole { Role = admin }]
            };
            context.RolePermissions.AddRange(permissions.Select(permission => new RolePermission { Role = role, Permission = permission }));
            var sport = new Sport { Name = "UC10_" + suffix };
            var venue = new Venue { Owner = owner, Name = "UC10 arena", Address = "Test" };
            var court = new Court { Venue = venue, Sport = sport, Name = "UC10 court", Status = "AVAILABLE" };
            context.Courts.Add(court);
            await context.SaveChangesAsync();
            return new(context, owner, sport, venue, court);
        }

        public async Task<int> CreateTournamentAsync(int approved = 0, string status = "REGISTRATION_CLOSED",
            string bracket = "SINGLE_ELIMINATION", int maxTeams = 8)
        {
            var name = Guid.NewGuid().ToString("N");
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO tournaments (sport_id,venue_id,created_by,name,start_date,end_date,status,bracket_type,max_teams,match_duration_minutes,is_ranked)
                VALUES ({sport.Id},{venue.Id},{owner.Id},{name},{Day},{Day},{status},{bracket},{maxTeams},60,0)
                """);
            var id = await context.Database.SqlQuery<int>($"SELECT id AS Value FROM tournaments WHERE name={name}").SingleAsync();
            if (approved == 0) return id;
            var teams = Enumerable.Range(1, 8).Reverse()
                .Select(seed => new Team { Name = $"Seed {seed}", OwnerUserId = owner.Id, SportId = sport.Id }).ToArray();
            // Reuse teams from previous tournaments so their seed order remains independent of insertion order.
            var existing = await context.Teams.Where(team => team.SportId == sport.Id).OrderByDescending(team => team.Name).ToArrayAsync();
            if (existing.Length == 0)
            {
                context.Teams.AddRange(teams);
                await context.SaveChangesAsync();
            }
            else teams = existing;
            for (var index = 0; index < teams.Length; index++)
            {
                var seed = 8 - index;
                var registration = seed <= approved ? "APPROVED" : "PENDING";
                await context.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO tournament_teams (tournament_id,team_id,registration_status,seed_number)
                    VALUES ({id},{teams[index].Id},{registration},{seed})
                    """);
            }
            return id;
        }

        public async Task<int> AddMatchAsync(int tournament, int number, string status = "SCHEDULED", DateTime? start = null)
        {
            if (number == 1)
                await context.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO tournament_rounds (tournament_id,round_number) VALUES ({tournament},1)");
            var round = await context.Database.SqlQuery<int>($"SELECT id AS Value FROM tournament_rounds WHERE tournament_id={tournament}").SingleAsync();
            int? courtId = start.HasValue ? court.Id : null;
            await context.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO matches (tournament_id,round_id,match_number,status,court_id,scheduled_start_at,scheduled_end_at)
                VALUES ({tournament},{round},{number},{status},{courtId},{start},{start?.AddHours(1)})
                """);
            return await context.Database.SqlQuery<int>($"SELECT id AS Value FROM matches WHERE round_id={round} AND match_number={number}").SingleAsync();
        }

        public Task<IActionResult> ScheduleAsync(int match, DateTime start, DateTime end, int? courtId = null) =>
            Controller.ScheduleMatch(match, Request(courtId ?? court.Id, start, end));

        public async Task<TournamentMatchDto> ReadMatchAsync(int tournament, int match) =>
            (await Store.GetBracketAsync(tournament)).SelectMany(round => round.Matches).Single(row => row.Id == match);

        public ValueTask DisposeAsync() => context.DisposeAsync();
    }
}
