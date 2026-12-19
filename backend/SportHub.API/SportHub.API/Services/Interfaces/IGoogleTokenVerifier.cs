namespace SportHub.API.Services.Interfaces;

public sealed record VerifiedGoogleIdentity(
    string Subject,
    string Email,
    string? Name = null,
    string? Picture = null);

public interface IGoogleTokenVerifier
{
    Task<VerifiedGoogleIdentity> VerifyAsync(string idToken, CancellationToken token = default);
}
