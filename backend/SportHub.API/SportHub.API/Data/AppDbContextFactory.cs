using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SportHub.API.Data;

public sealed class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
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

        var connectionString = configuration
            .AddEnvironmentVariables()
            .AddCommandLine(args)
            .Build()
            .GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection before running EF tools.");

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL(connectionString)
            .Options;
        return new AppDbContext(options);
    }
}
