using MySql.Data.MySqlClient;

namespace SportHub.API.Helpers;

// Validation only; configuration still comes from the standard ASP.NET providers.
public static class DatabaseConfiguration
{
    public static string Require(IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connection))
        {
            throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection through application configuration.");
        }
        var target = ParseMySqlTarget(connection);
        target.AllowUserVariables = true;
        target.AllowLoadLocalInfile = false;
        return target.ConnectionString;
    }

    public static MySqlConnectionStringBuilder ParseMySqlTarget(string? connection)
    {
        MySqlConnectionStringBuilder target;
        try
        {
            target = new MySqlConnectionStringBuilder(connection ?? "");
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException("Invalid MySQL connection configuration.");
        }
        catch (MySqlException)
        {
            throw new InvalidOperationException("Invalid MySQL connection configuration.");
        }

        if (!target.ContainsKey("Server") || string.IsNullOrWhiteSpace(target.Server)
            || !target.ContainsKey("Database") || string.IsNullOrWhiteSpace(target.Database)
            || !target.ContainsKey("User ID") || string.IsNullOrWhiteSpace(target.UserID)
            || target.Port is < 1 or > 65535)
        {
            throw new InvalidOperationException("Configure an explicit MySQL server, database, port and username.");
        }
        return target;
    }

    public static bool MatchesConfiguredUsername(string? principal, string username) =>
        !string.IsNullOrWhiteSpace(principal)
        && principal.StartsWith(username + "@", StringComparison.OrdinalIgnoreCase);
}
