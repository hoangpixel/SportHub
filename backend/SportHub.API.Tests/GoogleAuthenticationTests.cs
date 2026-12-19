using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs.Auth;
using SportHub.API.DTOs.User;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

// InMemory fixtures only. MySQL uniqueness/locks are asserted in model/migration tests,
// not misrepresented as live concurrency coverage.
public sealed class GoogleAuthenticationTests : IDisposable
{
    private readonly AppDbContext db = new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly PasswordHasher<User> hasher = new();
    private readonly FakeVerifier verifier = new();
    private readonly JwtHelper jwt;
    private readonly UserRepository users;
    private readonly RoleRepository roles;
    private const string Password = "FixturePassword123!";
    private const string Key = "fixture-signing-key-only-64-characters-never-a-real-production-key!!";

    public GoogleAuthenticationTests()
    {
        jwt = new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:Key"] = Key }).Build());
        users = new(db); roles = new(db);
        var permission = new Permission { Name = "VIEW_TEAMS" };
        var role = new Role { Name = "USER" };
        role.RolePermissions.Add(new RolePermission { Role = role, Permission = permission });
        db.Roles.AddRange(role, new Role { Name = "ADMIN" }); db.SaveChanges(); db.ChangeTracker.Clear();
    }

    private GoogleAuthService Google() => new(db, verifier, users, roles, hasher, jwt);
    private AuthService PasswordAuth() => new(users, roles, hasher, jwt);
    private GoogleLoginRequest Login() => new() { IdToken = "synthetic-fixture-not-google-token" };
    private GoogleLinkRequest Link(string password = Password) => new() { IdToken = "synthetic-fixture-not-google-token", CurrentPassword = password };
    [Fact]
    public async Task FirstGoogleLoginInitializesRanksAndRepeatPreservesExistingRating()
    {
        db.Sports.Add(new Sport{Name="Football",Status="ACTIVE"});await db.SaveChangesAsync();db.ChangeTracker.Clear();
        var first=await Google().LoginAsync(Login());
        var rank=await db.UserSportRanks.SingleAsync();Assert.Equal(first.UserId,rank.UserId);Assert.Equal(0,rank.RatingPoints);Assert.Equal(RankTier.IRON,rank.RankTier);
        rank.RatingPoints=350;rank.RankTier=RankTier.GOLD;rank.RankedMatches=3;rank.Wins=2;rank.Losses=1;await db.SaveChangesAsync();db.ChangeTracker.Clear();
        var repeated=await Google().LoginAsync(Login());Assert.Equal(first.UserId,repeated.UserId);
        var retained=await db.UserSportRanks.SingleAsync();Assert.Equal((350,3,2,1),(retained.RatingPoints,retained.RankedMatches,retained.Wins,retained.Losses));
    }
    [Fact]
    public async Task GoogleLinkAndExistingIdentityLoginDoNotSilentlyCatchUpRanks()
    {
        var user=await Existing();db.Sports.Add(new Sport{Name="Tennis",Status="ACTIVE"});await db.SaveChangesAsync();db.ChangeTracker.Clear();
        await Google().LinkAsync(user.Id,Link());await Google().LoginAsync(Login());
        Assert.Empty(await db.UserSportRanks.ToArrayAsync());Assert.Empty(await db.UserSeasonEnrollments.ToArrayAsync());
    }
    [Fact]
    public async Task NewGoogleAccountSucceedsWhileUpcomingSeasonDefersRank()
    {
        var sport=new Sport{Name="Football",Status="ACTIVE"};db.Sports.Add(sport);await db.SaveChangesAsync();
        var now=DateTime.UtcNow;db.RankSeasons.Add(new RankSeason(sport.Id,1,"Upcoming",now.AddDays(1),now.AddDays(2),now));await db.SaveChangesAsync();db.ChangeTracker.Clear();
        var response=await Google().LoginAsync(Login());Assert.True(response.UserId>0);
        Assert.Single(await db.UserAuthProviders.ToArrayAsync());Assert.Empty(await db.UserSportRanks.ToArrayAsync());
    }
    private async Task<User> Existing(string email = "legacy@example.invalid", UserStatus status = UserStatus.Active, bool password = true)
    {
        var user = new User { Username = "legacy" + Guid.NewGuid().ToString("N"), Email = email, Status = status,
            Profile = new UserProfile { FullName = "Preserve profile", AvatarUrl = "https://custom.invalid/avatar.png" } };
        if (password) user.PasswordHash = hasher.HashPassword(user, Password);
        user.UserRoles.Add(new UserRole { User = user, Role = (await roles.GetByNameAsync("USER"))! });
        db.Users.Add(user); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); return user;
    }

    [Fact]
    public async Task NewGoogleOnlyAccountHasNullPasswordOneIdentityOnlyUserAndExistingJwtShape()
    {
        var result = await Google().LoginAsync(Login());
        var user = (await users.GetByIdAsync(result.UserId))!;
        Assert.Null(user.PasswordHash); Assert.Single(user.AuthProviders);
        Assert.Equal(new[] { "USER" }, result.Roles); Assert.Equal(new[] { "VIEW_TEAMS" }, result.Permissions);
        Assert.Matches("^google[a-f0-9]{32}$", result.Username);
        Assert.Equal("Verified name", user.Profile!.FullName);
        Assert.Equal(verifier.Identity.Picture, user.Profile.AvatarUrl);
        Assert.Equal(verifier.Identity.Picture, result.AvatarUrl);
        var me = await new UserService(users, roles, hasher).GetCurrentUserAsync(user.Id);
        Assert.Equal(verifier.Identity.Picture, me!.AvatarUrl);
        Assert.False(me.HasPassword);
        Assert.Empty(user.SportRanks); Assert.Equal(1, await db.Users.CountAsync());
        var claims = ValidateJwt(result.AccessToken);
        Assert.Equal(user.Id.ToString(), claims.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal(jwt.CredentialVersion(user), claims.FindFirstValue("credential_version"));
        Assert.Equal("USER", claims.FindFirstValue(ClaimTypes.Role));
        Assert.DoesNotContain(Login().IdToken, result.AccessToken);
    }

    [Fact]
    public async Task EmailCollisionNeverAutoLinksOrIssuesAnotherSession()
    {
        var user = await Existing(email: verifier.Identity.Email.ToUpperInvariant());
        var hash = user.PasswordHash;
        var error = await Assert.ThrowsAsync<GoogleAuthException>(() => Google().LoginAsync(Login()));
        Assert.Equal("GOOGLE_EMAIL_CONFLICT", error.Code); Assert.Equal(409, error.StatusCode);
        Assert.Empty(db.UserAuthProviders); Assert.Equal(hash, (await users.GetByIdAsync(user.Id))!.PasswordHash);
        Assert.Equal(1, await db.Users.CountAsync());
    }

    [Fact]
    public async Task LinkedLoginFindsSubjectEvenWhenEmailChangesAndPreservesRolesProfileAndRank()
    {
        var user = await Existing();
        var loaded = (await users.GetByIdAsync(user.Id))!;
        loaded.UserRoles.Add(new UserRole { User = loaded, Role = (await roles.GetByNameAsync("ADMIN"))! });
        loaded.AuthProviders.Add(new UserAuthProvider { User = loaded, ProviderSubject = verifier.Identity.Subject });
        var sport = new Sport { Name = "Fixture Sport" };
        loaded.SportRanks.Add(new UserSportRank(user.Id, 0) { Sport = sport, RatingPoints = 47 });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var result = await Google().LoginAsync(Login());
        Assert.Equal(user.Id, result.UserId); Assert.Contains("ADMIN", result.Roles);
        Assert.Equal(user.Email, result.Email); Assert.Equal(user.Profile!.AvatarUrl, result.AvatarUrl);
        Assert.Equal(47, (await db.UserSportRanks.SingleAsync()).RatingPoints);
        Assert.Equal("Preserve profile", (await users.GetByIdAsync(user.Id))!.Profile!.FullName);
        Assert.Equal(1, await db.Users.CountAsync());
    }

    [Theory]
    [InlineData(UserStatus.Inactive)]
    [InlineData(UserStatus.Banned)]
    public async Task LockedAccountCannotGoogleLoginOrLink(UserStatus status)
    {
        var user = await Existing(status: status);
        db.UserAuthProviders.Add(new UserAuthProvider { UserId = user.Id, ProviderSubject = verifier.Identity.Subject });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        Assert.Equal(401, (await Assert.ThrowsAsync<GoogleAuthException>(() => Google().LoginAsync(Login()))).StatusCode);
        Assert.Equal(401, (await Assert.ThrowsAsync<GoogleAuthException>(() => Google().LinkAsync(user.Id, Link()))).StatusCode);
    }

    [Fact]
    public async Task InvalidProviderTokenCreatesNothing()
    {
        verifier.Invalid = true;
        Assert.Equal(401, (await Assert.ThrowsAsync<GoogleAuthException>(() => Google().LoginAsync(Login()))).StatusCode);
        Assert.Empty(db.Users); Assert.Empty(db.UserAuthProviders);
    }

    [Fact]
    public async Task WrongPasswordIsForbiddenBeforeTokenVerification()
    {
        var user = await Existing();
        var error = await Assert.ThrowsAsync<GoogleAuthException>(() => Google().LinkAsync(user.Id, Link("incorrect")));
        Assert.Equal(403, error.StatusCode); Assert.Equal(0, verifier.Calls); Assert.Empty(db.UserAuthProviders);
    }

    [Fact]
    public async Task SameLinkIsIdempotentAndDoesNotChangePasswordProfileOrExistingSessionVersion()
    {
        var user = await Existing(); var originalHash = user.PasswordHash; var version = jwt.CredentialVersion(user);
        await Google().LinkAsync(user.Id, Link()); await Google().LinkAsync(user.Id, Link());
        var reloaded = (await users.GetByIdAsync(user.Id))!;
        Assert.Single(db.UserAuthProviders); Assert.Equal(originalHash, reloaded.PasswordHash);
        Assert.Equal(version, jwt.CredentialVersion(reloaded));
        Assert.Equal("Preserve profile", reloaded.Profile!.FullName); Assert.Equal("https://custom.invalid/avatar.png", reloaded.Profile.AvatarUrl);
        Assert.Single(reloaded.UserRoles); Assert.Equal(user.Email, reloaded.Email);
    }

    [Fact]
    public async Task CannotStealIdentityOrReplaceAnExistingGoogleLink()
    {
        var owner = await Existing(); var other = await Existing(email: "other@example.invalid");
        await Google().LinkAsync(owner.Id, Link());
        Assert.Equal(409, (await Assert.ThrowsAsync<GoogleAuthException>(() => Google().LinkAsync(other.Id, Link()))).StatusCode);
        verifier.Identity = verifier.Identity with { Subject = "another-google-subject" };
        Assert.Equal(409, (await Assert.ThrowsAsync<GoogleAuthException>(() => Google().LinkAsync(owner.Id, Link()))).StatusCode);
        Assert.Single(db.UserAuthProviders); Assert.Equal(owner.Id, (await db.UserAuthProviders.SingleAsync()).UserId);
    }

    [Fact]
    public async Task GoogleOnlyCannotUsePasswordLoginOrLinkUntilN2FirstPasswordIsSet()
    {
        var result = await Google().LoginAsync(Login());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => PasswordAuth().LoginAsync(new() { UsernameOrEmail = result.Email, Password = Password }));
        Assert.Equal(403, (await Assert.ThrowsAsync<GoogleAuthException>(() => Google().LinkAsync(result.UserId, Link()))).StatusCode);
        var service = new UserService(users, roles, hasher);
        Assert.Null((await users.GetByIdAsync(result.UserId))!.PasswordHash);
        var me = await service.GetCurrentUserAsync(result.UserId);
        Assert.False(me!.HasPassword); Assert.True(me.GoogleLinked);
        var oldVersion = jwt.CredentialVersion((await users.GetByIdAsync(result.UserId))!);
        Assert.True(await service.ChangePasswordAsync(result.UserId,
            new ChangePasswordRequest { NewPassword = "DifferentPassword123!", ConfirmPassword = "DifferentPassword123!" }));
        Assert.NotEqual(oldVersion, jwt.CredentialVersion((await users.GetByIdAsync(result.UserId))!));
        Assert.True((await service.GetCurrentUserAsync(result.UserId))!.HasPassword);
        Assert.Equal(result.UserId, (await Google().LoginAsync(Login())).UserId);
    }

    [Fact]
    public async Task ExistingPasswordLoginAndCredentialVersionRemainCompatibleAndRevokeOnChange()
    {
        var user = await Existing();
        var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(Key), Encoding.UTF8.GetBytes(user.PasswordHash!)));
        Assert.Equal(expected, jwt.CredentialVersion(user));
        var result = await PasswordAuth().LoginAsync(new() { UsernameOrEmail = user.Email, Password = Password });
        Assert.Equal(expected, ValidateJwt(result.AccessToken).FindFirstValue("credential_version"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => PasswordAuth().LoginAsync(new() { UsernameOrEmail = user.Email, Password = "wrong" }));
        var change = new UserService(users, roles, hasher);
        await change.ChangePasswordAsync(user.Id, new() { OldPassword = Password, NewPassword = "ChangedPassword123!", ConfirmPassword = "ChangedPassword123!" });
        Assert.NotEqual(expected, jwt.CredentialVersion((await users.GetByIdAsync(user.Id))!));
        var events = new CurrentAccountJwtEvents(users, jwt);
        var context = JwtContext(ValidateJwt(result.AccessToken)); await events.TokenValidated(context);
        Assert.NotNull(context.Result?.Failure);
    }

    [Fact]
    public async Task PasswordRegistrationStillHashesCredentialsAndCreatesOnlyTheExistingUserRole()
    {
        var registered = await PasswordAuth().RegisterAsync(new RegisterRequest
        { Username = "registered_fixture", Email = "registered@example.invalid", Password = Password, FullName = "Fixture Registration" });
        var user = (await users.GetByIdAsync(registered.Id))!;
        Assert.NotNull(user.PasswordHash); Assert.NotEqual(Password, user.PasswordHash);
        Assert.Equal(PasswordVerificationResult.Success, hasher.VerifyHashedPassword(user, user.PasswordHash, Password));
        Assert.Empty(user.AuthProviders); Assert.Equal("USER", Assert.Single(user.UserRoles).Role.Name);
        Assert.Equal(user.Id, (await PasswordAuth().LoginAsync(new() { UsernameOrEmail = user.Username, Password = Password })).UserId);
    }

    [Fact]
    public async Task GoogleOnlyJwtIsBoundToIdentityAndCurrentAccountAndRehydratesCurrentGrants()
    {
        var first = await Google().LoginAsync(Login()); var original = ValidateJwt(first.AccessToken);
        verifier.Identity = verifier.Identity with { Subject = "other-subject", Email = "other@example.invalid" };
        var second = await Google().LoginAsync(Login());
        Assert.NotEqual(original.FindFirstValue("credential_version"), ValidateJwt(second.AccessToken).FindFirstValue("credential_version"));
        var events = new CurrentAccountJwtEvents(users, jwt);
        var valid = JwtContext(original); await events.TokenValidated(valid); Assert.Null(valid.Result?.Failure);
        db.RolePermissions.RemoveRange(db.RolePermissions); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var revokedGrant = JwtContext(ValidateJwt(first.AccessToken)); await events.TokenValidated(revokedGrant);
        Assert.Empty(revokedGrant.Principal!.FindAll("permission"));
        var user = (await users.GetByIdAsync(first.UserId))!; user.Status = UserStatus.Banned;
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var banned = JwtContext(ValidateJwt(first.AccessToken)); await events.TokenValidated(banned); Assert.NotNull(banned.Result?.Failure);
    }

    [Fact]
    public async Task MissingProviderCredentialFailsClosedAndAnonymousLinkCannotReachService()
    {
        var user = await Existing(password: false); Assert.False(jwt.HasCredential(user));
        Assert.Throws<InvalidOperationException>(() => jwt.GenerateToken(user));
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim("credential_version", "not-valid")], "fixture"));
        var context = JwtContext(principal); await new CurrentAccountJwtEvents(users, jwt).TokenValidated(context);
        Assert.NotNull(context.Result?.Failure);
        var controller = new AuthController(PasswordAuth(), Google()) { ControllerContext = new() { HttpContext = new DefaultHttpContext() } };
        Assert.IsType<UnauthorizedResult>(await controller.LinkGoogle(Link(), default)); Assert.Equal(0, verifier.Calls);
        Assert.NotNull(typeof(AuthController).GetMethod(nameof(AuthController.LinkGoogle))!.GetCustomAttributes(typeof(AuthorizeAttribute), true).Single());
    }

    [Fact]
    public async Task MissingUserRoleDoesNotPersistPartialGoogleAccount()
    {
        db.Roles.RemoveRange(db.Roles); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        Assert.Equal(503, (await Assert.ThrowsAsync<GoogleAuthException>(() => Google().LoginAsync(Login()))).StatusCode);
        Assert.Empty(db.Users); Assert.Empty(db.UserAuthProviders);
    }

    private static ClaimsPrincipal ValidateJwt(string raw) => new JwtSecurityTokenHandler().ValidateToken(raw, new TokenValidationParameters
    {
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Key)), ValidateIssuerSigningKey = true,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256], ValidIssuer = "SportHub.API", ValidAudience = "SportHub.Client",
        ValidateIssuer = true, ValidateAudience = true, ValidateLifetime = true, ClockSkew = TimeSpan.Zero
    }, out _);

    private static TokenValidatedContext JwtContext(ClaimsPrincipal principal) => new(new DefaultHttpContext(),
        new AuthenticationScheme("Bearer", null, typeof(JwtBearerHandler)), new JwtBearerOptions()) { Principal = principal };
    public void Dispose() => db.Dispose();
    private sealed class FakeVerifier : IGoogleTokenVerifier
    {
        public int Calls { get; private set; }
        public bool Invalid { get; set; }
        public VerifiedGoogleIdentity Identity { get; set; } = new("fixture-subject", "google@example.invalid", "Verified name", "https://lh3.googleusercontent.com/fixture");
        public Task<VerifiedGoogleIdentity> VerifyAsync(string idToken, CancellationToken token = default)
        { Calls++; if (Invalid) throw GoogleAuthException.InvalidToken(); return Task.FromResult(Identity); }
    }
}
