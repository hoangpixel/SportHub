using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using SportHub.API.Exceptions;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Uses the same trusted Microsoft IdentityModel libraries as JwtBearer; no tokeninfo call
// or frontend claims are trusted. Discovery/JWKS address is fixed, never token-controlled.
public sealed class GoogleTokenVerifier(IConfiguration configuration,
    IConfigurationManager<OpenIdConnectConfiguration> metadata, TimeProvider clock) : IGoogleTokenVerifier
{
    public async Task<VerifiedGoogleIdentity> VerifyAsync(string idToken, CancellationToken token = default)
    {
        var clientId = configuration["GoogleAuth:ClientId"]?.Trim();
        if (!bool.TryParse(configuration["GoogleAuth:Enabled"], out var enabled)
            || !enabled
            || string.IsNullOrWhiteSpace(clientId))
        {
            throw new GoogleAuthException(
                503,
                "GOOGLE_AUTH_NOT_CONFIGURED",
                "Đăng nhập Google chưa được cấu hình trên máy chủ.");
        }
        if (string.IsNullOrWhiteSpace(idToken) || idToken.Length > 10000)
        {
            throw GoogleAuthException.InvalidToken();
        }
        var handler = new JwtSecurityTokenHandler
        {
            MapInboundClaims = false,
            MaximumTokenSizeInBytes = 10000
        };
        if (!handler.CanReadToken(idToken))
        {
            throw GoogleAuthException.InvalidToken();
        }
        OpenIdConnectConfiguration discovery;
        try
        {
            discovery = await metadata.GetConfigurationAsync(token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            throw GoogleAuthException.Unavailable();
        }
        if (discovery.SigningKeys.Count == 0)
        {
            throw GoogleAuthException.Unavailable();
        }
        try
        {
            var now = clock.GetUtcNow().UtcDateTime;
            handler.ValidateToken(idToken, new TokenValidationParameters
            {
                RequireSignedTokens = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKeys = discovery.SigningKeys,
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ValidateIssuer = true,
                ValidIssuers = ["accounts.google.com", "https://accounts.google.com"],
                ValidateAudience = true,
                ValidAudience = clientId,
                IgnoreTrailingSlashWhenValidatingAudience = false,
                RequireExpirationTime = true,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero,
                // J2EE allows 5 minutes of issued-at skew, never an expired token.
                LifetimeValidator = (nbf, exp, _, _) => exp.HasValue && exp.Value > now
                    && (!nbf.HasValue || nbf.Value <= now.AddMinutes(5))
            }, out var validated);
            if (validated is not JwtSecurityToken jwt || !jwt.Payload.ContainsKey("iat")
                || jwt.IssuedAt > now.AddMinutes(5)
                || string.IsNullOrWhiteSpace(jwt.Subject)
                || jwt.Subject.Length > 255
                || !jwt.Payload.TryGetValue("email_verified", out var verified)
                || verified is not true)
            {
                throw GoogleAuthException.InvalidToken();
            }
            var email = jwt.Claims.FirstOrDefault(c => c.Type == "email")?.Value;
            if (string.IsNullOrWhiteSpace(email) || email.Length > 150 || !new EmailAddressAttribute().IsValid(email))
            {
                throw GoogleAuthException.InvalidToken();
            }
            return new(jwt.Subject, email.Trim().ToLowerInvariant(),
                jwt.Claims.FirstOrDefault(c => c.Type == "name")?.Value,
                jwt.Claims.FirstOrDefault(c => c.Type == "picture")?.Value);
        }
        catch (SecurityTokenSignatureKeyNotFoundException)
        {
            metadata.RequestRefresh(); // Key rotation: fail this request; never trust unverified payload.
            throw GoogleAuthException.InvalidToken();
        }
        catch (GoogleAuthException)
        {
            throw;
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException or FormatException)
        {
            throw GoogleAuthException.InvalidToken();
        }
    }
}
