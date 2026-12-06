using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.EnvironmentVariables;

namespace SportHub.API.Helpers;

/// <summary>Allowlisted local settings; Development places .env below process/CLI overrides.</summary>
public static class LocalDotEnvConfiguration
{
    public static void AddDefaults(ConfigurationManager configuration, string contentRoot,
        string environmentName = "Production")
    {
        var development = string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase);
        var path = Path.Combine(contentRoot, ".env");
        if (!File.Exists(path)) return;

        var values = new Dictionary<string, string?>();
        var lineNumber = 0;
        foreach (var line in File.ReadLines(path))
        {
            lineNumber++;
            var text = line.Trim();
            if (text.Length == 0 || text.StartsWith('#')) continue;
            var separator = text.IndexOf('=');
            if (separator < 0) continue;
            var name = text[..separator].Trim();
            var key = name switch
            {
                "ConnectionStrings__DefaultConnection" when development => "ConnectionStrings:DefaultConnection",
                "DemoAccounts__AutoSeedOnFreshDatabase" when development => "DemoAccounts:AutoSeedOnFreshDatabase",
                "DemoAccounts__SharedPassword" when development => "DemoAccounts:SharedPassword",
                "RankSeasons__Finalization__Mode" when development => "RankSeasons:Finalization:Mode",
                "RankSeasons__Finalization__SportId" when development => "RankSeasons:Finalization:SportId",
                _ when development && name.StartsWith("RankSeasons__Finalization__SeasonIds__", StringComparison.Ordinal)
                    && int.TryParse(name["RankSeasons__Finalization__SeasonIds__".Length..], out var seasonIndex) && seasonIndex >= 0
                    => $"RankSeasons:Finalization:SeasonIds:{seasonIndex}",
                "Payment__PayOS__Enabled" when development => "Payment:PayOS:Enabled",
                "Payment__PayOS__ClientId" when development => "Payment:PayOS:ClientId",
                "Payment__PayOS__ApiKey" when development => "Payment:PayOS:ApiKey",
                "Payment__PayOS__ChecksumKey" when development => "Payment:PayOS:ChecksumKey",
                "Payment__PayOS__FrontendUrl" when development => "Payment:PayOS:FrontendUrl",
                "Mapbox__AccessToken" => "Mapbox:AccessToken",
                "AzureStorage__ConnectionString" => "AzureStorage:ConnectionString",
                "AzureStorage__ContainerName" => "AzureStorage:ContainerName",
                "Jwt__Key" => "Jwt:Key",
                "Jwt__Issuer" => "Jwt:Issuer",
                "Jwt__Audience" => "Jwt:Audience",
                "GoogleAuth__Enabled" => "GoogleAuth:Enabled",
                "GoogleAuth__ClientId" => "GoogleAuth:ClientId",
                "SupportRealtime__Enabled" when development => "SupportRealtime:Enabled",
                "SupportNotifications__Enabled" when development => "SupportNotifications:Enabled",
                "SupportEmail__Enabled" when development => "SupportEmail:Enabled",
                "SupportEmail__FrontendBaseUrl" when development => "SupportEmail:FrontendBaseUrl",
                "MailTransport__Host" when development => "MailTransport:Host",
                "MailTransport__Port" when development => "MailTransport:Port",
                "MailTransport__Username" when development => "MailTransport:Username",
                "MailTransport__Password" when development => "MailTransport:Password",
                "MailTransport__FromAddress" when development => "MailTransport:FromAddress",
                "PasswordReset__Enabled" => "PasswordReset:Enabled",
                "PasswordReset__HmacSecret" => "PasswordReset:HmacSecret",
                "PasswordResetSmtp__Enabled" => "PasswordResetSmtp:Enabled",
                "PasswordResetSmtp__Host" => "PasswordResetSmtp:Host",
                "PasswordResetSmtp__Port" => "PasswordResetSmtp:Port",
                "PasswordResetSmtp__Username" => "PasswordResetSmtp:Username",
                "PasswordResetSmtp__Password" => "PasswordResetSmtp:Password",
                _ => null
            };
            if (key is null) continue;
            var value = text[(separator + 1)..].Trim();
            if (value.StartsWith('"') || value.StartsWith('\''))
            {
                if (value.Length < 2 || value[^1] != value[0])
                    throw new InvalidOperationException($"Invalid .env quoting at line {lineNumber}.");
                value = value[1..^1];
            }
            values[key] = value;
        }

        // WebApplicationBuilder and the EF factory add appsettings/secrets before the
        // unprefixed process environment provider. Host-prefixed sources may occur earlier.
        // Preserve CLI/process priority, including explicit empty Azure/JWT values.
        var index = 0; // Non-Development keeps the existing Azure/JWT fallback behavior.
        if (development)
        {
            index = configuration.Sources.Count;
            for (var i = 0; i < configuration.Sources.Count; i++)
                if (configuration.Sources[i] is EnvironmentVariablesConfigurationSource source
                    && string.IsNullOrEmpty(source.Prefix))
                {
                    index = i;
                    break;
                }
            if (index == configuration.Sources.Count)
                for (var i = configuration.Sources.Count - 1; i >= 0; i--)
                    if (configuration.Sources[i] is CommandLineConfigurationSource)
                    {
                        index = i;
                        break;
                    }
        }
        configuration.Sources.Insert(index, new MemoryConfigurationSource { InitialData = values });
    }
}
