using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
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
            "20261003013323_AddDefaultMatchDurationMinutesToSport",
            "20261019060429_ConfigureUserSportRankAndSupportChat",
            "20261103092135_IntegrateVenueCourtSchedule",
            "20261103100447_AddVenueStaffAndCourtOperations",
            "20261109150352_EnforceUniqueRoleName",
            "20261110033455_AlignAuthStringLengths",
            "20261110043709_AddTeamsAndMembers",
            "20261110053053_AddTeamInvitations"
        }, context.Database.GetMigrations().Where(name => !name.EndsWith("_AddRankSeasonsAndSeasonResults") && !name.EndsWith("_AddSeasonEnrollmentsAndResultSequence") && !name.EndsWith("_AddSeasonEnrollmentActivationProof") && !name.EndsWith("_AddRankSeasonVoidLifecycle") && !name.EndsWith("_AddRankSeasonLifecycleAudits") && !name.EndsWith("_AddRankSeasonFinalizationAudit") && !name.EndsWith("_ManageSupplementalRankedSchema")));
        Assert.Equal("20261119120000_ManageSupplementalRankedSchema", context.Database.GetMigrations().Last());
    }

    [Fact]
    public void SnapshotMatchesIntegratedModel()
    {
        using var context = CreateContext();
        Assert.False(context.Database.HasPendingModelChanges());
    }

    [Fact]
    public void RankSeasonMigrationOnlyTouchesItsTwoTablesAndImmutabilityTrigger()
    {
        using var context = CreateContext();
        var assembly = context.GetService<IMigrationsAssembly>();
        var entry = Assert.Single(assembly.Migrations, m => m.Key.EndsWith("_AddRankSeasonsAndSeasonResults"));
        var migration = assembly.CreateMigration(entry.Value, context.Database.ProviderName!);
        var tables = new[] { "RankSeasons", "UserSeasonRankResults" };
        Assert.Equal(tables, migration.UpOperations.OfType<CreateTableOperation>().Select(t => t.Name));
        Assert.All(migration.UpOperations, operation => Assert.True(operation switch
        {
            CreateTableOperation table => tables.Contains(table.Name),
            CreateIndexOperation index => tables.Contains(index.Table),
            SqlOperation sql => sql.Sql.Contains("TR_UserSeasonRankResults_Immutable"),
            _ => false
        }, $"Unexpected schema operation: {operation.GetType().Name}"));
        Assert.Equal(tables.Reverse(), migration.DownOperations.OfType<DropTableOperation>().Select(t => t.Name));
        Assert.All(migration.DownOperations, operation => Assert.True(operation is DropTableOperation or SqlOperation));
    }
}
