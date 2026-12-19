using System.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Memory;
using SportHub.API.Data;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class DevelopmentDotEnvConfigurationTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "sporthub-synthetic-config-" + Guid.NewGuid().ToString("N"));
    private const string Setting = "ConnectionStrings:DefaultConnection";
    private const string DotEnv = "Server=offline.invalid;Database=synthetic_dotenv;User ID=synthetic;Password='synthetic=only;not-real';Pooling=false";
    private const string Secrets = "Server=offline.invalid;Database=synthetic_secrets;User ID=synthetic;Pooling=false";
    private const string Json = "Server=offline.invalid;Database=synthetic_json;User ID=synthetic;Pooling=false";
    private const string Process = "Server=offline.invalid;Database=synthetic_process;User ID=synthetic;Pooling=false";
    private const string Cli = "Server=offline.invalid;Database=synthetic_cli;User ID=synthetic;Pooling=false";

    public DevelopmentDotEnvConfigurationTests()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "appsettings.json"),
            System.Text.Json.JsonSerializer.Serialize(new { ConnectionStrings = new { DefaultConnection = Json } }));
    }

    public void Dispose()
    {
        // Only known synthetic files in this uniquely created directory; no recursive cleanup.
        foreach (var name in new[] { ".env", "appsettings.json", "appsettings.Production.json" })
            File.Delete(Path.Combine(root, name));
        Directory.Delete(root);
    }

    private void WriteDotEnv(string text) => File.WriteAllText(Path.Combine(root, ".env"), text);

    [Fact]
    public void PayOSCredentialsLoadForRuntimeAndFactoryOnlyInDevelopmentWithProcessPriority()
    {
        WriteDotEnv("Payment__PayOS__ClientId=synthetic-client\nPayment__PayOS__ChecksumKey='synthetic=secret'\nPayment__PayOS__Enabled=true");
        using var runtime = Runtime("Development", [], new(), new());
        using var factory = Factory("Development", [], new(), new());
        foreach (var config in new[] { runtime, factory })
        {
            Assert.Equal("synthetic-client", config["Payment:PayOS:ClientId"]);
            Assert.Equal("synthetic=secret", config["Payment:PayOS:ChecksumKey"]);
            Assert.Equal("true", config["Payment:PayOS:Enabled"]);
        }
        using var overridden = Factory("Development", [], new(), Values("Payment:PayOS:ChecksumKey", "process-secret"));
        Assert.Equal("process-secret", overridden["Payment:PayOS:ChecksumKey"]);
        using var production = Factory("Production", [], new(), new());
        Assert.Null(production["Payment:PayOS:ClientId"]);
        Assert.Null(production["Payment:PayOS:ChecksumKey"]);
    }
    private static Dictionary<string, string?> Values(string key, string value) => new() { [key] = value };

    // Identical provider positions to WebApplicationBuilder, without loading actual
    // environment values, the owner's User Secrets, the real .env, or starting a host.
    private ConfigurationManager Runtime(string environment, string[] args,
        Dictionary<string, string?> secrets, Dictionary<string, string?> process)
    {
        var config = new ConfigurationManager();
        config.Sources.Add(new SyntheticEnvironmentSource(new()) { Prefix = "DOTNET_" });
        config.AddCommandLine(args); // Host configuration can occur before appsettings.
        config.SetBasePath(root);
        config.AddJsonFile("appsettings.json");
        config.AddJsonFile($"appsettings.{environment}.json", optional: true);
        if (environment == "Development") config.AddInMemoryCollection(secrets);
        config.Sources.Add(new SyntheticEnvironmentSource(process));
        config.AddCommandLine(args);
        LocalDotEnvConfiguration.AddDefaults(config, root, environment);
        return config;
    }

    private ConfigurationManager Factory(string environment, string[] args,
        Dictionary<string, string?> secrets, Dictionary<string, string?> process) =>
        AppDbContextFactory.BuildConfiguration(root, environment, args,
            new MemoryConfigurationSource { InitialData = secrets }, new SyntheticEnvironmentSource(process));

    [Theory]
    [InlineData("cli")]
    [InlineData("process")]
    [InlineData("dotenv")]
    [InlineData("secrets")]
    [InlineData("json")]
    public void RuntimeAndFactoryUseTheSameFiveLevelPrecedence(string winningSource)
    {
        var secrets = winningSource == "json" ? new() : Values(Setting, Secrets);
        var process = winningSource == "process" || winningSource == "cli" ? Values(Setting, Process) : new();
        var args = winningSource == "cli" ? new[] { "--ConnectionStrings:DefaultConnection", Cli } : [];
        if (winningSource is "cli" or "process" or "dotenv")
            WriteDotEnv("ConnectionStrings__DefaultConnection=\"" + DotEnv + "\"\n");
        var expected = winningSource switch { "cli" => Cli, "process" => Process, "dotenv" => DotEnv, "secrets" => Secrets, _ => Json };
        using var runtime = Runtime("Development", args, secrets, process);
        using var factory = Factory("Development", args, secrets, process);
        var expectedConnection = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(expected);
        var runtimeConnection = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(DatabaseConfiguration.Require(runtime));
        var factoryConnection = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(DatabaseConfiguration.Require(factory));
        Assert.True(runtimeConnection.AllowUserVariables);
        Assert.True(factoryConnection.AllowUserVariables);
        Assert.Equal(expectedConnection.Server, runtimeConnection.Server);
        Assert.Equal(expectedConnection.Database, runtimeConnection.Database);
        Assert.Equal(expectedConnection.UserID, runtimeConnection.UserID);
        Assert.Equal(expectedConnection.Password, runtimeConnection.Password);
        Assert.Equal(expectedConnection.Server, factoryConnection.Server);
        Assert.Equal(expectedConnection.Database, factoryConnection.Database);
        Assert.Equal(expectedConnection.UserID, factoryConnection.UserID);
        Assert.Equal(expectedConnection.Password, factoryConnection.Password);
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL(DatabaseConfiguration.Require(factory)).Options);
        Assert.True(new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(context.Database.GetConnectionString()).AllowUserVariables);
        Assert.Equal(ConnectionState.Closed, context.Database.GetDbConnection().State);
    }

    [Theory]
    [InlineData("\"")]
    [InlineData("'")]
    [InlineData("")]
    public void FirstEqualsSplitPreservesSemicolonsEqualsAndOuterQuotes(string quote)
    {
        const string text = "Server=offline.invalid;Database=synthetic;Password=synthetic==;Pooling=false;";
        WriteDotEnv("ConnectionStrings__DefaultConnection=" + quote + text + quote + "\n");
        using var config = Factory("Development", [], new(), new());
        Assert.Equal(text, config.GetConnectionString("DefaultConnection"));
    }

    [Fact]
    public void DevelopmentDotEnvOverridesStalePrivateAzureAndJwtDefaultsButNotProcessDisable()
    {
        WriteDotEnv("AzureStorage__ConnectionString=synthetic-dotenv\nJwt__Key=synthetic-dotenv-key\nJwt__Issuer=synthetic-issuer\nJwt__Audience=synthetic-audience");
        var secrets = Values("Jwt:Key", "synthetic-secrets-key");
        secrets["AzureStorage:ConnectionString"] = "synthetic-secrets";
        var process = Values("AzureStorage:ConnectionString", "");
        using var runtime = Runtime("Development", [], secrets, process);
        using var factory = Factory("Development", [], secrets, process);
        foreach (var config in new[] { runtime, factory })
        {
            Assert.Equal("", config["AzureStorage:ConnectionString"]);
            Assert.Equal("synthetic-dotenv-key", config["Jwt:Key"]);
            Assert.Equal("synthetic-issuer", config["Jwt:Issuer"]);
            Assert.Equal("synthetic-audience", config["Jwt:Audience"]);
        }
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public void NonDevelopmentIgnoresDotEnvDatabaseAndDoesNotAddUserSecrets(string environment)
    {
        WriteDotEnv("ConnectionStrings__DefaultConnection=\"synthetic-unclosed\nJwt__Audience=synthetic-fallback");
        using var runtime = Runtime(environment, [], Values(Setting, Secrets), new());
        using var factory = Factory(environment, [], Values(Setting, Secrets), new());
        Assert.Equal(Json, runtime.GetConnectionString("DefaultConnection"));
        Assert.Equal(Json, factory.GetConnectionString("DefaultConnection"));
        Assert.Equal("synthetic-fallback", factory["Jwt:Audience"]);
    }

    [Fact]
    public void ProductionCliEnvironmentPreventsDesignTimeDevelopmentDotEnvAdmission()
    {
        WriteDotEnv("ConnectionStrings__DefaultConnection=\"" + DotEnv + "\"");
        using var config = Factory("Development", ["--environment", "Production"], Values(Setting, Secrets), new());
        Assert.Equal(Json, config.GetConnectionString("DefaultConnection"));
    }

    [Fact]
    public void ExplicitEmptyDotEnvConnectionDoesNotSilentlyReuseStaleSecret()
    {
        WriteDotEnv("ConnectionStrings__DefaultConnection=\"\"");
        using var config = Factory("Development", [], Values(Setting, Secrets), new());
        Assert.Equal("", config.GetConnectionString("DefaultConnection"));
        Assert.Throws<InvalidOperationException>(() => DatabaseConfiguration.Require(config));
    }

    [Fact]
    public void MalformedDatabaseQuotesOnlyReportLineNumberNotValue()
    {
        WriteDotEnv("ConnectionStrings__DefaultConnection=\"synthetic-sensitive-value");
        var error = Assert.Throws<InvalidOperationException>(() => Factory("Development", [], new(), new()));
        Assert.Contains("line 1", error.Message);
        Assert.DoesNotContain("synthetic-sensitive-value", error.Message);
    }

    [Fact]
    public void DevelopmentLoadsAdditionalKeysAndMapsLegacyPasswordResetSettings()
    {
        WriteDotEnv("""
            Custom__Feature__Enabled=true
            PASSWORD_RESET_ENABLED=true
            PASSWORD_RESET_HMAC_SECRET=synthetic-legacy-key
            PasswordReset__HmacSecret=synthetic-current-key
            Mail__Host=smtp.example.invalid
            Mail__Port=587
            Mail__Username=synthetic@example.invalid
            Mail__AppPassword=synthetic-only
            """);
        using var config = Factory("Development", [], new(), new());
        Assert.True(config.GetValue<bool>("Custom:Feature:Enabled"));
        Assert.True(config.GetValue<bool>("PasswordReset:Enabled"));
        Assert.Equal("synthetic-current-key", config["PasswordReset:HmacSecret"]);
        Assert.True(config.GetValue<bool>("PasswordResetSmtp:Enabled"));
        Assert.Equal("smtp.example.invalid", config["PasswordResetSmtp:Host"]);
        Assert.Equal("587", config["PasswordResetSmtp:Port"]);
        Assert.Equal("synthetic@example.invalid", config["PasswordResetSmtp:Username"]);
        Assert.Equal("synthetic-only", config["PasswordResetSmtp:Password"]);
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    public void OnlyDevelopmentLoadsFreshAccountsOptInAndConfiguredPassword(string environment, bool expected)
    {
        WriteDotEnv("DemoAccounts__AutoSeedOnFreshDatabase=true\nDemoAccounts__SharedPassword=synthetic-demo-only\nDemoAccounts__Enabled=true\n");
        using var config = Factory(environment, [], new(), new());
        Assert.Equal(expected, config.GetValue<bool>("DemoAccounts:AutoSeedOnFreshDatabase"));
        Assert.Equal(expected ? "synthetic-demo-only" : null, config["DemoAccounts:SharedPassword"]);
        Assert.Equal(expected ? "true" : null, config["DemoAccounts:Enabled"]);
    }

    [Fact]
    public void ProcessCanDisableFreshAccountsOptInFromDotEnv()
    {
        WriteDotEnv("DemoAccounts__AutoSeedOnFreshDatabase=true\nDemoAccounts__SharedPassword=synthetic-demo-only");
        using var config = Factory("Development", [], new(), Values("DemoAccounts:AutoSeedOnFreshDatabase", "false"));
        Assert.False(config.GetValue<bool>("DemoAccounts:AutoSeedOnFreshDatabase"));
    }

    [Fact]
    public void CliStillWinsWhenNoProcessProviderWasAdded()
    {
        WriteDotEnv("ConnectionStrings__DefaultConnection=\"" + DotEnv + "\"");
        using var config = new ConfigurationManager();
        config.AddInMemoryCollection(Values(Setting, Secrets));
        config.AddCommandLine(["--ConnectionStrings:DefaultConnection", Cli]);
        LocalDotEnvConfiguration.AddDefaults(config, root, "Development");
        Assert.Equal(Cli, config.GetConnectionString("DefaultConnection"));
    }

    [Fact]
    public void ActualWebBuilderProviderLayoutKeepsCliAndSyntheticProcessAboveDotEnv()
    {
        WriteDotEnv("ConnectionStrings__DefaultConnection=\"" + DotEnv + "\"");
        // This test assembly has no UserSecretsId, so default builder creation cannot
        // load SportHub.API's private User Secrets. Content root is the synthetic folder.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(DevelopmentDotEnvConfigurationTests).Assembly.GetName().Name,
            ContentRootPath = root,
            EnvironmentName = "Development",
            Args = ["--ConnectionStrings:DefaultConnection", Cli]
        });
        using var config = builder.Configuration;
        var processIndex = config.Sources.Select((source, index) => (source, index))
            .Last(item => item.source is EnvironmentVariablesConfigurationSource source && string.IsNullOrEmpty(source.Prefix)).index;
        config.Sources[processIndex] = new SyntheticEnvironmentSource(Values(Setting, Process));
        config.Sources.Insert(processIndex, new MemoryConfigurationSource { InitialData = Values(Setting, Secrets) });
        LocalDotEnvConfiguration.AddDefaults(config, builder.Environment.ContentRootPath, builder.Environment.EnvironmentName);
        Assert.Equal(Cli, config.GetConnectionString("DefaultConnection"));
        foreach (var source in config.Sources.OfType<Microsoft.Extensions.Configuration.CommandLine.CommandLineConfigurationSource>().ToArray())
            config.Sources.Remove(source);
        Assert.Equal(Process, config.GetConnectionString("DefaultConnection"));
        config.Sources.Remove(config.Sources.OfType<SyntheticEnvironmentSource>().Single(source => string.IsNullOrEmpty(source.Prefix)));
        Assert.Equal(DotEnv, config.GetConnectionString("DefaultConnection"));
    }

    private sealed class SyntheticEnvironmentSource(Dictionary<string, string?> values)
        : EnvironmentVariablesConfigurationSource, IConfigurationSource
    {
        IConfigurationProvider IConfigurationSource.Build(IConfigurationBuilder builder) =>
            new MemoryConfigurationProvider(new MemoryConfigurationSource { InitialData = values });
    }
}
