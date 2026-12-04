using Microsoft.Extensions.Configuration;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class LocalDotEnvConfigurationTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "sporthub-dotenv-" + Guid.NewGuid().ToString("N"));

    public LocalDotEnvConfigurationTests() => Directory.CreateDirectory(root);
    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void MissingFileKeepsLocalStorageFallback()
    {
        var config = new ConfigurationManager();
        LocalDotEnvConfiguration.AddDefaults(config, root);
        Assert.Null(config["AzureStorage:ConnectionString"]);
    }

    [Fact]
    public void LoadsQuotedAzureValuesIncludingEqualsAndIgnoresOtherSettings()
    {
        File.WriteAllText(Path.Combine(root, ".env"), "# local\nAzureStorage__ConnectionString=\"AccountKey=synthetic==;EndpointSuffix=test\"\nAzureStorage__ContainerName='test-container'\nConnectionStrings__DefaultConnection=forbidden\n");
        var config = new ConfigurationManager();
        LocalDotEnvConfiguration.AddDefaults(config, root);
        Assert.Equal("AccountKey=synthetic==;EndpointSuffix=test", config["AzureStorage:ConnectionString"]);
        Assert.Equal("test-container", config["AzureStorage:ContainerName"]);
        Assert.Null(config["ConnectionStrings:DefaultConnection"]);
    }

    [Theory]
    [InlineData("process-override")]
    [InlineData("")]
    public void ExistingProvidersKeepPriorityIncludingExplicitDisable(string value)
    {
        File.WriteAllText(Path.Combine(root, ".env"), "AzureStorage__ConnectionString=synthetic-local");
        var config = new ConfigurationManager();
        config.AddInMemoryCollection(new Dictionary<string, string?> { ["AzureStorage:ConnectionString"] = value });
        LocalDotEnvConfiguration.AddDefaults(config, root);
        Assert.Equal(value, config["AzureStorage:ConnectionString"]);
    }

    [Fact]
    public void InvalidQuotesDoNotExposeValue()
    {
        File.WriteAllText(Path.Combine(root, ".env"), "AzureStorage__ConnectionString=\"synthetic-private");
        var error = Assert.Throws<InvalidOperationException>(() => LocalDotEnvConfiguration.AddDefaults(new ConfigurationManager(), root));
        Assert.DoesNotContain("synthetic-private", error.Message);
    }

    [Fact]
    public void LoadsJwtDefaultsAndPreservesConfiguredIssuer()
    {
        File.WriteAllText(Path.Combine(root,".env"),"Jwt__Key=synthetic-key\nJwt__Issuer=local-issuer\nJwt__Audience=local-audience\n");
        var config=new ConfigurationManager();config.AddInMemoryCollection(new Dictionary<string,string?>{["Jwt:Issuer"]="existing-issuer"});
        LocalDotEnvConfiguration.AddDefaults(config,root);
        Assert.Equal("synthetic-key",config["Jwt:Key"]);Assert.Equal("existing-issuer",config["Jwt:Issuer"]);Assert.Equal("local-audience",config["Jwt:Audience"]);
    }

    [Fact]
    public void JwtDefaultsDoNotOverrideExplicitSigningKey()
    {
        File.WriteAllText(Path.Combine(root,".env"),"Jwt__Key=synthetic-local\n");var config=new ConfigurationManager();
        config.AddInMemoryCollection(new Dictionary<string,string?>{["Jwt:Key"]="synthetic-existing"});LocalDotEnvConfiguration.AddDefaults(config,root);
        Assert.Equal("synthetic-existing",config["Jwt:Key"]);
    }

    [Fact]
    public void CheckedInDevelopmentSettingsDoNotMaskLocalAzureOrJwtValues()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory is not null&&!File.Exists(Path.Combine(directory.FullName,"SportHub.sln")))directory=directory.Parent;
        Assert.NotNull(directory);
        var settings=Path.Combine(directory.FullName,"backend","SportHub.API","SportHub.API","appsettings.Development.json");
        File.WriteAllText(Path.Combine(root,".env"),"AzureStorage__ConnectionString=synthetic-local\nJwt__Key=synthetic-signing-key\nJwt__Issuer=synthetic-issuer\nJwt__Audience=synthetic-audience\n");
        var config=new ConfigurationManager();config.AddJsonFile(settings);
        Assert.True(config.GetConnectionString("DefaultConnection") is null,"Tracked defaults must not contain database connection material.");
        foreach(var key in new[]{"AzureStorage:ConnectionString","Jwt:Key","Jwt:Issuer","Jwt:Audience"})
            Assert.True(config[key] is null,"Tracked defaults must not mask local configuration: "+key);
        LocalDotEnvConfiguration.AddDefaults(config,root);
        Assert.Equal("synthetic-local",config["AzureStorage:ConnectionString"]);
        Assert.Equal("synthetic-signing-key",config["Jwt:Key"]);
        Assert.Equal("synthetic-issuer",config["Jwt:Issuer"]);
        Assert.Equal("synthetic-audience",config["Jwt:Audience"]);
    }

    [Theory][InlineData("environment")][InlineData("user-secrets")]
    public void DatabaseConnectionUsesExistingHigherPriorityProviderNotDotEnv(string provider)
    {
        File.WriteAllText(Path.Combine(root,".env"),"ConnectionStrings__DefaultConnection=forbidden-dotenv-value\nJwt__Key=synthetic-local\n");
        const string connection="Server=127.0.0.1;Database=synthetic_only;User=synthetic;Password=synthetic-only-not-used;";
        var config=new ConfigurationManager();
        // In-memory sources simulate the standard provider contract without changing global env or user-secrets.
        config.AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:DefaultConnection",connection},{"SyntheticProvider",provider}});
        LocalDotEnvConfiguration.AddDefaults(config,root);
        Assert.Equal(connection,config.GetConnectionString("DefaultConnection"));
        var configured = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(connection);
        var resolved = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(DatabaseConfiguration.Require(config));
        Assert.True(resolved.AllowUserVariables);
        Assert.Equal(configured.Server, resolved.Server);
        Assert.Equal(configured.Port, resolved.Port);
        Assert.Equal(configured.Database, resolved.Database);
        Assert.Equal(configured.UserID, resolved.UserID);
        Assert.Equal(configured.Password, resolved.Password);
        Assert.Equal(configured.Pooling, resolved.Pooling);
        Assert.False(resolved.AllowLoadLocalInfile);
        Assert.Equal(provider,config["SyntheticProvider"]);
    }

    [Fact]
    public void NormalDatabaseConfigurationAllowsPoolingAndDisablesLocalInfile()
    {
        const string connection = "Server=offline.invalid;Port=3306;Database=synthetic_only;User=synthetic;Pooling=true;AllowLoadLocalInfile=true";
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ConnectionStrings:DefaultConnection"] = connection }).Build();

        var resolved = new MySql.Data.MySqlClient.MySqlConnectionStringBuilder(DatabaseConfiguration.Require(config));

        Assert.True(resolved.Pooling);
        Assert.False(resolved.AllowLoadLocalInfile);
        Assert.True(resolved.AllowUserVariables);
    }
    [Theory][InlineData(null)][InlineData("")][InlineData("  ")]
    public void MissingDatabaseConfigurationFailsWithoutCredentialDisclosure(string? value)
    {
        var config=new ConfigurationManager();config.AddInMemoryCollection(new Dictionary<string,string?>{{"ConnectionStrings:DefaultConnection",value}});
        var exception=Assert.Throws<InvalidOperationException>(()=>DatabaseConfiguration.Require(config));
        Assert.DoesNotContain("Password=",exception.Message,StringComparison.OrdinalIgnoreCase);
    }
}
