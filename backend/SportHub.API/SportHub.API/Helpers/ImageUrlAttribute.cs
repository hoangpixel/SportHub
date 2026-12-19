using System.ComponentModel.DataAnnotations;

namespace SportHub.API.Helpers;

[AttributeUsage(AttributeTargets.Property)]
public sealed class ImageUrlAttribute : ValidationAttribute
{
    public override bool IsValid(object? value)
    {
        if (value is not string text || string.IsNullOrWhiteSpace(text))
        {
            return true;
        }
        text = text.Trim();
        if (text.Any(char.IsControl) || text.Contains('\\'))
        {
            return false;
        }
        if (text.StartsWith('/') && !text.StartsWith("//"))
        {
            return true;
        }
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) &&
            uri.Scheme is "http" or "https" && string.IsNullOrEmpty(uri.UserInfo);
    }

    public override string FormatErrorMessage(string name) =>
        $"{name} phải là URL HTTP(S) hoặc đường dẫn bắt đầu bằng / trong website.";
}
