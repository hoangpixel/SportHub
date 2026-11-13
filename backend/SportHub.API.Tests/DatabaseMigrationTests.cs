using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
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
            "20260914071710_AddBookingPaymentReviewTables",
            "20261003013323_AddDefaultMatchDurationMinutesToSport",
            "20261019060429_ConfigureUserSportRankAndSupportChat",
            "20261103092135_IntegrateVenueCourtSchedule",
            "20261103100447_AddVenueStaffAndCourtOperations",
            "20261109150352_EnforceUniqueRoleName",
            "20261110033455_AlignAuthStringLengths",
            "20261110043709_AddTeamsAndMembers",
            "20261110053053_AddTeamInvitations"
        }, context.Database.GetMigrations());
    }

    [Fact]
    public void SnapshotMatchesIntegratedModel()
    {
        using var context = CreateContext();
        Assert.False(context.Database.HasPendingModelChanges());
    }
}
