using Microsoft.EntityFrameworkCore.Migrations.Operations;
using MySql.Data.MySqlClient;
using SportHub.API.Migrations;
using Xunit;

namespace SportHub.API.Tests;

public sealed class BookingConsolidationMySqlFactAttribute : FactAttribute
{
    public BookingConsolidationMySqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SPORTHUB_BOOKING_CONSOLIDATION_TEST_MYSQL")))
            Skip = "Requires an empty disposable sporthub_booking_merge_verify_* database.";
    }
}

public sealed class BookingDetailConsolidationMySqlTests
{
    [BookingConsolidationMySqlFact]
    public async Task ImportsCollidingIdsPreservesMetadataAndRetriesWithoutDuplicatingRows()
    {
        var target = new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("SPORTHUB_BOOKING_CONSOLIDATION_TEST_MYSQL"))
        {
            AllowUserVariables = true
        };
        Assert.StartsWith("sporthub_booking_merge_verify_", target.Database);
        await using var connection = new MySqlConnection(target.ConnectionString);
        await connection.OpenAsync();
        async Task Execute(string sql)
        {
            await using var command = new MySqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();
        }
        async Task<long> Scalar(string sql)
        {
            await using var command = new MySqlCommand(sql, connection);
            return Convert.ToInt64(await command.ExecuteScalarAsync());
        }
        async Task Consolidate()
        {
            foreach (var operation in new ConsolidateBookingDetails().UpOperations.Cast<SqlOperation>())
                await Execute(operation.Sql);
        }
        const string legacyTable = """
            CREATE TABLE booking_details (
                id int PRIMARY KEY, booking_id int NOT NULL, court_id int NOT NULL, time_slot_id int NOT NULL,
                booking_date date NOT NULL, unit_price decimal(12,2) NOT NULL, created_at datetime NULL
            ) ENGINE=InnoDB;
            """;
        const string legacyRows = """
            INSERT INTO booking_details VALUES
                (1,1,1,1,'2030-01-02',150,'2029-12-01 10:30:00'),
                (2,1,1,1,'2030-01-03',200,NULL),
                (3,1,1,1,'2030-01-03',200,NULL);
            """;
        Assert.Equal(0, await Scalar("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()"));
        await Execute("""
            CREATE TABLE Bookings (Id int PRIMARY KEY) ENGINE=InnoDB;
            CREATE TABLE courts (id int PRIMARY KEY) ENGINE=InnoDB;
            CREATE TABLE time_slots (id int PRIMARY KEY) ENGINE=InnoDB;
            CREATE TABLE BookingDetails (
                Id int PRIMARY KEY AUTO_INCREMENT, BookingId int NOT NULL, CourtId int NOT NULL,
                TimeSlotId int NOT NULL, Date datetime(6) NOT NULL, Price decimal(18,2) NOT NULL,
                FOREIGN KEY (BookingId) REFERENCES Bookings(Id)
            ) ENGINE=InnoDB;
            INSERT INTO Bookings VALUES (1);
            INSERT INTO courts VALUES (1);
            INSERT INTO time_slots VALUES (1);
            INSERT INTO BookingDetails VALUES (1,1,1,1,'2030-01-01',100);
            """);
        await Execute(legacyTable + legacyRows);
        await Consolidate();
        Assert.Equal(4, await Scalar("SELECT COUNT(*) FROM BookingDetails"));
        Assert.Equal(100, await Scalar("SELECT Price FROM BookingDetails WHERE Id=1"));
        Assert.Equal(1, await Scalar("SELECT COUNT(*) FROM BookingDetails WHERE LegacyDetailId=1 AND Id<>1 AND CreatedAt='2029-12-01 10:30:00' AND Price=150"));
        Assert.Equal(2, await Scalar("SELECT COUNT(*) FROM BookingDetails WHERE LegacyDetailId IN (2,3) AND CreatedAt IS NULL AND Price=200"));
        Assert.Equal(0, await Scalar("SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='booking_details'"));
        await Consolidate();
        Assert.Equal(4, await Scalar("SELECT COUNT(*) FROM BookingDetails"));

        // A failed DROP can leave the imported source in place. Replaying preserves IDs and row counts.
        await Execute(legacyTable + legacyRows);
        await Consolidate();
        Assert.Equal(4, await Scalar("SELECT COUNT(*) FROM BookingDetails"));

        await Execute(legacyTable + legacyRows);
        await Execute("UPDATE BookingDetails SET Price=999 WHERE LegacyDetailId=1");
        await Assert.ThrowsAsync<MySqlException>(Consolidate);
        Assert.Equal(3, await Scalar("SELECT COUNT(*) FROM booking_details"));
        Assert.Equal(999, await Scalar("SELECT Price FROM BookingDetails WHERE LegacyDetailId=1"));
        await Execute("UPDATE BookingDetails SET Price=150 WHERE LegacyDetailId=1");
        await Execute("CREATE TABLE legacy_reference (detail_id int, FOREIGN KEY (detail_id) REFERENCES booking_details(id)) ENGINE=InnoDB");
        await Assert.ThrowsAsync<MySqlException>(Consolidate);
        Assert.Equal(3, await Scalar("SELECT COUNT(*) FROM booking_details"));
        await Execute("DROP TABLE legacy_reference");
        await Execute("INSERT INTO booking_details VALUES (4,999,1,1,'2030-02-01',100,NULL)");
        await Assert.ThrowsAsync<MySqlException>(Consolidate);
        Assert.Equal(4, await Scalar("SELECT COUNT(*) FROM BookingDetails"));
        Assert.Equal(4, await Scalar("SELECT COUNT(*) FROM booking_details"));
        await Execute("DELETE FROM booking_details WHERE id=4");
        await Consolidate();
        Assert.Equal(4, await Scalar("SELECT COUNT(*) FROM BookingDetails"));
        await Execute(legacyTable);
        await Consolidate();
        Assert.Equal(4, await Scalar("SELECT COUNT(*) FROM BookingDetails"));
    }
}
