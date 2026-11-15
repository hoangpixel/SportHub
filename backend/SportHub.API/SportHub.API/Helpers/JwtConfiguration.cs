using System.Security.Cryptography;
using System.Text;

namespace SportHub.API.Helpers;

public static class JwtConfiguration
{
    public static void Configure(IConfiguration configuration, IHostEnvironment environment)
    {
        var key = configuration["Jwt:Key"];
        if (string.IsNullOrWhiteSpace(key) && environment.IsDevelopment())
        {
            // Shared by token issuance and validation, regenerated on restart.
            key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            configuration["Jwt:Key"] = key;
        }
        if (string.IsNullOrWhiteSpace(key) || Encoding.UTF8.GetByteCount(key) < 32 ||
            key.Contains("SportHub_Super_Secret_JWT_Key_2026_For_Development_Only", StringComparison.Ordinal))
            throw new InvalidOperationException("Cấu hình Jwt:Key riêng (ít nhất 32 byte) qua environment hoặc user secrets.");
    }
}
