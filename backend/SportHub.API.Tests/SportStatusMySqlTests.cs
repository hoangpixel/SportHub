using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MySql.Data.MySqlClient;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs.Booking;
using SportHub.API.DTOs.Sport;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

[Collection("MySQL schema migrations")]
public sealed class SportStatusMySqlTests
{
    [MySqlVerificationFact]
    public async Task StatusChangesProtectActiveWorkAndPreserveRanksAndHistory()
    {
        var connection = Environment.GetEnvironmentVariable("SPORTHUB_TEST_MYSQL")!;
        Assert.StartsWith("sporthub_module2_verify_", new MySqlConnectionStringBuilder(connection).Database);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseMySQL(connection).Options;
        await using var db = new AppDbContext(options);
        var service = new SportService(new SportRepository(db));
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var role = await db.Roles.SingleOrDefaultAsync(item => item.Name == "USER") ?? new Role { Name = "USER" };
        var player = new User
        {
            Username = $"sport_player_{suffix}",
            Email = $"sport_player_{suffix}@example.test",
            Status = UserStatus.Active,
            UserRoles = [new UserRole { Role = role }]
        };
        db.Users.Add(player);
        await db.SaveChangesAsync();
        var sport = await service.CreateAsync(new CreateSportRequest
        {
            Name = $"Sport status {suffix}",
            Description = "Fixture",
            DefaultMatchDurationMinutes = 45
        });
        var rank = await db.UserSportRanks.SingleAsync(item => item.UserId == player.Id && item.SportId == sport.Id);
        Assert.Equal((0, RankTier.IRON), (rank.RatingPoints, rank.RankTier));
        rank.RatingPoints = 421;
        rank.RankedMatches = 3;
        rank.Wins = 2;
        var venue = new Venue { OwnerId = player.Id, Name = $"Venue {suffix}", Address = "Fixture" };
        var court = new Court { Venue = venue, SportId = sport.Id, Name = $"Court {suffix}" };
        var tomorrow = VenueClock.System.LocalNow.Date.AddDays(1);
        var start = TimeSpan.FromHours(9);
        var end = TimeSpan.FromHours(10);
        var slot = await db.TimeSlots.SingleOrDefaultAsync(item => item.StartTime == start && item.EndTime == end);
        if (slot is null)
        {
            slot = new TimeSlot { StartTime = start, EndTime = end };
            db.TimeSlots.Add(slot);
        }
        db.Courts.Add(court);
        await db.SaveChangesAsync();
        db.CourtSchedules.Add(new CourtSchedule
        {
            CourtId = court.Id, DayOfWeek = tomorrow.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)tomorrow.DayOfWeek,
            IsActive = true, OpenTime = slot.StartTime, CloseTime = slot.EndTime
        });
        db.CourtPrices.Add(new CourtPrice { CourtId = court.Id, TimeSlotId = slot.Id, Price = 100000 });
        var booking = new Booking
        {
            UserId = player.Id, BookingDate = tomorrow, Status = BookingStatus.Confirmed,
            BookingType = "OPEN_PLAY",
            BookingDetails = [new BookingDetail { Date = tomorrow, CourtId = court.Id, TimeSlotId = slot.Id }]
        };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();

        var blocked = await Assert.ThrowsAsync<ConflictException>(() => service.UpdateStatusAsync(sport.Id, "INACTIVE"));
        Assert.Contains("Open Play", blocked.Message);
        Assert.Contains(await service.GetAllAsync(activeOnly: true), item => item.Id == sport.Id);
        booking.Status = BookingStatus.Cancelled;
        await db.SaveChangesAsync();

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO tournaments(sport_id,venue_id,created_by,name,start_date,end_date,status)
            VALUES ({sport.Id},{venue.Id},{player.Id},{"Tournament " + suffix},{tomorrow},{tomorrow},'DRAFT')
            """);
        await Assert.ThrowsAsync<ConflictException>(() => service.UpdateAsync(sport.Id, new UpdateSportRequest
        {
            Name = sport.Name,
            Status = "INACTIVE"
        }));
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE tournaments SET status='CANCELLED' WHERE sport_id={sport.Id}");

        Assert.Equal(Permissions.UpdateSport, typeof(AdminSportsController).GetMethod(nameof(AdminSportsController.UpdateStatus))!
            .GetCustomAttribute<AuthorizeAttribute>()!.Policy);
        var disabled = Assert.IsType<SportResponse>(await service.UpdateStatusAsync(sport.Id, "inactive"));
        Assert.Equal("INACTIVE", disabled.Status);
        Assert.Equal(sport.Description, disabled.Description);
        Assert.Equal(45, disabled.DefaultMatchDurationMinutes);
        var persisted = await db.Sports.AsNoTracking().SingleAsync(item => item.Id == sport.Id);
        Assert.Equal(persisted.UpdatedAt, (await service.UpdateStatusAsync(sport.Id, "INACTIVE"))!.UpdatedAt);
        Assert.DoesNotContain(await service.GetAllAsync(activeOnly: true), item => item.Id == sport.Id);
        Assert.Contains((await service.GetPagedAsync(1, 10, sport.Name, "INACTIVE")).Items,
            item => item.Id == sport.Id);
        Assert.Contains(await service.GetAllAsync(), item => item.Id == sport.Id);
        Assert.Equal("INACTIVE", (await service.GetByIdAsync(sport.Id))!.Status);
        Assert.Equal("CANCELLED", await db.Database.SqlQuery<string>(
            $"SELECT status AS Value FROM tournaments WHERE sport_id={sport.Id}").SingleAsync());
        Assert.True(await db.Bookings.AnyAsync(item => item.Id == booking.Id));
        await Assert.ThrowsAsync<TeamException>(() => new TeamRepository(db).AddAsync(
            new Team { Name = "Blocked", SportId = sport.Id, OwnerUserId = player.Id }));

        var request = new CreateBookingRequest
        {
            CourtId = court.Id, Date = tomorrow, RequestId = Guid.NewGuid(), TimeSlotIds = [slot.Id], Phone = "0901234567"
        };
        var rejected = await Assert.ThrowsAsync<BookingRequestException>(() => CreateWriter(db).CreateAsync(player.Id, request));
        Assert.Equal(404, rejected.StatusCode);

        var newPlayer = new User
        {
            Username = $"sport_new_{suffix}",
            Email = $"sport_new_{suffix}@example.test",
            Status = UserStatus.Active,
            UserRoles = [new UserRole { Role = role }]
        };
        db.Users.Add(newPlayer);
        await db.SaveChangesAsync();
        var activated = (await service.UpdateStatusAsync(sport.Id, "ACTIVE"))!;
        Assert.Equal("ACTIVE", activated.Status);
        Assert.Equal(1, activated.RankInitialization!.Created);
        Assert.False(activated.RankInitialization.Deferred);
        Assert.Null((await service.UpdateStatusAsync(sport.Id, "ACTIVE"))!.RankInitialization);
        Assert.Equal(1, await db.UserSportRanks.CountAsync(item => item.UserId == newPlayer.Id && item.SportId == sport.Id));
        await db.Entry(rank).ReloadAsync();
        Assert.Equal((421, 3, 2), (rank.RatingPoints, rank.RankedMatches, rank.Wins));

        var now = DateTime.UtcNow;
        var season = new RankSeason(sport.Id, 1, "Season fixture", now.AddDays(-5), now.AddDays(-1), now.AddDays(-6));
        db.RankSeasons.Add(season);
        await db.SaveChangesAsync();
        var seasonConflict = await Assert.ThrowsAsync<ConflictException>(() => service.UpdateStatusAsync(sport.Id, "INACTIVE"));
        Assert.Contains("mùa xếp hạng", seasonConflict.Message);
        db.RankSeasonVoidAudits.Add(new RankSeasonVoidAudit(season, player.Id, "B", "Fixture", now, new string('a', 64)));
        await db.SaveChangesAsync();
        season.TransitionTo(RankSeasonStatus.VOIDED, now);
        await db.SaveChangesAsync();

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO booking_match_occupancy(court_id,scheduled_start_at,scheduled_end_at,status)
            VALUES ({court.Id},{tomorrow.Add(start)},{tomorrow.Add(end)},'SCHEDULED')
            """);
        var matchConflict = await Assert.ThrowsAsync<ConflictException>(() => service.UpdateStatusAsync(sport.Id, "INACTIVE"));
        Assert.Contains("lịch thi đấu", matchConflict.Message);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE booking_match_occupancy SET status='CANCELLED' WHERE court_id={court.Id}");

        await using var other = new AppDbContext(options);
        var tryDisable = Record.ExceptionAsync(() => service.UpdateStatusAsync(sport.Id, "INACTIVE"));
        var tryBook = Record.ExceptionAsync(() => CreateWriter(other).CreateAsync(player.Id, request));
        await Task.WhenAll(tryDisable, tryBook);
        if (tryDisable.Result is null)
            Assert.Equal(404, Assert.IsType<BookingRequestException>(tryBook.Result).StatusCode);
        else
        {
            Assert.IsType<ConflictException>(tryDisable.Result);
            Assert.Null(tryBook.Result);
        }
    }

    private static PrivateBookingWriter CreateWriter(AppDbContext db) =>
        new(db, new CourtUsageReader(db, NullLogger<CourtUsageReader>.Instance), new CourtBookingStore(db));
}
