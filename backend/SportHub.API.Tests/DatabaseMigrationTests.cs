using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace SportHub.API.Tests;

public sealed class DatabaseMigrationTests
{
    private static AppDbContext CreateContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=127.0.0.1;Database=migration_model_only;User=unused;Password=unused;")
            .Options);

    [Fact]
    public void MigrationChainExtendsDevelopWithoutLegacyDuplicateTables()
    {
        using var context = CreateContext();
        Assert.Equal(new[]
        {
            "20260907092958_InitialCreate",
            "20260907135558_AddUserAuthenticationTables",
            "20260908141017_AddPermissionAuthorization",
            "20261003013323_AddDefaultMatchDurationMinutesToSport",
            "20261019060429_ConfigureUserSportRankAndSupportChat",
            "20261103092135_IntegrateVenueCourtSchedule",
            "20261103100447_AddVenueStaffAndCourtOperations",
            "20261119082232_PersistCourtPricePeakHours"
        }, context.Database.GetMigrations());
    }

    [Fact]
    public void SnapshotMatchesIntegratedModel()
    {
        using var context = CreateContext();
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public void PeakMigrationAddsOnlyNullableMetadataWithoutGuessingLegacyData()
    {
        var operations = new PersistCourtPricePeakHours().UpOperations;
        Assert.Equal(3, operations.Count);
        Assert.All(operations, operation => {
            var column = Assert.IsType<AddColumnOperation>(operation);
            Assert.Equal("court_prices", column.Table);
            Assert.True(column.IsNullable);
            Assert.Null(column.DefaultValue);
            Assert.Null(column.DefaultValueSql);
        });
        Assert.Equal(new[] { "is_peak", "peak_end_time", "peak_start_time" },
            operations.Cast<AddColumnOperation>().Select(column => column.Name));
    }
}
