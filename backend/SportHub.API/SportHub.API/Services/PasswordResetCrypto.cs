using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;

namespace SportHub.API.Services;

public sealed class PasswordResetFault(int status) : Exception(status switch
{
    429 => "Có quá nhiều yêu cầu. Vui lòng thử lại sau.",
    503 => "Chức năng tạm thời chưa sẵn sàng. Vui lòng thử lại sau.",
    _ => "Không thể hoàn tất yêu cầu. Mã hoặc quyền đặt lại không hợp lệ hoặc đã hết hạn."
})
{ public int Status { get; } = status; }

public sealed class PasswordResetCrypto(IConfiguration config)
{
    private byte[] Key()
    {
        try
        {
            var key = Convert.FromBase64String(config["PasswordReset:HmacSecret"] ?? "");
            if (!bool.TryParse(config["PasswordReset:Enabled"], out var enabled) || !enabled || key.Length < 32)
            {
                throw new FormatException();
            }
            return key;
        }
        catch (FormatException)
        {
            throw new PasswordResetFault(503);
        }
    }
    public void RequireReady() => Key();
    public string Mac(string value) => Convert.ToHexStringLower(HMACSHA256.HashData(Key(), Encoding.UTF8.GetBytes(value)));
    public static string Otp() =>
        RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    public static string Grant() =>
        Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));
    public static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    public static bool Equal(string? a, string? b) => a is not null && b is not null &&
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
    public static string Email(string? input)
    {
        var value = input?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > 150 || value.Any(c => c > 127 || char.IsControl(c))
            ||
            !MailAddress.TryCreate(value, out var parsed)
            || parsed.Address != value
            || parsed.DisplayName.Length != 0
            || !value.Contains('@'))
        {
            throw new PasswordResetFault(400);
        }
        return value.ToLowerInvariant();
    }
}
