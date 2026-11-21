namespace SportHub.API.Helpers;

// Validation only; configuration still comes from the standard ASP.NET providers.
public static class DatabaseConfiguration
{
    public static string Require(IConfiguration configuration)
    {
        var connection=configuration.GetConnectionString("DefaultConnection");
        if(string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("Configure ConnectionStrings:DefaultConnection through user-secrets or environment variables.");
        return connection;
    }
}
