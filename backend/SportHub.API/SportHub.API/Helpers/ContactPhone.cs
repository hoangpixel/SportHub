using System.Text.RegularExpressions;

namespace SportHub.API.Helpers;

public static partial class ContactPhone
{
    [GeneratedRegex(@"[\s().-]")]
    private static partial Regex Separators();
    [GeneratedRegex(@"\A(?:0[35789][0-9]{8}|02[0-9]{9})\z")]
    private static partial Regex VietnamesePhone();
    public static string? Normalize(string? value)
    {
        var phone = Separators().Replace(value?.Trim() ?? "", "");
        if (phone.StartsWith("+84", StringComparison.Ordinal))
        {
            phone = "0" + phone[3..];
        }
        return VietnamesePhone().IsMatch(phone) ? phone : null;
    }
    public static string Require(string? value) => Normalize(value) ?? throw new ArgumentException(
        string.IsNullOrWhiteSpace(value) ? "Vui lòng nhập số điện thoại" : "Số điện thoại không hợp lệ");
}
