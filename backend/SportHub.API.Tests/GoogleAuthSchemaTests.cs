using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace SportHub.API.Tests;

public sealed class GoogleAuthSchemaTests
{
    [Fact]
    public void ProviderIdentityIsUniqueInBothDirectionsAndCannotCascadeDeleteExistingUser()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=metadata_only;User ID=unused;Pooling=false").Options);
        var user = db.Model.FindEntityType(typeof(User))!;
        Assert.True(user.FindProperty(nameof(User.PasswordHash))!.IsNullable);
        Assert.Equal(255, user.FindProperty(nameof(User.PasswordHash))!.GetMaxLength());
        var provider = db.Model.FindEntityType(typeof(UserAuthProvider))!;
        Assert.Contains(provider.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(new[] { "Provider", "ProviderSubject" }));
        Assert.Contains(provider.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(new[] { "UserId", "Provider" }));
        Assert.Equal(DeleteBehavior.Restrict, Assert.Single(provider.GetForeignKeys()).DeleteBehavior);
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void MigrationIsAdditivePreservesExistingHashesAndRefusesLossyAutomaticDowngrade()
    {
        var migration = new AddGoogleAuthentication();
        Assert.Equal(5, migration.UpOperations.Count);
        var password = Assert.Single(migration.UpOperations.OfType<AlterColumnOperation>());
        Assert.Equal("Users", password.Table); Assert.Equal("PasswordHash", password.Name);
        Assert.True(password.IsNullable); Assert.False(password.OldColumn.IsNullable);
        Assert.Equal(password.OldColumn.ColumnType, password.ColumnType);
        Assert.Null(password.DefaultValue); Assert.Null(password.DefaultValueSql);
        Assert.Equal("UserAuthProviders", Assert.Single(migration.UpOperations.OfType<CreateTableOperation>()).Name);
        Assert.Equal(2, migration.UpOperations.OfType<CreateIndexOperation>().Count(i => i.IsUnique));
        Assert.Equal(ProviderCollationSql.Replace("\r\n", "\n"),
            Assert.Single(migration.UpOperations.OfType<SqlOperation>()).Sql.Replace("\r\n", "\n"));
        Assert.DoesNotContain(migration.UpOperations, o => o is InsertDataOperation or UpdateDataOperation or DeleteDataOperation or DropTableOperation);
        Assert.Throws<NotSupportedException>(() => migration.DownOperations);
    }

    private const string ProviderCollationSql = """
        ALTER TABLE `UserAuthProviders`
            MODIFY COLUMN `Provider` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
            MODIFY COLUMN `ProviderSubject` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL;
        """;

    [Fact]
    public void GeneratedN1ScriptSetsBothColumnCollationsBeforeUniqueIndexesWithoutOtherMigrations()
    {
        using var db = new AppDbContextFactory().CreateDbContext(["--offline-schema"]);
        var sql = db.GetService<IMigrator>().GenerateScript(
            "20261119120000_ManageSupplementalRankedSchema", "20261123082459_AddGoogleAuthentication");
        // Normalize platform line endings without changing the SQL being asserted.
        var normalized = sql.Replace("\r\n", "\n");
        var collation = normalized.IndexOf(ProviderCollationSql.Replace("\r\n", "\n"), StringComparison.Ordinal);
        var create = normalized.IndexOf("CREATE TABLE `UserAuthProviders`", StringComparison.Ordinal);
        Assert.True(create >= 0 && collation > create);
        foreach (var ddl in new[] {
            "CREATE UNIQUE INDEX `IX_UserAuthProviders_Provider_ProviderSubject` ON `UserAuthProviders` (`Provider`, `ProviderSubject`)",
            "CREATE UNIQUE INDEX `IX_UserAuthProviders_UserId_Provider` ON `UserAuthProviders` (`UserId`, `Provider`)" })
            Assert.True(normalized.IndexOf(ddl, StringComparison.Ordinal) > collation);
        Assert.Contains("ON DELETE RESTRICT", normalized);
        Assert.Contains("ALTER TABLE `Users` MODIFY `PasswordHash` varchar(255) NULL", normalized);
        Assert.Equal(1, normalized.Split("INSERT INTO `__EFMigrationsHistory`").Length - 1);
        Assert.Contains("VALUES ('20261123082459_AddGoogleAuthentication',", normalized);
        Assert.Equal(1, normalized.Split("CREATE TABLE ").Length - 1);
        Assert.Equal(2, normalized.Split("ALTER TABLE ").Length - 1);
        Assert.Equal(2, normalized.Split("CREATE UNIQUE INDEX ").Length - 1);
        Assert.DoesNotContain("UPDATE ", normalized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("DROP ", normalized, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("20261119120000_ManageSupplementalRankedSchema", normalized);
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }

    [Fact]
    public void LoaderReadsOnlyGooglePublicClientConfigurationFromSyntheticFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "sporthub-n1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // This is a newly created synthetic fixture, never the repository's private .env.
            File.WriteAllText(Path.Combine(root, ".env"), "GoogleAuth__Enabled=true\nGoogleAuth__ClientId=fixture-client\nGoogleAuth__ClientSecret=unused-fixture\n");
            using var config = new ConfigurationManager();
            config.AddInMemoryCollection(new Dictionary<string, string?> { ["GoogleAuth:ClientId"] = "process-fixture" });
            LocalDotEnvConfiguration.AddDefaults(config, root);
            Assert.Equal("true", config["GoogleAuth:Enabled"]);
            Assert.Equal("process-fixture", config["GoogleAuth:ClientId"]);
            Assert.Null(config["GoogleAuth:ClientSecret"]);
        }
        finally { File.Delete(Path.Combine(root, ".env")); Directory.Delete(root); }
    }
}
