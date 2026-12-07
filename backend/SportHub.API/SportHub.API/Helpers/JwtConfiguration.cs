using System.Security.Cryptography;
using System.Text;

namespace SportHub.API.Helpers;

public static class JwtConfiguration
{
    public static TimeSpan TokenLifetime(IConfiguration configuration, IHostEnvironment? environment)
    {
        var overrideValue = configuration["Jwt:E2ETtlSeconds"];
        if (overrideValue is null)
        {
            return TimeSpan.FromHours(2);
        }
        if (configuration["RankSeasons:Finalization:Mode"] != Services.RankSeasonRuntimePolicy.ControlledE2EMode)
        {
            throw new InvalidOperationException("E2E JWT lifetime requires the ControlledE2E Development mode.");
        }
        Services.RankSeasonRuntimePolicy.RequireDevelopmentConnection(configuration, environment);
        if (!int.TryParse(
            overrideValue,
            System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,
            out var seconds)
            || seconds is < 5 or > 300)
        {
            throw new InvalidOperationException("E2E JWT lifetime must be 5..300 seconds in Development.");
        }
        return TimeSpan.FromSeconds(seconds);
    }
    public static void Configure(IConfiguration configuration, IHostEnvironment environment)
    {
        _ = TokenLifetime(configuration, environment);
        var key = configuration["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(key) && environment.IsDevelopment())
        {
            // Shared by token issuance and validation, regenerated on restart.
            key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            configuration["Jwt:Key"] = key;
        }
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32 ||
            key.Contains("SportHub_Super_Secret_JWT_Key_2026_For_Development_Only", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Cấu hình Jwt:Key riêng (ít nhất 32 byte) qua environment hoặc user secrets.");
        }
    }
}
