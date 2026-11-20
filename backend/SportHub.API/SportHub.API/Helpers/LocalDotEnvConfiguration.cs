using Microsoft.Extensions.Configuration.Memory;

namespace SportHub.API.Helpers;

/// <summary>Optional local Azure/JWT defaults; normal .NET configuration keeps higher priority.</summary>
public static class LocalDotEnvConfiguration
{
    public static void AddDefaults(ConfigurationManager configuration, string contentRoot)
    {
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
                "AzureStorage__ConnectionString" => "AzureStorage:ConnectionString",
                "AzureStorage__ContainerName" => "AzureStorage:ContainerName",
                "Jwt__Key" => "Jwt:Key",
                "Jwt__Issuer" => "Jwt:Issuer",
                "Jwt__Audience" => "Jwt:Audience",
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

        // Insert below appsettings, user secrets, environment and command-line providers.
        // In particular, an explicit empty process value still disables Azure in E2E.
        configuration.Sources.Insert(0, new MemoryConfigurationSource { InitialData = values });
    }
}
