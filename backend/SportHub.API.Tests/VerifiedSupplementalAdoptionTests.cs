using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;
using SportHub.API.Migrations;
using SportHub.SchemaUpgrade;
using Xunit;

namespace SportHub.API.Tests;

public sealed class VerifiedSupplementalAdoptionTests
{
    private static SchemaSnapshot Snapshot(string definition) => new([new(
        "SELECT TRIGGER_NAME,ACTION_STATEMENT FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA=DATABASE() ORDER BY TRIGGER_NAME",
        [new() { ["TRIGGER_NAME"] = "guard", ["ACTION_STATEMENT"] = definition }])]);

    [Fact]
    public void DifferentTriggerDefinitionCannotReceiveAnAdoptionProof()
    {
        Assert.Throws<InvalidOperationException>(() => SchemaProof.Verify(Snapshot("SIGNAL SQLSTATE '45000'"), Snapshot("SELECT 1")));
    }

    [Fact]
    public void VerifiedSchemaGuardsCheckCountsAndExactDefinitionsOnMigrationConnection()
    {
        var expected = Snapshot("SIGNAL SQLSTATE '45000'");
        var proof = SchemaProof.Verify(expected, Snapshot("SIGNAL SQLSTATE '45000'"));
        Assert.Contains(proof.Guards, sql => sql.Contains("COUNT(*)") && sql.Contains("<>1"));
        Assert.Contains(proof.Guards, sql => sql.Contains("BINARY v.`ACTION_STATEMENT`") && sql.Contains("CONVERT(X'"));
        Assert.DoesNotContain(proof.Guards, sql => sql.Contains("__EFMigrationsHistory", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void NoVerifiedContextStillExecutesTheOriginalFreshOnlyGuard()
    {
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=offline;User ID=unused")
            .ReplaceService<IMigrationsAssembly, VerifiedMigrationsAssembly>().Options);
        var assembly = context.GetService<IMigrationsAssembly>();
        var migration = assembly.CreateMigration(typeof(ManageSupplementalRankedSchema).GetTypeInfo(), context.Database.ProviderName!);
        Assert.IsType<ManageSupplementalRankedSchema>(migration);
        Assert.Contains(migration.UpOperations.OfType<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>(), sql => sql.Sql.Contains("__SportHubSupplementalAdmission"));
    }

    [Fact]
    public void VerifiedContextRetainsTheMigrationIdentityAndAllOtherActualMigrations()
    {
        var proof = SchemaProof.Verify(Snapshot("protected"), Snapshot("protected"));
        using var context = new VerifiedUpgradeContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=offline;User ID=unused")
            .ReplaceService<IMigrationsAssembly, VerifiedMigrationsAssembly>().Options, proof);
        var assembly = context.GetService<IMigrationsAssembly>();
        using var normal = new AppDbContextFactory().CreateDbContext(["--offline-schema"]);
        Assert.Equal(normal.Database.GetMigrations(), assembly.Migrations.Keys);
        Assert.Contains("20261128030000_AddOwnerContracts", assembly.Migrations.Keys);
        Assert.Contains("20261122182857_AddBookingCreator", assembly.Migrations.Keys);
        var adoption = assembly.CreateMigration(assembly.Migrations[SchemaProof.MigrationId], context.Database.ProviderName!);
        Assert.IsType<VerifiedSchemaAdoption>(adoption);
        Assert.Equal(SchemaProof.MigrationId, adoption.GetType().GetCustomAttribute<MigrationAttribute>()!.Id);
        var payOS = assembly.CreateMigration(assembly.Migrations["20261127064707_AddPayOSPayments"], context.Database.ProviderName!);
        Assert.IsType<AddPayOSPayments>(payOS);
    }
}
