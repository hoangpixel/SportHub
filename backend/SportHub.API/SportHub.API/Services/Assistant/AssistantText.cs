using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SportHub.API.Services.Assistant;

public static partial class AssistantText
{
    public const int QuestionLimit = 400;
    private static readonly JsonSerializerOptions PromptJson = new(JsonSerializerDefaults.Web)
    {
        // Prompt text is sent to the model as data.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string PromptPayload(object value) => JsonSerializer.Serialize(value, PromptJson);

    public static string RequireQuestion(string? question)
    {
        var value = question?.Trim();
        if (string.IsNullOrEmpty(value) || value.Length > QuestionLimit || value.Any(char.IsControl))
        {
            throw AssistantException.InvalidInput("Vui lòng nhập câu hỏi từ 1 đến 400 ký tự trên một dòng.");
        }
        return value;
    }

    public static string Normalize(string text)
    {
        var plain = new string(text.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD)
            .Where(value => CharUnicodeInfo.GetUnicodeCategory(value) != UnicodeCategory.NonSpacingMark).ToArray());
        return NonWord().Replace(plain, " ").Trim();
    }

    public static bool HasPhrase(string normalized, string phrase) =>
        (" " + normalized + " ").Contains(" " + phrase + " ", StringComparison.Ordinal);

    public static bool HasPrivateDetails(string text, string normalized) =>
        ContactDetail().IsMatch(text) || BookingReference().IsMatch(text)
        || SelfIdentification().IsMatch(normalized) || ExplicitReference().IsMatch(normalized);

    [GeneratedRegex(@"[\p{L}\p{N}._%+-]+@[\p{L}\p{N}.-]+\.[\p{L}]{2,}|(?<!\w)(?:\+84|84|0)(?:[\s.()-]*\d){9,10}(?![\s.()-]*\d|\w)")]
    private static partial Regex ContactDetail();

    [GeneratedRegex(@"\b(?:[A-Z]{2,}-?\d{4,}[A-Z0-9]*|BG-\d+-\d{8})\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BookingReference();

    [GeneratedRegex(@"\b(?:toi ten|minh ten|ten (?:cua )?(?:toi|minh|em) la|so tai khoan (?:cua )?(?:toi|minh|em) la)\b")]
    private static partial Regex SelfIdentification();

    [GeneratedRegex(@"\bma (?:dat san|don|giao dich|thanh toan) (?:la )?\d{3,}\b")]
    private static partial Regex ExplicitReference();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NonWord();
}
