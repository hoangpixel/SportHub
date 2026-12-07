using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;
using Xunit;

namespace SportHub.API.Tests;

public sealed class OfflineSchemaExportTests
{
    [Fact]
    public void SqlGenerationUsesCredentialFreeFactoryAndKeepsConnectionClosed()
    {
        using var context = new AppDbContextFactory().CreateDbContext(["--offline-schema"]);
        Assert.Equal("Server=offline.invalid;Database=sporthub_manual_test;User ID=offline_export;Pooling=false",
            context.Database.GetConnectionString());
        var connection = context.Database.GetDbConnection();
        Assert.Equal(ConnectionState.Closed, connection.State);
        var migrations = context.Database.GetMigrations().ToArray();
        Assert.Equal(60, migrations.Length);
        Assert.Contains("20261122182857_AddBookingCreator", migrations);
        Assert.True(Array.IndexOf(migrations, "20261119082232_PersistCourtPricePeakHours") < Array.IndexOf(migrations, "20261119120000_ManageSupplementalRankedSchema"));
        Assert.Equal("20261206201440_UpgradeBookingAndOpenPlayFlows", migrations[^2]);
        Assert.Equal("20261207000000_AddTournamentImageUrl", migrations[^1]);
        var sql = context.GetService<IMigrator>().GenerateScript();
        Assert.Equal(ConnectionState.Closed, connection.State);
        Assert.DoesNotContain("CREATE DATABASE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sporthub_rs_e2e", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SET GLOBAL", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Password=", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GuardId int NOT NULL PRIMARY KEY", sql);
        Assert.Contains("CREATE TABLE `tournaments`", sql);
        Assert.Contains("TR_match_result_sequence_immutable", sql);
        Assert.DoesNotContain("DELIMITER", sql); // each compound statement is a migration command
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(sql, "CREATE TABLE `tournaments`"));
    }
}
