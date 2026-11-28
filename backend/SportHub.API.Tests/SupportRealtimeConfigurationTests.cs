using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Memory;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportRealtimeConfigurationTests
{
    [Theory]
    [InlineData("SupportRealtime", true)]
    [InlineData("SupportNotifications", true)]
    [InlineData("SupportRealtime", false)]
    [InlineData("SupportNotifications", false)]
    public void ExplicitDevelopmentDotEnvFlagsBind(string section, bool enabled)
    {
        InFixture($"{section}__Enabled={enabled}", config => {
            LocalDotEnvConfiguration.AddDefaults(config, DirectoryPath!, "Development");
            Assert.Equal(enabled, config.GetValue<bool>($"{section}:Enabled"));
        });
    }
    [Fact]
    public void MissingFlagsRemainDisabledAndSupportFixDoesNotEnableMail()
    {
        InFixture("SupportRealtime__Enabled=true\nSupportNotifications__Enabled=true", config => {
            LocalDotEnvConfiguration.AddDefaults(config, DirectoryPath!, "Development");
            Assert.True(config.GetValue<bool>("SupportRealtime:Enabled"));
            Assert.True(config.GetValue<bool>("SupportNotifications:Enabled"));
            Assert.False(config.GetValue<bool>("SupportEmail:Enabled"));
        });
        using var missing = new ConfigurationManager();
        Assert.False(missing.GetValue<bool>("SupportRealtime:Enabled"));
        Assert.False(missing.GetValue<bool>("SupportNotifications:Enabled"));
    }
    [Fact]
    public void DotEnvCannotOverrideExplicitProcessOrCommandLineDisable()
    {
        InFixture("SupportRealtime__Enabled=true\nSupportNotifications__Enabled=true", config => {
            config.AddEnvironmentVariables();
            config.Sources.Add(new MemoryConfigurationSource { InitialData = new Dictionary<string,string?> {
                ["SupportRealtime:Enabled"]="false", ["SupportNotifications:Enabled"]="false" } });
            LocalDotEnvConfiguration.AddDefaults(config, DirectoryPath!, "Development");
            Assert.False(config.GetValue<bool>("SupportRealtime:Enabled"));
            Assert.False(config.GetValue<bool>("SupportNotifications:Enabled"));
        });
    }
    [Fact]
    public void LocalSupportFlagsDoNotActivateProduction()
    {
        InFixture("SupportRealtime__Enabled=true\nSupportNotifications__Enabled=true", config => {
            LocalDotEnvConfiguration.AddDefaults(config, DirectoryPath!, "Production");
            Assert.False(config.GetValue<bool>("SupportRealtime:Enabled"));
            Assert.False(config.GetValue<bool>("SupportNotifications:Enabled"));
        });
    }
    private string? DirectoryPath;
    private void InFixture(string text, Action<ConfigurationManager> action)
    {
        DirectoryPath = Path.Combine(Path.GetTempPath(), "SportHub-Realtime-Config-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllText(Path.Combine(DirectoryPath,".env"),text);
        try { using var config = new ConfigurationManager(); action(config); }
        finally { File.Delete(Path.Combine(DirectoryPath,".env")); Directory.Delete(DirectoryPath); }
    }
}
