namespace SportHub.API.Exceptions;

// Only fixed public messages/codes; never retain the provider token or underlying exception.
public sealed class GoogleAuthException(int statusCode, string code, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public string Code { get; } = code;
    public static GoogleAuthException InvalidToken() => new(401, "GOOGLE_TOKEN_INVALID",
        "Không xác minh được Google ID token. Vui lòng đăng nhập Google lại.");
    public static GoogleAuthException Unavailable() => new(503, "GOOGLE_AUTH_UNAVAILABLE",
        "Không thể xác minh Google lúc này. Vui lòng thử lại sau.");
}
