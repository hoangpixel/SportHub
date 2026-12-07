using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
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
            "20260914071710_AddBookingPaymentReviewTables",
            "20261003013323_AddDefaultMatchDurationMinutesToSport",
            "20261019060429_ConfigureUserSportRankAndSupportChat",
            "20261103092135_IntegrateVenueCourtSchedule",
            "20261103100447_AddVenueStaffAndCourtOperations",
            "20261109150352_EnforceUniqueRoleName",
            "20261110033455_AlignAuthStringLengths",
            "20261110043709_AddTeamsAndMembers",
            "20261110053053_AddTeamInvitations",
            "20261113084846_AddPrivateBookingRequestIdentity",
            "20261113094247_AddUc07MatchOccupancy",
            "20261113171625_AddBookingVoucherSnapshot",
            "20261114144943_AddMockPaymentConsistency",
            "20261114154458_LimitPrivateReviewComment",
            "20261114162850_AddPendingBookingLifecycle",
            "20261115182749_CompletePrivateBookingModules",
            "20261119082232_PersistCourtPricePeakHours",
            "20261119110000_PreserveUc07MatchOccupancy",
            "20261121120000_AddCourtBookingSchema",
            "20261122120000_AddTournamentFormats",
            "20261122182857_AddBookingCreator",
            "20261123082459_AddGoogleAuthentication",
            "20261123130131_AddPasswordReset",
            "20261124120000_AllowVoidExpiredUpcomingRankSeason",
            "20261124123000_AddTournamentCancellationReason",
            "20261126085235_AddSupportPolicyB",
            "20261127064707_AddPayOSPayments",
            "20261127093647_AddReviewEditTimestamp",
            "20261128023345_AddSupportNotificationOutbox",
            "20261128030000_AddOwnerContracts",
            "20261129150000_AddContractReceivingAccounts",
            "20261129160000_AddPlatformInvoiceQrRecipients",
            "20261130010000_AddBookingContactPhone",
            "20261201124648_AddBankHubSandbox",
            "20261202055020_AddSePayWebhooks",
            "20261202072246_AddSePayOwnerReceivers",
            "20261202124137_CompleteBankHubOwnerOnboarding",
            "20261202151304_AddPaymentRevenueAttribution",
            "20261202155841_AddOpenPlayGuestParticipants",
            "20261204084643_RepairOpenPlayBookingColumns",
            "20261205013815_AddRecurringBookingAndGroupPayment",
            "20261205014756_AddRecurringVoucherPolicies",
            "20261205023633_AddVoucherReservations",
            "20261205093814_AddBookingAttendance",
            "20261205164447_AddMatchSportsmanship",
            "20261206120000_ConsolidateBookingDetails",
            "20261206153804_AddRankSeasonFinalizationAuditSource",
            "20261206162858_PublishOpenPlayFromBooking",
            "20261206201440_UpgradeBookingAndOpenPlayFlows",
            "20261207000000_AddTournamentImageUrl"
        }, context.Database.GetMigrations().Where(name => !name.EndsWith("_AddRankSeasonsAndSeasonResults") && !name.EndsWith("_AddSeasonEnrollmentsAndResultSequence") && !name.EndsWith("_AddSeasonEnrollmentActivationProof") && !name.EndsWith("_AddRankSeasonVoidLifecycle") && !name.EndsWith("_AddRankSeasonLifecycleAudits") && !name.EndsWith("_AddRankSeasonFinalizationAudit") && !name.EndsWith("_ManageSupplementalRankedSchema")));
        Assert.Equal("20261207000000_AddTournamentImageUrl", context.Database.GetMigrations().Last());
    }

    [Fact]
    public void TournamentImageMigrationAddsOnlyNullableTournamentImageUrl()
    {
        var migration = new AddTournamentImageUrl();
        var column = Assert.IsType<AddColumnOperation>(Assert.Single(migration.UpOperations));
        Assert.Equal(("tournaments", "image_url", "varchar(2048)"), (column.Table, column.Name, column.ColumnType));
        Assert.True(column.IsNullable);
        var drop = Assert.IsType<DropColumnOperation>(Assert.Single(migration.DownOperations));
        Assert.Equal((column.Table, column.Name), (drop.Table, drop.Name));
    }

    [Fact]
    public void BookingCreatorMigrationAddsOnlyNullableActorWithRestrictedUserForeignKey()
    {
        var migration = new AddBookingCreator();
        Assert.Equal(3, migration.UpOperations.Count);
        var column = Assert.Single(migration.UpOperations.OfType<AddColumnOperation>());
        Assert.Equal("Bookings", column.Table);
        Assert.Equal("CreatedByUserId", column.Name);
        Assert.True(column.IsNullable);
        var index = Assert.Single(migration.UpOperations.OfType<CreateIndexOperation>());
        Assert.Equal(new[] { "CreatedByUserId" }, index.Columns);
        var foreignKey = Assert.Single(migration.UpOperations.OfType<AddForeignKeyOperation>());
        Assert.Equal("Users", foreignKey.PrincipalTable);
        Assert.Equal(ReferentialAction.Restrict, foreignKey.OnDelete);
        Assert.DoesNotContain(migration.UpOperations, operation => operation is CreateTableOperation or DropTableOperation);
    }

    [Fact]
    public void Uc07MigrationProvidesOnlyRequiredMatchOccupancySchema()
    {
        using var context = CreateContext();
        var sql = context.GetService<IMigrator>().GenerateScript(
            "20261113084846_AddPrivateBookingRequestIdentity", "20261113094247_AddUc07MatchOccupancy");
        Assert.Contains("CREATE TABLE matches", sql);
        Assert.Contains("scheduled_start_at DATETIME NULL", sql);
        Assert.Contains("scheduled_end_at DATETIME NULL", sql);
        Assert.Contains("status VARCHAR(30) NOT NULL DEFAULT 'SCHEDULED'", sql);
        Assert.Contains("FOREIGN KEY (court_id) REFERENCES courts (id)", sql);
        Assert.DoesNotContain("CREATE TABLE tournaments", sql);
        Assert.DoesNotContain("CREATE TABLE Bookings", sql);
    }

    [Fact]
    public void PaymentMigrationAddsRetryIdentityAndUniqueUsageWithoutReplacingBusinessTables()
    {
        using var context = CreateContext();
        var sql = context.GetService<IMigrator>().GenerateScript(
            "20261113171625_AddBookingVoucherSnapshot", "20261114144943_AddMockPaymentConsistency");
        Assert.Contains("CREATE UNIQUE INDEX `IX_VoucherUsages_BookingId`", sql);
        Assert.Contains("CREATE UNIQUE INDEX `IX_Payments_BookingId_RequestId`", sql);
        Assert.Contains("ADD `IsMock`", sql);
        Assert.Contains("ADD `RequestId`", sql);
        Assert.DoesNotContain("CREATE TABLE", sql);
        Assert.DoesNotContain("DROP TABLE", sql);
        Assert.True(sql.IndexOf("CREATE INDEX `IX_VoucherUsages_BookingId_Support`", StringComparison.Ordinal)
            < sql.IndexOf("DROP INDEX IX_VoucherUsages_BookingId ON", StringComparison.Ordinal));
    }

    [Fact]
    public void PendingMigrationUsesStatementTimeWithoutConnectionUserVariables()
    {
        using var context = CreateContext();
        var sql = context.GetService<IMigrator>().GenerateScript(
            "20261114154458_LimitPrivateReviewComment", "20261114162850_AddPendingBookingLifecycle");
        Assert.Contains("LEAST(DATE_ADD(UTC_TIMESTAMP(6), INTERVAL 15 MINUTE), slots.FirstStartUtc)", sql);
        Assert.Contains("LEGACY_TRANSITION", sql);
        Assert.Contains("NOT EXISTS (SELECT 1 FROM Payments p WHERE p.BookingId = b.Id AND p.Status = 1)", sql);
        Assert.DoesNotContain("@pending_transition_utc", sql);
        Assert.DoesNotContain("DELETE FROM", sql);
    }

    [Fact]
    public void CompletionMigrationIsAdditiveAndPreservesOriginalTransactions()
    {
        using var context = CreateContext();
        var sql = context.GetService<IMigrator>().GenerateScript("20261114162850_AddPendingBookingLifecycle", "20261115182749_CompletePrivateBookingModules");
        Assert.Contains("CREATE TABLE `BookingRefunds`", sql);
        Assert.Contains("CREATE UNIQUE INDEX `IX_BookingRefunds_BookingId`", sql);
        Assert.Contains("CREATE UNIQUE INDEX `IX_Vouchers_Code`", sql);
        Assert.Contains("ADD `IsActive`", sql);
        Assert.Contains("ADD `IsHidden`", sql);
        Assert.DoesNotContain("DROP TABLE", sql);
        Assert.DoesNotContain("UPDATE `Payments`", sql);
        Assert.DoesNotContain("DELETE FROM", sql);
    }

    [Fact]
    public void SnapshotMatchesIntegratedModel()
    {
        using var context = CreateContext();
        var snapshot = context.GetService<IMigrationsAssembly>().ModelSnapshot!;
        var snapshotModel = context.GetService<IModelRuntimeInitializer>().Initialize(snapshot.Model, designTime: true);
        var currentModel = context.GetService<IDesignTimeModel>().Model;
        var differences = context.GetService<IMigrationsModelDiffer>().GetDifferences(
            snapshotModel.GetRelationalModel(), currentModel.GetRelationalModel());
        var commands = context.GetService<IMigrationsSqlGenerator>().Generate(differences, currentModel);
        Assert.False(context.Database.HasPendingModelChanges(), string.Join(Environment.NewLine, commands.Select(command => command.CommandText)));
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
