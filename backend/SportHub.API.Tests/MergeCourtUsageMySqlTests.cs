using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class MergeMySqlFactAttribute : FactAttribute
{
    public MergeMySqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPORTHUB_MERGE_TEST_MYSQL")))
            Skip = "Requires an empty disposable sporthub_merge_verify_* database.";
    }
}

// MySQL's EF provider uses a server-wide __EFMigrationsLock, even for separate databases.
[Collection("MySQL schema migrations")]
public sealed class MergeCourtUsageMySqlTests
{
    [MergeMySqlFact]
    public async Task UpgradePreservesLegacyOccupancyAndReadsAllSourcesFailClosed()
    {
        var target = new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("SPORTHUB_MERGE_TEST_MYSQL"))
        {
            AllowUserVariables = true
        };
        Assert.StartsWith("sporthub_merge_verify_", target.Database);
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseMySQL(target.ConnectionString).Options);
        await db.GetService<IMigrator>().MigrateAsync("20261113094247_AddUc07MatchOccupancy");
        // Seed with the old schema before the current entity model is available.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Users (Username, Email, PasswordHash, Status, CreatedAt)
            VALUES ('merge_owner', 'merge_owner@example.test', 'fixture-only', {(int)UserStatus.Active}, UTC_TIMESTAMP());
            INSERT INTO Sports (Name, Status, CreatedAt, DefaultMatchDurationMinutes)
            VALUES ('Merge fixture', 'ACTIVE', UTC_TIMESTAMP(), 60);
            INSERT INTO venues (owner_id, name, address)
            SELECT Id, 'Merge fixture', 'Isolated test' FROM Users WHERE Username = 'merge_owner';
            INSERT INTO courts (venue_id, sport_id, name)
            SELECT venues.id, Sports.Id, 'Merge court' FROM venues CROSS JOIN Sports
            WHERE venues.name = 'Merge fixture' AND Sports.Name = 'Merge fixture';
            """);
        var courtId = await db.Database.SqlQuery<int>($"SELECT id AS Value FROM courts WHERE name = {"Merge court"}").SingleAsync();
        var day = DateTime.SpecifyKind(CourtUsageReader.LocalNow.Date.AddDays(2), DateTimeKind.Unspecified);
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO matches (court_id, scheduled_start_at, scheduled_end_at) VALUES ({courtId}, {day.AddHours(8)}, {day.AddHours(9)})");
        await db.Database.MigrateAsync();
        Assert.False(db.Database.HasPendingModelChanges());
        var court = await db.Courts.Include(item => item.Sport).Include(item => item.Venue).ThenInclude(item => item!.Owner)
            .SingleAsync(item => item.Id == courtId);
        var venue = court.Venue!;
        var sport = court.Sport!;
        var owner = venue.Owner!;
        var reader = new CourtUsageReader(db, NullLogger<CourtUsageReader>.Instance);
        var legacy = await reader.ReadAsync(court.Id, day, day.AddDays(1));
        Assert.True(legacy.IsKnown);
        Assert.Equal(day.AddHours(8), Assert.Single(legacy.Reservations).Start);

        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO tournaments (sport_id, venue_id, created_by, name, start_date, end_date, match_duration_minutes) VALUES ({sport.Id}, {venue.Id}, {owner.Id}, 'Merge fixture', {day}, {day}, 60)");
        await db.Database.ExecuteSqlRawAsync("INSERT INTO tournament_rounds (tournament_id, round_number) SELECT id, 1 FROM tournaments");
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO matches (tournament_id, round_id, court_id, match_number, scheduled_start_at, scheduled_end_at) SELECT tournament_id, id, {court.Id}, 1, {day.AddHours(10)}, {day.AddHours(11)} FROM tournament_rounds");
        var slot = new TimeSlot { StartTime = TimeSpan.FromHours(12), EndTime = TimeSpan.FromHours(13) };
        db.TimeSlots.Add(slot);
        await db.SaveChangesAsync();
        var booking = new Booking { User = owner, BookingCode = "MERGE-BOOKING", BookingDate = day, Status = BookingStatus.Confirmed,
            BookingDetails = [new BookingDetail { CourtId = court.Id, TimeSlotId = slot.Id, Date = day, Price = 100 }] };
        db.Bookings.Add(booking);
        await db.SaveChangesAsync();
        var active = new CourtUseSession { CourtId = court.Id, ActiveCourtId = court.Id,
            BookingDetailId = booking.BookingDetails.Single().Id, StartedByUserId = owner.Id,
            StartedAt = day.AddHours(14).AddHours(-7), ScheduledEndAt = day.AddHours(15).AddHours(-7) };
        db.CourtUseSessions.Add(active);
        await db.SaveChangesAsync();
        var all = await reader.ReadAsync(court.Id, day, day.AddDays(1));
        Assert.True(all.IsKnown);
        Assert.Equal(4, all.Reservations.Count);
        Assert.Single(all.Reservations, window => window.MatchId.HasValue);
        Assert.True(await reader.HasCourtHistoryAsync(court.Id));

        owner.UserRoles.Add(new UserRole { Role = new Role { Name = "ADMIN",
            RolePermissions = [new RolePermission { Permission = new Permission { Name = Permissions.ManageMatches } }] } });
        await db.SaveChangesAsync();
        var matchId = all.Reservations.Single(window => window.MatchId.HasValue).MatchId!.Value;
        db.CourtSchedules.Add(new CourtSchedule { CourtId = court.Id, DayOfWeek = day.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)day.DayOfWeek, OpenTime = TimeSpan.Zero, CloseTime = TimeSpan.FromHours(23), IsActive = true });
        await db.SaveChangesAsync();
        var scheduler = new TournamentBracketStore(db, usage: reader);
        Assert.Equal(200, (await scheduler.ScheduleMatchAsync(matchId, court.Id, day.AddHours(10), day.AddHours(11), owner.Id)).StatusCode);
        foreach (var hour in new[] { 8, 12, 14 })
        {
            var overlap = await scheduler.ScheduleMatchAsync(matchId, court.Id, day.AddHours(hour), day.AddHours(hour + 1), owner.Id);
            Assert.True(overlap.StatusCode == 409, $"Expected an occupancy conflict at {hour}:00, got {overlap.StatusCode}: {overlap.ErrorMessage}");
        }

        await db.Database.ExecuteSqlRawAsync("RENAME TABLE booking_match_occupancy TO missing_occupancy_fixture");
        try
        {
            Assert.False((await reader.ReadAsync(court.Id, day, day.AddDays(1))).IsKnown);
            Assert.Equal("OccupancyUnknown", (await scheduler.ScheduleMatchAsync(matchId, court.Id,
                day.AddHours(16), day.AddHours(17), owner.Id)).ErrorMessage);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("RENAME TABLE missing_occupancy_fixture TO booking_match_occupancy");
        }
    }
}
