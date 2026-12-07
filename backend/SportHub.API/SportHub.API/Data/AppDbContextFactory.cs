using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration.EnvironmentVariables;

namespace SportHub.API.Data;

public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        // SQL-generation path: no config files, user secrets, .env, host or credentials.
        // UseMySQL with an explicit string does not auto-detect/open a server.
        if (args.SequenceEqual(new[] { "--offline-schema" }))
        {
            return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseMySQL("Server=offline.invalid;Database=sporthub_manual_test;User ID=offline_export;Pooling=false")
                .Options);
        }
        var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? "Development";
        var contentRoot = Directory.GetCurrentDirectory();
        if (!IsProjectRoot(contentRoot))
        {
            var projectRoot = Path.Combine(contentRoot, "backend", "SportHub.API", "SportHub.API");
            contentRoot = IsProjectRoot(projectRoot) ? projectRoot : AppContext.BaseDirectory;
        }
        using var configuration = BuildConfiguration(contentRoot, environment, args);
        var connectionString = Helpers.DatabaseConfiguration.Require(configuration);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL(connectionString)
            .Options;
        return new AppDbContext(options);
    }

    // Local JSON is optional; a checkout using .env/User Secrets is still the EF root.
    private static bool IsProjectRoot(string path) => File.Exists(Path.Combine(path, "SportHub.API.csproj"))
        || File.Exists(Path.Combine(path, "appsettings.json"));

    // Source overrides let offline verification supply synthetic private providers;
    // normal EF execution uses the standard User Secrets/process providers.
    public static ConfigurationManager BuildConfiguration(
        string contentRoot,
        string environment,
        string[] args,
        IConfigurationSource? developmentSecrets = null,
        IConfigurationSource? processEnvironment = null)
    {
        using var commandLine = new ConfigurationManager();
        commandLine.AddCommandLine(args);
        environment = commandLine[HostDefaults.EnvironmentKey] ?? environment;
        var configuration = new ConfigurationManager();
        configuration.SetBasePath(contentRoot);
        configuration.AddJsonFile("appsettings.json", optional: true);
        if (string.Equals(environment, Environments.Development, StringComparison.OrdinalIgnoreCase))
        {
            if (developmentSecrets is null)
            {
                configuration.AddUserSecrets<AppDbContextFactory>(optional: true);
            }
            else
            {
                configuration.Sources.Add(developmentSecrets);
            }
        }
        configuration.Sources.Add(processEnvironment ?? new EnvironmentVariablesConfigurationSource());
        configuration.AddCommandLine(args);
        Helpers.LocalDotEnvConfiguration.AddDefaults(configuration, contentRoot, environment);
        return configuration;
    }
}
