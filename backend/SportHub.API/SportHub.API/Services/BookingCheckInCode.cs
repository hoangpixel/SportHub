using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace SportHub.API.Services;

public sealed record CheckInCode(string Value, DateTimeOffset ExpiresAt);

public sealed class BookingCheckInCode(IConfiguration configuration, TimeProvider clock)
{
    private const string Prefix = "sporthub-checkin-v1";

    public CheckInCode Issue(int bookingId)
    {
        var expiry = clock.GetUtcNow().AddMinutes(5).ToUnixTimeSeconds();
        var body = FormattableString.Invariant($"{Prefix}.{bookingId}.{expiry}");
        return new($"{body}.{WebEncoders.Base64UrlEncode(Sign(body))}", DateTimeOffset.FromUnixTimeSeconds(expiry));
    }

    public int Read(string value)
    {
        var parts = value.Split('.');
        if (parts.Length != 4 || parts[0] != Prefix
            ||
            !int.TryParse(
                parts[1],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var bookingId)
            || bookingId <= 0
            ||
            !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var expiry)
            ||
            expiry <= clock.GetUtcNow().ToUnixTimeSeconds())
        {
            throw Invalid();
        }
        byte[] supplied;
        try
        {
            supplied = WebEncoders.Base64UrlDecode(parts[3]);
        }
        catch (FormatException)
        {
            throw Invalid();
        }
        if (!CryptographicOperations.FixedTimeEquals(supplied, Sign(string.Join(".", parts, 0, 3))))
        {
            throw Invalid();
        }
        return bookingId;
    }

    private byte[] Sign(string body)
    {
        var shared = configuration["BookingAttendance:SigningKeyBase64"];
        var jwt = configuration["Jwt:Key"];
        var key = !string.IsNullOrWhiteSpace(shared) ? Convert.FromBase64String(shared) :
            !string.IsNullOrWhiteSpace(jwt) ? Encoding.UTF8.GetBytes(jwt) : [];
        if (key.Length == 0)
        {
            throw new InvalidOperationException("Chưa cấu hình khóa ký mã check-in.");
        }
        return HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(body));
    }

    private static BookingRequestException Invalid() =>
        new(409, "Mã QR check-in không hợp lệ hoặc đã hết hạn. Hãy mở mã mới.");
}
