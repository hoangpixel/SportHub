using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SportHub.API.Data;
using SportHub.API.DTOs.User;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

// Offline semantic/concurrency tests. InMemory gate is NOT proof of MySQL row-lock behavior.
public sealed class PasswordResetTests : IDisposable
{
    private readonly DbContextOptions<AppDbContext> options = new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    private readonly PasswordHasher<User> hasher = new();
    private readonly Clock clock = new();
    private readonly Mail mail = new();
    private readonly Queue queue = new();
    private readonly IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["PasswordReset:Enabled"] = "true", ["PasswordReset:HmacSecret"] = Convert.ToBase64String(new byte[32]),
        ["Jwt:Key"] = "offline-n2-fixture-signing-key-64-characters-not-production-secret!!"
    }).Build();
    private readonly AppDbContext db;
    private const string Email = "fixture@example.invalid", Old = "OldPassword123!", New = "NewPassword123!", Ip = "192.0.2.1";
    public PasswordResetTests()
    {
        db = new(options);
        var user = new User { Id = 1, Username = "fixture", Email = Email, Status = UserStatus.Active };
        user.PasswordHash = hasher.HashPassword(user, Old);
        db.Users.Add(user); db.SaveChanges(); db.ChangeTracker.Clear();
    }
    private PasswordResetService Service(AppDbContext? context = null) => new(context ?? db, new(config), hasher, new(config), mail, queue, clock);
    private UserService Users(AppDbContext? context = null) => new(new UserRepository(context ?? db), new RoleRepository(context ?? db), hasher);
    private async Task<PasswordResetService.RequestResult> Request()
    {
        var result = await Service().RequestAsync(Email, Ip);
        await Drain(); return result;
    }
    private async Task Drain() { while (queue.Items.TryDequeue(out var delivery)) await Service().DeliverAsync(delivery); }
    private async Task<PasswordResetService.GrantResult> Grant()
    { var r = await Request(); return await Service().VerifyAsync(Email, r.ChallengeId, mail.LastOtp!, Ip); }
    private Task Reset(string token) => Service().ResetAsync(Email, token, New, New, Ip);
    private static async Task Fault(int status, Func<Task> action) => Assert.Equal(status, (await Assert.ThrowsAsync<PasswordResetFault>(action)).Status);
    private async Task Mutate(Action<User> action)
    { db.ChangeTracker.Clear(); action(await db.Users.SingleAsync()); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); }

    [Fact]
    public async Task FullFlowConsumesProofRejectsOldPasswordAndRevokesExistingJwt()
    {
        var jwt = new JwtHelper(config);
        var oldUser = await new UserRepository(db).GetByIdAsync(1);
        var oldVersion = jwt.CredentialVersion(oldUser!);
        var grant = await Grant();
        Assert.Equal(43, grant.ResetToken.Length);
        var challenge = await db.PasswordResetChallenges.AsNoTracking().SingleAsync();
        Assert.Null(challenge.OtpMac); Assert.NotEqual(grant.ResetToken, challenge.GrantHash);
        await Reset(grant.ResetToken);
        var auth = new AuthService(new UserRepository(db), new RoleRepository(db), hasher, jwt);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => auth.LoginAsync(new() { UsernameOrEmail = Email, Password = Old }));
        Assert.Equal(1, (await auth.LoginAsync(new() { UsernameOrEmail = Email, Password = New })).UserId);
        var context = new TokenValidatedContext(new DefaultHttpContext(), new AuthenticationScheme("Bearer", null, typeof(JwtBearerHandler)), new JwtBearerOptions())
        { Principal = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, "1"), new Claim("credential_version", oldVersion) }, "Bearer")) };
        await new CurrentAccountJwtEvents(new UserRepository(db), jwt).TokenValidated(context);
        Assert.NotNull(context.Result?.Failure);
        await Fault(400, () => Reset(grant.ResetToken));
        challenge = await db.PasswordResetChallenges.AsNoTracking().SingleAsync();
        Assert.Equal("CONSUMED", challenge.State); Assert.Null(challenge.GrantHash);
    }
    [Theory]
    [InlineData("missing")][InlineData("disabled")][InlineData("google-only")]
    public async Task IneligibleRequestsHaveSamePublicShapeAndNeverSend(string kind)
    {
        if (kind == "disabled") await Mutate(u => u.Status = UserStatus.Banned);
        if (kind == "google-only") await Mutate(u => u.PasswordHash = null);
        var r = await Service().RequestAsync(kind == "missing" ? "missing@example.invalid" : Email, Ip);
        Assert.Equal(PasswordResetService.GenericMessage, r.Message); Assert.Equal(300, r.ExpiresInSeconds);
        Assert.Equal(60, r.ResendAfterSeconds); Assert.True(Guid.TryParse(r.ChallengeId, out _));
        Assert.Empty(queue.Items); Assert.Empty(db.PasswordResetChallenges); Assert.Equal(0, mail.Calls);
    }
    [Fact]
    public async Task WrongOtpCommitsAttemptsAndFifthAttemptRevokes()
    {
        var r = await Request(); var wrong = mail.LastOtp == "000000" ? "111111" : "000000";
        for (var i = 1; i <= 5; i++)
        {
            await Fault(400, () => Service().VerifyAsync(Email, r.ChallengeId, wrong, Ip));
            Assert.Equal(i, (await db.PasswordResetChallenges.AsNoTracking().SingleAsync()).Attempts);
        }
        await Fault(400, () => Service().VerifyAsync(Email, r.ChallengeId, mail.LastOtp!, Ip));
        Assert.Equal("REVOKED", (await db.PasswordResetChallenges.AsNoTracking().SingleAsync()).State);
    }
    [Fact]
    public async Task OtpExpiryIsExactAndUsedOtpCannotIssueSecondGrant()
    {
        var r = await Request(); clock.Advance(300);
        await Fault(400, () => Service().VerifyAsync(Email, r.ChallengeId, mail.LastOtp!, Ip));
        r = await Request(); await Service().VerifyAsync(Email, r.ChallengeId, mail.LastOtp!, Ip);
        await Fault(400, () => Service().VerifyAsync(Email, r.ChallengeId, mail.LastOtp!, Ip));
    }
    [Fact]
    public async Task InvalidCrossAccountExpiredGrantCannotReset()
    {
        var g = await Grant();
        await Fault(400, () => Reset(new string('x', 43)));
        await Fault(400, () => Service().ResetAsync("other@example.invalid", g.ResetToken, New, New, Ip));
        clock.Advance(300); await Fault(400, () => Reset(g.ResetToken));
    }
    [Fact]
    public async Task CooldownAndResendOnlyAllowNewestNonceAndRevokePriorGrant()
    {
        var r = await Request(); var otp = mail.LastOtp!;
        await Request(); Assert.Equal(1, mail.Calls);
        var g = await Service().VerifyAsync(Email, r.ChallengeId, otp, Ip);
        clock.Advance(60); var next = await Request(); Assert.NotEqual(r.ChallengeId, next.ChallengeId);
        await Fault(400, () => Reset(g.ResetToken));
        await Fault(400, () => Service().VerifyAsync(Email, r.ChallengeId, otp, Ip));
        Assert.NotNull(await Service().VerifyAsync(Email, next.ChallengeId, mail.LastOtp!, Ip));
    }
    [Fact]
    public async Task RateLimitsApplyAcrossIpsAndUnknownEmails()
    {
        for (var i = 0; i < 4; i++) { await Service().RequestAsync(Email, "192.0.2." + i); await Drain(); clock.Advance(60); }
        Assert.Equal(3, mail.Calls);
        clock.Advance(3600); await Request(); Assert.Equal(4, mail.Calls);
        for (var i = 0; i < 15; i++) await Fault(400, () => Service().VerifyAsync("absent@example.invalid", Guid.Empty.ToString(), "123456", Ip));
        await Fault(429, () => Service().VerifyAsync("absent@example.invalid", Guid.Empty.ToString(), "123456", Ip));
    }
    [Fact]
    public async Task IpRequestLimitAndGrantGuessingAreBounded()
    {
        for (var i = 0; i < 10; i++) await Service().RequestAsync($"absent{i}@example.invalid", Ip);
        await Request(); Assert.Equal(0, mail.Calls);
        clock.Advance(3600); var g = await Grant();
        for (var i = 0; i < 10; i++) await Fault(400, () => Reset(new string('x', 43)));
        await Fault(429, () => Reset(g.ResetToken));
    }
    [Theory]
    [InlineData("email")][InlineData("disabled")][InlineData("credential")]
    public async Task DestinationStatusAndCredentialAreRechecked(string change)
    {
        var g = await Grant();
        if (change == "email") await Mutate(u => u.Email = "changed@example.invalid");
        if (change == "disabled") await Mutate(u => u.Status = UserStatus.Banned);
        if (change == "credential") await Users().ChangePasswordAsync(1, new() { OldPassword = Old, NewPassword = New, ConfirmPassword = New });
        await Fault(400, () => Service().ResetAsync(change == "email" ? "changed@example.invalid" : Email, g.ResetToken, New, New, Ip));
    }
    [Fact]
    public async Task FailedOrRejectedMailCannotCreateUsableOtp()
    {
        mail.Fail = true; var r = await Request();
        Assert.Equal("REVOKED", (await db.PasswordResetChallenges.AsNoTracking().SingleAsync()).State);
        await Fault(400, () => Service().VerifyAsync(Email, r.ChallengeId, "123456", Ip));
        queue.Reject = true; clock.Advance(60); await Request();
        Assert.Equal(1, mail.Calls); Assert.Equal("REVOKED", (await db.PasswordResetChallenges.AsNoTracking().SingleAsync()).State);
    }
    [Fact]
    public async Task QueuedSupersededExpiredAndChangedDestinationAreNotSent()
    {
        await Service().RequestAsync(Email, Ip); clock.Advance(60); await Service().RequestAsync(Email, Ip);
        await Drain(); Assert.Equal(1, mail.Calls);
        clock.Advance(60); await Service().RequestAsync(Email, Ip); clock.Advance(300);
        await Drain(); Assert.Equal(1, mail.Calls);
        clock.Advance(3600); await Service().RequestAsync(Email, Ip);
        await Mutate(u => u.Email = "changed@example.invalid"); await Drain(); Assert.Equal(1, mail.Calls);
    }
    [Fact]
    public async Task StoredProofAndRateKeysNeverContainRawSecrets()
    {
        await Request(); var c = await db.PasswordResetChallenges.AsNoTracking().SingleAsync();
        Assert.Equal(64, c.OtpMac!.Length); Assert.NotEqual(mail.LastOtp, c.OtpMac);
        Assert.Equal(64, c.EmailMac.Length);
        Assert.Equal(3, await db.PasswordResetRateBuckets.CountAsync());
        Assert.All(await db.PasswordResetRateBuckets.ToListAsync(), b => Assert.Matches("^[a-f0-9]{64}$", b.BucketKey));
    }
    [Theory]
    [InlineData("false", "")][InlineData("true", "")][InlineData("true", "invalid")]
    public async Task DisabledOrMissingSecretFailsBeforeDatabaseOrMail(string enabled, string secret)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>
        { ["PasswordReset:Enabled"] = enabled, ["PasswordReset:HmacSecret"] = secret }).Build();
        var service = new PasswordResetService(db, new(configuration), hasher, new(config), mail, queue, clock);
        await Fault(503, () => service.RequestAsync(Email, Ip));
        await Fault(503, () => service.VerifyAsync(Email, Guid.Empty.ToString(), "123456", Ip));
        await Fault(503, () => service.ResetAsync(Email, new string('x', 43), New, New, Ip));
        Assert.Empty(db.PasswordResetRateBuckets); Assert.Equal(0, mail.Calls);
    }
    [Fact]
    public async Task DisabledAndMissingSmtpConfigurationCannotSend()
    {
        var empty = new ConfigurationBuilder().Build();
        await Fault(503, () => new SmtpPasswordResetMail(empty).SendAsync(Email, "123456", default));
        mail.Ready = false; await Fault(503, () => Service().RequestAsync(Email, Ip));
        Assert.Empty(db.PasswordResetRateBuckets); Assert.Equal(0, mail.Calls);
    }
    [Fact]
    public async Task ConcurrentResetAndFirstPasswordHaveOneWinnerWithIndependentContexts()
    {
        var g = await Grant();
        var outcomes = await Race(async context => { await Service(context).ResetAsync(Email, g.ResetToken, New, New, Ip); });
        Assert.Equal(1, outcomes.Count(x => x));
        await Mutate(u => { u.PasswordHash = null; u.AuthProviders.Add(new() { ProviderSubject = "fixture-sub" }); });
        outcomes = await Race(async context => { await Users(context).ChangePasswordAsync(1, new() { NewPassword = New, ConfirmPassword = New }); });
        Assert.Equal(1, outcomes.Count(x => x));
        Assert.Single(await db.UserAuthProviders.ToListAsync());
    }
    [Fact]
    public async Task ConcurrentVerifyAndRequestHaveOneWinnerAndOneDelivery()
    {
        await Race(async context => { await Service(context).RequestAsync(Email, Ip); });
        Assert.Single(queue.Items); await Drain();
        var nonce = (await db.PasswordResetChallenges.AsNoTracking().SingleAsync()).Nonce;
        var results = await Race(async context => { await Service(context).VerifyAsync(Email, nonce, mail.LastOtp!, Ip); });
        Assert.Equal(1, results.Count(x => x));
    }
    [Fact]
    public async Task GoogleOnlyWithoutIdentityAndInactiveCannotSetFirstPassword()
    {
        await Mutate(u => u.PasswordHash = null);
        await Assert.ThrowsAsync<ArgumentException>(() => Users().ChangePasswordAsync(1, new() { NewPassword = New, ConfirmPassword = New }));
        await Mutate(u => { u.AuthProviders.Add(new() { ProviderSubject = "fixture-sub" }); u.Status = UserStatus.Banned; });
        await Assert.ThrowsAsync<ArgumentException>(() => Users().ChangePasswordAsync(1, new() { NewPassword = New, ConfirmPassword = New }));
    }
    private async Task<bool[]> Race(Func<AppDbContext, Task> action)
    {
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<bool> Run() { using var context = new AppDbContext(options); await start.Task;
            try { await action(context); return true; } catch (Exception ex) when (ex is PasswordResetFault or ArgumentException) { return false; } }
        var a = Run(); var b = Run(); start.SetResult(); return await Task.WhenAll(a, b);
    }
    [Fact]
    public async Task InvalidPasswordDoesNotConsumeGrantAndPasswordAccountsRequireOldPassword()
    {
        var g = await Grant();
        foreach (var password in new[] { "short", "        ", new string('a', 101), Old })
            await Fault(400, () => Service().ResetAsync(Email, g.ResetToken, password, password, Ip));
        await Fault(400, () => Service().ResetAsync(Email, g.ResetToken, New, "different", Ip));
        await Assert.ThrowsAsync<ArgumentException>(() => Users().ChangePasswordAsync(1, new() { NewPassword = New, ConfirmPassword = New }));
        await Reset(g.ResetToken);
    }
    [Theory]
    [InlineData("Name <a@example.invalid>")][InlineData("a@example.invalid,b@example.invalid")]
    [InlineData("a@example.invalid\r\nBcc:b@example.invalid")][InlineData("invalid")]
    public async Task InvalidEmailNeverCreatesBucketsOrSendsMail(string email)
    {
        await Fault(400, () => Service().RequestAsync(email, Ip));
        Assert.Empty(db.PasswordResetRateBuckets); Assert.Equal(0, mail.Calls);
    }
    [Fact]
    public async Task ResetRacingPasswordChangeCannotBothUseOldCredential()
    {
        var g = await Grant(); var counter = 0;
        var outcomes = await Race(async context =>
        {
            if (Interlocked.Increment(ref counter) == 1) await Service(context).ResetAsync(Email, g.ResetToken, New, New, Ip);
            else await Users(context).ChangePasswordAsync(1, new() { OldPassword = Old, NewPassword = "AnotherPassword123!", ConfirmPassword = "AnotherPassword123!" });
        });
        Assert.Equal(1, outcomes.Count(x => x));
    }
    public void Dispose() => db.Dispose();
    private sealed class Clock : TimeProvider
    { private DateTimeOffset now = DateTimeOffset.UtcNow; public override DateTimeOffset GetUtcNow() => now; public void Advance(int seconds) => now = now.AddSeconds(seconds); }
    private sealed class Queue : IPasswordResetQueue
    { public System.Collections.Concurrent.ConcurrentQueue<PasswordResetDelivery> Items { get; } = new(); public bool Reject;
        public bool Enqueue(PasswordResetDelivery d) { if (Reject) return false; Items.Enqueue(d); return true; } }
    private sealed class Mail : IPasswordResetMail
    { public string? LastOtp; public int Calls; public bool Fail; public bool Ready = true;
        public void RequireReady() { if (!Ready) throw new PasswordResetFault(503); }
        public Task SendAsync(string recipient, string otp, CancellationToken token) { Calls++; if (Fail) throw new Exception("private-smtp-fixture"); LastOtp = otp; return Task.CompletedTask; } }
}
