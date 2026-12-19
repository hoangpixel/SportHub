using Microsoft.Extensions.Configuration.Memory;
using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.EnvironmentVariables;

namespace SportHub.API.Helpers;

/// <summary>Development loads .env below process/CLI overrides. Other environments use allowlisted defaults.</summary>
public static class LocalDotEnvConfiguration
{
    public static void AddDefaults(ConfigurationManager configuration, string contentRoot,
        string environmentName = "Production")
    {
        var development = string.Equals(environmentName, Environments.Development, StringComparison.OrdinalIgnoreCase);
        var path = Path.Combine(contentRoot, ".env");
        if (!File.Exists(path))
        {
            return;
        }
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var lineNumber = 0;
        foreach (var line in File.ReadLines(path))
        {
            lineNumber++;
            var text = line.Trim();
            if (text.Length == 0 || text.StartsWith('#'))
            {
                continue;
            }
            var separator = text.IndexOf('=');
            if (separator < 0)
            {
                continue;
            }
            var name = text[..separator].Trim();
            if (name.Length == 0)
            {
                continue;
            }
            var key = development ? name.Replace("__", ":") : name switch
            {
                "Mapbox__AccessToken" => "Mapbox:AccessToken",
                "MAPBOX_ACCESS_TOKEN" => "MAPBOX_ACCESS_TOKEN",
                "Mapbox__PermanentGeocoding" => "Mapbox:PermanentGeocoding",
                "AzureStorage__ConnectionString" => "AzureStorage:ConnectionString",
                "AzureStorage__ContainerName" => "AzureStorage:ContainerName",
                "Jwt__Key" => "Jwt:Key",
                "Jwt__Issuer" => "Jwt:Issuer",
                "Jwt__Audience" => "Jwt:Audience",
                "GoogleAuth__Enabled" => "GoogleAuth:Enabled",
                "GoogleAuth__ClientId" => "GoogleAuth:ClientId",
                "PasswordReset__Enabled" => "PasswordReset:Enabled",
                "PasswordReset__HmacSecret" => "PasswordReset:HmacSecret",
                "PasswordResetSmtp__Enabled" => "PasswordResetSmtp:Enabled",
                "PasswordResetSmtp__Host" => "PasswordResetSmtp:Host",
                "PasswordResetSmtp__Port" => "PasswordResetSmtp:Port",
                "PasswordResetSmtp__Username" => "PasswordResetSmtp:Username",
                "PasswordResetSmtp__Password" => "PasswordResetSmtp:Password",
                "RankSeasons__LifecycleScheduler__Enabled" => "RankSeasons:LifecycleScheduler:Enabled",
                "RankSeasons__Finalization__Mode" => "RankSeasons:Finalization:Mode",
                _ => null
            };
            if (key is null)
            {
                continue;
            }
            var value = text[(separator + 1)..].Trim();
            if (value.StartsWith('"') || value.StartsWith('\''))
            {
                if (value.Length < 2 || value[^1] != value[0])
                {
                    throw new InvalidOperationException($"Invalid .env quoting at line {lineNumber}.");
                }
                value = value[1..^1];
            }
            values[key] = value;
        }

        if (development)
        {
            var legacyKeys = new Dictionary<string, string>
            {
                ["PASSWORD_RESET_ENABLED"] = "PasswordReset:Enabled",
                ["PASSWORD_RESET_HMAC_SECRET"] = "PasswordReset:HmacSecret",
                ["Mail:Host"] = "PasswordResetSmtp:Host",
                ["Mail:Port"] = "PasswordResetSmtp:Port",
                ["Mail:Username"] = "PasswordResetSmtp:Username",
                ["Mail:AppPassword"] = "PasswordResetSmtp:Password"
            };
            foreach (var (legacyKey, key) in legacyKeys)
                if (values.TryGetValue(legacyKey, out var value))
                {
                    values.TryAdd(key, value);
                }
            if (bool.TryParse(values.GetValueOrDefault("PasswordReset:Enabled"), out var resetEnabled) && resetEnabled
                && legacyKeys.Keys.Where(key => key.StartsWith("Mail:", StringComparison.Ordinal))
                    .All(key => !string.IsNullOrWhiteSpace(values.GetValueOrDefault(key))))
            {
                values.TryAdd("PasswordResetSmtp:Enabled", configuration["PasswordResetSmtp:Enabled"] ?? "true");
            }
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
            {
                for (var i = configuration.Sources.Count - 1; i >= 0; i--)
                {
                    if (configuration.Sources[i] is CommandLineConfigurationSource)
                    {
                        index = i;
                        break;
                    }
                }
            }
        }
        configuration.Sources.Insert(index, new MemoryConfigurationSource { InitialData = values });
    }
}
