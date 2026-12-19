using System.ComponentModel.DataAnnotations;

namespace SportHub.API.DTOs.Auth;

public sealed class GoogleLoginRequest
{
    [Required, StringLength(10000)]
    public string IdToken { get; set; } = string.Empty;
}

public sealed class GoogleLinkRequest
{
    [Required, StringLength(10000)]
    public string IdToken { get; set; } = string.Empty;
    [Required, StringLength(200)]
    public string CurrentPassword { get; set; } = string.Empty;
}
