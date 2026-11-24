using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using SportHub.API.Exceptions;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

// Real RSA signatures and IdentityModel validation, synthetic keys/claims only; never network.
public sealed class GoogleTokenVerifierTests : IDisposable
{
    private readonly RSA rsa = RSA.Create(2048);
    private readonly DateTime now = DateTime.UtcNow;
    private const string Audience = "fixture-client.apps.googleusercontent.com";
    private readonly Metadata metadata;

    public GoogleTokenVerifierTests() => metadata = new(new RsaSecurityKey(rsa.ExportParameters(false)) { KeyId = "fixture" });

    private GoogleTokenVerifier Verifier(string? enabled = "true", string? client = Audience) => new(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        { ["GoogleAuth:Enabled"] = enabled, ["GoogleAuth:ClientId"] = client }).Build(), metadata, new Clock(now));

    private string Signed(string issuer = "https://accounts.google.com", string audience = Audience,
        string subject = "fixture-sub", bool verified = true, int expiry = 600, int issued = -10,
        string? email = "fixture@example.invalid", RSA? signingKey = null)
    {
        var claims = new List<Claim> { new("sub", subject), new("email_verified", verified ? "true" : "false", ClaimValueTypes.Boolean) };
        if (email is not null) claims.Add(new("email", email));
        claims.Add(new("picture", "https://lh3.googleusercontent.com/fixture"));
        var payload = new JwtPayload(issuer, audience, claims, now.AddMinutes(-20), now.AddSeconds(expiry), now.AddSeconds(issued));
        return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            new JwtHeader(new SigningCredentials(new RsaSecurityKey(signingKey ?? rsa) { KeyId = "fixture" }, SecurityAlgorithms.RsaSha256)), payload));
    }

    [Theory]
    [InlineData("https://accounts.google.com")]
    [InlineData("accounts.google.com")]
    public async Task ValidRsaGoogleTokenReturnsOnlyVerifiedIdentity(string issuer)
    {
        var result = await Verifier().VerifyAsync(Signed(issuer: issuer));
        Assert.Equal("fixture-sub", result.Subject);
        Assert.Equal("fixture@example.invalid", result.Email);
        Assert.Equal("https://lh3.googleusercontent.com/fixture", result.Picture);
    }

    [Theory]
    [InlineData("issuer")]
    [InlineData("audience")]
    [InlineData("expired")]
    [InlineData("unverified")]
    [InlineData("subject")]
    [InlineData("email")]
    [InlineData("future-iat")]
    public async Task InvalidClaimsFailClosed(string kind)
    {
        var raw = Signed(issuer: kind == "issuer" ? "https://attacker.invalid" : "https://accounts.google.com",
            audience: kind == "audience" ? Audience + "/" : Audience, expiry: kind == "expired" ? -1 : 600,
            verified: kind != "unverified", subject: kind == "subject" ? "" : "fixture-sub",
            email: kind == "email" ? null : "fixture@example.invalid", issued: kind == "future-iat" ? 601 : -10);
        var error = await Assert.ThrowsAsync<GoogleAuthException>(() => Verifier().VerifyAsync(raw));
        Assert.Equal(401, error.StatusCode);
        Assert.DoesNotContain(raw, error.ToString());
        Assert.DoesNotContain("fixture@example.invalid", error.ToString());
    }

    [Fact]
    public async Task ForgedSignatureAndUnsignedTokenAreRejected()
    {
        using var other = RSA.Create(2048);
        var error = await Assert.ThrowsAsync<GoogleAuthException>(() => Verifier().VerifyAsync(Signed(signingKey: other)));
        Assert.Equal(401, error.StatusCode);
        var payload = new JwtPayload("https://accounts.google.com", Audience, [], null, now.AddMinutes(5));
        var unsigned = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(new JwtHeader(), payload));
        Assert.Equal(401, (await Assert.ThrowsAsync<GoogleAuthException>(() => Verifier().VerifyAsync(unsigned))).StatusCode);
    }

    [Theory]
    [InlineData("not-a-token")]
    [InlineData("")]
    [InlineData("e30.e30.signature")]
    public async Task MalformedTokenIsRejectedWithoutLeakingInput(string raw)
    {
        var error = await Assert.ThrowsAsync<GoogleAuthException>(() => Verifier().VerifyAsync(raw));
        Assert.Equal("GOOGLE_TOKEN_INVALID", error.Code);
        Assert.Null(error.InnerException);
    }

    [Theory]
    [InlineData(null, Audience)]
    [InlineData("false", Audience)]
    [InlineData("true", " ")]
    public async Task MissingOrDisabledConfigurationNeverFetchesKeys(string? enabled, string? client)
    {
        var error = await Assert.ThrowsAsync<GoogleAuthException>(() => Verifier(enabled, client).VerifyAsync(Signed()));
        Assert.Equal(503, error.StatusCode);
        Assert.Equal("GOOGLE_AUTH_NOT_CONFIGURED", error.Code);
        Assert.Equal(0, metadata.Calls);
    }

    [Fact]
    public async Task MetadataFailureReturnsSafeUnavailableAndSmallIssuedAtSkewIsAllowed()
    {
        Assert.Equal("fixture-sub", (await Verifier().VerifyAsync(Signed(issued: 60))).Subject);
        metadata.Failure = true;
        var error = await Assert.ThrowsAsync<GoogleAuthException>(() => Verifier().VerifyAsync(Signed()));
        Assert.Equal(503, error.StatusCode);
        Assert.Null(error.InnerException);
    }

    public void Dispose() => rsa.Dispose();
    private sealed class Clock(DateTime now) : TimeProvider { public override DateTimeOffset GetUtcNow() => new(now); }
    private sealed class Metadata(SecurityKey key) : IConfigurationManager<OpenIdConnectConfiguration>
    {
        public int Calls { get; private set; }
        public bool Failure { get; set; }
        public void RequestRefresh() { }
        public Task<OpenIdConnectConfiguration> GetConfigurationAsync(CancellationToken token)
        {
            Calls++;
            if (Failure) throw new HttpRequestException("synthetic metadata failure");
            var configuration = new OpenIdConnectConfiguration(); configuration.SigningKeys.Add(key);
            return Task.FromResult(configuration);
        }
    }
}
