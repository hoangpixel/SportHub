using Microsoft.Extensions.Configuration;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportEmailConfigurationTests
{
    [Theory]
    [InlineData("SupportEmail__FrontendBaseUrl", "SupportEmail:FrontendBaseUrl", "https://test.example/support")]
    [InlineData("MailTransport__Host", "MailTransport:Host", "smtp.example.invalid")]
    [InlineData("MailTransport__Port", "MailTransport:Port", "587")]
    [InlineData("MailTransport__Username", "MailTransport:Username", "sender@example.invalid")]
    [InlineData("MailTransport__Password", "MailTransport:Password", "synthetic-test-only")]
    [InlineData("MailTransport__FromAddress", "MailTransport:FromAddress", "sender@example.invalid")]
    public void DevelopmentBindsExplicitSupportMailKeys(string source, string key, string value)
    {
        WithEnv(source + "=\"" + value + "\"", (config, root) => {
            LocalDotEnvConfiguration.AddDefaults(config, root, "Development"); Assert.Equal(value, config[key]);
            Assert.False(config.GetValue<bool>("SupportEmail:Enabled"));
        });
    }
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public void ExplicitEmailFlagOverridesLowerPriorityJsonDefault(bool enabled)
    {
        WithEnv("SupportEmail__Enabled=" + enabled, (config, root) => {
            config.AddInMemoryCollection(new Dictionary<string,string?> { ["SupportEmail:Enabled"] = (!enabled).ToString() });
            config.AddEnvironmentVariables();
            LocalDotEnvConfiguration.AddDefaults(config, root, "Development");
            Assert.Equal(enabled, config.GetValue<bool>("SupportEmail:Enabled"));
        });
    }
    [Fact]
    public void ExplicitProcessDisableCannotBeOverriddenByLocalDotEnv()
    {
        WithEnv("SupportEmail__Enabled=true\nMailTransport__Host=local.invalid", (config, root) => {
            config.AddEnvironmentVariables();
            config.AddInMemoryCollection(new Dictionary<string,string?> { ["SupportEmail:Enabled"]="false", ["MailTransport:Host"]="process.invalid" });
            LocalDotEnvConfiguration.AddDefaults(config, root, "Development");
            Assert.False(config.GetValue<bool>("SupportEmail:Enabled")); Assert.Equal("process.invalid", config["MailTransport:Host"]);
        });
    }
    [Fact]
    public void MissingFlagsStayOffAndDevelopmentFileDoesNotActivateProduction()
    {
        WithEnv("SupportEmail__Enabled=true\nMailTransport__Password=synthetic-test-only", (config, root) => {
            LocalDotEnvConfiguration.AddDefaults(config, root, "Production");
            Assert.False(config.GetValue<bool>("SupportEmail:Enabled")); Assert.Null(config["MailTransport:Password"]);
        });
        using var missing = new ConfigurationManager(); Assert.False(missing.GetValue<bool>("SupportEmail:Enabled"));
    }
    private static void WithEnv(string text, Action<ConfigurationManager,string> action)
    {
        var root=Path.Combine(Path.GetTempPath(),"SportHub-Mail-Binding-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        var file=Path.Combine(root,".env"); File.WriteAllText(file,text);
        try { using var config=new ConfigurationManager(); action(config,root); }
        finally { File.Delete(file); Directory.Delete(root); }
    }
}
