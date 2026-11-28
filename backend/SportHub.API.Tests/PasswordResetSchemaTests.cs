using System.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using SportHub.API.Migrations;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

public sealed class PasswordResetSchemaTests
{
    [Fact]
    public void N2SqlOnlyCreatesTwoTablesWithBinaryColumnsChecksKeysAndOneHistoryEntry()
    {
        using var db = new AppDbContextFactory().CreateDbContext(["--offline-schema"]);
        var migration = new AddPasswordReset();
        Assert.Equal(2, migration.UpOperations.OfType<CreateTableOperation>().Count());
        Assert.Equal(3, migration.UpOperations.OfType<CreateIndexOperation>().Count());
        Assert.All(migration.UpOperations, o => Assert.True(o is CreateTableOperation or CreateIndexOperation));
        var sql = db.GetService<IMigrator>().GenerateScript("20261123082459_AddGoogleAuthentication", "20261123130131_AddPasswordReset");
        Assert.Equal(7, sql.Split("CHARACTER SET utf8mb4 COLLATE utf8mb4_bin").Length - 1);
        Assert.Equal(2, sql.Split("CHECK (").Length - 1);
        Assert.Contains("`Attempts` BETWEEN 0 AND 5", sql);
        Assert.Contains("ON DELETE RESTRICT", sql);
        Assert.Contains("CREATE UNIQUE INDEX `IX_PasswordResetChallenges_UserId`", sql);
        Assert.Contains("PRIMARY KEY (`BucketKey`)", sql);
        Assert.Equal(1, sql.Split("INSERT INTO `__EFMigrationsHistory`").Length - 1);
        Assert.Contains("VALUES ('20261123130131_AddPasswordReset',", sql);
        foreach (var forbidden in new[] { "ALTER TABLE", "UPDATE ", "DELETE FROM", "DROP ", "UserAuthProviders", "RankSeason", "SportRanks" }) Assert.DoesNotContain(forbidden, sql);
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
        var model = db.Model.FindEntityType(typeof(PasswordResetChallenge))!;
        Assert.Equal(DeleteBehavior.Restrict, Assert.Single(model.GetForeignKeys()).DeleteBehavior);
        Assert.Contains(model.GetIndexes(), i => i.IsUnique && i.Properties.Single().Name == "UserId");
    }
    [Fact]
    public void ValidationAndErrorsAreNoStoreAndNeverEchoSubmittedProofsOrProviderErrors()
    {
        var action = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        var filter = new PasswordResetResponseAttribute();
        var resources = new ResourceExecutingContext(action, [], []);
        filter.OnResourceExecuting(resources);
        Assert.Equal("no-store", action.HttpContext.Response.Headers.CacheControl);
        action.ModelState.AddModelError("ResetToken", "synthetic-private-proof");
        var input = new ActionExecutingContext(action, [], new Dictionary<string,object?>(), new object());
        filter.OnActionExecuting(input);
        var result = Assert.IsType<ObjectResult>(input.Result); Assert.Equal(400, result.StatusCode);
        Assert.DoesNotContain("synthetic-private-proof", System.Text.Json.JsonSerializer.Serialize(result.Value));
        var exception = new ExceptionContext(action, []) { Exception = new Exception("private SMTP diagnostic") };
        filter.OnException(exception);
        result = Assert.IsType<ObjectResult>(exception.Result); Assert.Equal(503, result.StatusCode);
        Assert.True(exception.ExceptionHandled);
        Assert.DoesNotContain("private SMTP", System.Text.Json.JsonSerializer.Serialize(result.Value));
        var credentialFailure = new ExceptionContext(action, []) { Exception = new PasswordResetFault(503) };
        new ApiExceptionFilter().OnException(credentialFailure);
        Assert.Equal(503, Assert.IsType<ObjectResult>(credentialFailure.Result).StatusCode);
        Assert.True(filter.Order < -2000); // ApiController's model-state filter.
    }
    [Fact]
    public void ConfigLoaderOnlyReadsSupportedN2KeysFromSyntheticFixture()
    {
        var folder = Path.Combine(Path.GetTempPath(), "sporthub-n2-fixture-" + Guid.NewGuid());
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, ".env"), "PasswordReset__Enabled=false\nPasswordReset__HmacSecret=fixture\nPasswordResetSmtp__Enabled=false\nPasswordResetSmtp__Host=smtp.example.invalid\nPasswordResetSmtp__Port=587\nPasswordResetSmtp__Username=fixture@example.invalid\nPasswordResetSmtp__Password=synthetic-only\nPasswordResetSmtp__Debug=true\n");
            using var config = new ConfigurationManager(); LocalDotEnvConfiguration.AddDefaults(config, folder);
            Assert.Equal("false", config["PasswordReset:Enabled"]); Assert.Equal("fixture", config["PasswordReset:HmacSecret"]);
            Assert.Equal("587", config["PasswordResetSmtp:Port"]); Assert.Equal("synthetic-only", config["PasswordResetSmtp:Password"]);
            Assert.Null(config["PasswordResetSmtp:Debug"]);
        }
        finally { File.Delete(Path.Combine(folder, ".env")); Directory.Delete(folder); }
    }
}
