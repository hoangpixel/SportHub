using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SportHub.API.Data;

public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        // SQL-generation path: no config files, user secrets, .env, host or credentials.
        // UseMySQL with an explicit string does not auto-detect/open a server.
        if (args.SequenceEqual(new[] { "--offline-schema" }))
            return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseMySQL("Server=offline.invalid;Database=sporthub_manual_test;User ID=offline_export;Pooling=false")
                .Options);
        var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
            ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
            ?? "Development";
        var contentRoot = Directory.GetCurrentDirectory();
        if (!File.Exists(Path.Combine(contentRoot, "appsettings.json")))
        {
            var projectRoot = Path.Combine(contentRoot, "backend", "SportHub.API", "SportHub.API");
            contentRoot = File.Exists(Path.Combine(projectRoot, "appsettings.json")) ? projectRoot : AppContext.BaseDirectory;
        }
        var configuration = new ConfigurationBuilder()
            .SetBasePath(contentRoot)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile($"appsettings.{environment}.json", optional: true);

        if (environment == "Development")
            configuration.AddUserSecrets<AppDbContextFactory>(optional: true);

        var connectionString = Helpers.DatabaseConfiguration.Require(configuration
            .AddEnvironmentVariables()
            .AddCommandLine(args)
            .Build());

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL(connectionString)
            .Options;
        return new AppDbContext(options);
    }
}
