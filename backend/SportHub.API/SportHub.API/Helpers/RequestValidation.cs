using System.ComponentModel.DataAnnotations;
using SportHub.API.Enums;

namespace SportHub.API.Helpers;

public static class RequestValidation
{
    public static void Validate(object request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var results = new List<ValidationResult>();
        if (!Validator.TryValidateObject(request, new ValidationContext(request), results, true))
        {
            throw new ArgumentException(string.Join(" ", results.Select(r => r.ErrorMessage)));
        }
    }

    public static string Username(string? value)
    {
        var name = value?.Trim();
        if (name == null || name.Length < 3 || name.Length > 100)
        {
            throw new ArgumentException("Username phải từ 3 đến 100 ký tự sau khi bỏ khoảng trắng hai đầu.");
        }
        return name;
    }

    public static UserStatus UserStatusValue(string? value)
    {
        // Enum.TryParse also accepts arbitrary numeric values; accept names only.
        var name = Enum.GetNames<UserStatus>().FirstOrDefault(n =>
            string.Equals(n, value?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (name == null)
        {
            throw new ArgumentException("Status chỉ chấp nhận ACTIVE, INACTIVE hoặc BANNED.");
        }
        return Enum.Parse<UserStatus>(name);
    }

    public static string SportStatus(string? value)
    {
        var status = value?.Trim().ToUpperInvariant();
        if (status is not ("ACTIVE" or "INACTIVE"))
        {
            throw new ArgumentException("Status chỉ chấp nhận ACTIVE hoặc INACTIVE.");
        }
        return status;
    }

    public static List<string> Names(IEnumerable<string>? values, bool allowEmpty = false)
    {
        if (values == null || values.Any(string.IsNullOrWhiteSpace))
        {
            throw new ArgumentException("Danh sách không được null hoặc chứa tên rỗng.");
        }
        var names = values.Select(v => v.Trim().ToUpperInvariant()).Distinct().ToList();
        if (!allowEmpty && names.Count == 0)
        {
            throw new ArgumentException("Danh sách phải có ít nhất một tên.");
        }
        return names;
    }

    public static void Page(int page, int size)
    {
        if (page < 1 || size < 1 || size > 100 || (long)(page - 1) * size > int.MaxValue)
        {
            throw new ArgumentException("Page phải >= 1, size từ 1 đến 100 và offset không được vượt giới hạn.");
        }
    }
}
