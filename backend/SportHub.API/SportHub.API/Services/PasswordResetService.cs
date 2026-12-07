using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed class PasswordResetService(
    AppDbContext db,
    PasswordResetCrypto crypto,
    IPasswordHasher<User> hasher,
    JwtHelper jwt,
    IPasswordResetMail mail,
    IPasswordResetQueue queue,
    TimeProvider clock)
{
    public const string GenericMessage = "Nếu địa chỉ đủ điều kiện, SportHub sẽ gửi mã. Vui lòng kiểm tra cả thư mục Spam.";
    public sealed record RequestResult(
        string Message,
        int ExpiresInSeconds,
        int ResendAfterSeconds,
        string ChallengeId);
    public sealed record GrantResult(string ResetToken, int ExpiresInSeconds)
    { public override string ToString() => "GrantResult[REDACTED]"; }
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private void Ready()
    {
        crypto.RequireReady();
        mail.RequireReady();
    }
    private static bool Eligible(User? u) => u is { Status: UserStatus.Active }
        && !string.IsNullOrEmpty(u.PasswordHash);
    private bool Current(User u, PasswordResetChallenge c) => Eligible(u)
        && PasswordResetCrypto.Equal(c.CredentialVersion, jwt.CredentialVersion(u))
        && PasswordResetCrypto.Equal(c.EmailMac, crypto.Mac("destination:" + PasswordResetCrypto.Email(u.Email)));
    private void Revoke(PasswordResetChallenge c)
    {
        c.State = "REVOKED";
        c.RevokedAt = Now;
        c.OtpMac = null;
        c.GrantHash = null;
    }
    private async Task<User?> UserAsync(string email)
    {
        var id = await db.Users
            .AsNoTracking()
            .Where(u => u.Email.ToLower() == email)
            .Select(u => (int?)u.Id)
            .SingleOrDefaultAsync();
        var user = id is null ? null : await CredentialTransaction.LockUserAsync(db, id.Value);
        return user is not null && string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase) ? user : null;
    }
    private async Task<PasswordResetRateBucket> BucketAsync(string key)
    {
        var b = db.Database.IsRelational()
            ? await db.PasswordResetRateBuckets
                .FromSqlInterpolated($"SELECT * FROM `PasswordResetRateBuckets` WHERE `BucketKey`={key} FOR UPDATE")
                .SingleOrDefaultAsync()
            : await db.PasswordResetRateBuckets.FindAsync(key);
        if (b is null)
        {
            b = new()
            {
                BucketKey = key,
                WindowStart = Now
            };
            db.PasswordResetRateBuckets.Add(b);
            await db.SaveChangesAsync(); // Unique creation races retry the entire transaction.
        }
        if (Now >= b.WindowStart.AddHours(1))
        {
            b.WindowStart = Now;
            b.RequestCount = b.VerifyCount = b.ResetCount = 0;
        }
        return b;
    }
    private async Task<bool> AdmitAsync(string email, string ip, string action)
    {
        var emailKey = crypto.Mac("email:" + email);
        var ipKey = crypto.Mac("ip:" + ip);
        var locked = new Dictionary<string, PasswordResetRateBucket>();
        foreach (var key in new[] { emailKey, ipKey }.Order(StringComparer.Ordinal))
        {
            locked[key] = await BucketAsync(key);
        }
        var a = locked[emailKey];
        var b = locked[ipKey];
        var allowed = action switch
        {
            "request" => a.RequestCount < 3
                && b.RequestCount < 10
                && (a.NextRequestAt is null
                || Now >= a.NextRequestAt),
            "verify" => a.VerifyCount < 15 && b.VerifyCount < 50,
            _ => a.ResetCount < 10 && b.ResetCount < 30
        };
        if (allowed)
        {
            foreach (var bucket in new[] { a, b })
            {
                if (action == "request")
                {
                    bucket.RequestCount++;
                    if (bucket == a)
                    {
                        bucket.NextRequestAt = Now.AddSeconds(60);
                    }
                }
                else if (action == "verify")
                {
                    bucket.VerifyCount++;
                }
                else
                {
                    bucket.ResetCount++;
                }
            }
        }
        return allowed;
    }
    private async Task<bool> AdmitAccountAsync(int id)
    {
        // User lock precedes account bucket in every path; email/IP keys precede User lock.
        var b = await BucketAsync(crypto.Mac("account:" + id));
        if (b.RequestCount >= 3 || b.NextRequestAt is not null && Now < b.NextRequestAt)
        {
            return false;
        }
        b.RequestCount++;
        b.NextRequestAt = Now.AddSeconds(60);
        return true;
    }
    public async Task<RequestResult> RequestAsync(string address, string ip)
    {
        Ready();
        var email = PasswordResetCrypto.Email(address);
        var nonce = Guid.NewGuid().ToString();
        var delivery = await CredentialTransaction.RunAsync<PasswordResetDelivery?>(db, async () =>
        {
            if (!await AdmitAsync(email, ip, "request"))
            {
                return null;
            }
            var user = await UserAsync(email);
            if (!Eligible(user) || !await AdmitAccountAsync(user!.Id))
            {
                return null;
            }
            var c = await db.PasswordResetChallenges.SingleOrDefaultAsync(c => c.UserId == user.Id);
            if (c is null)
            {
                c = new() { UserId = user.Id };
                db.PasswordResetChallenges.Add(c);
            }
            var otp = PasswordResetCrypto.Otp();
            c.Nonce = nonce;
            c.EmailMac = crypto.Mac("destination:" + email);
            c.CredentialVersion = jwt.CredentialVersion(user);
            c.OtpMac = crypto.Mac($"otp:{user.Id}:{nonce}:{otp}");
            c.GrantHash = null;
            c.GrantExpiresAt = null;
            c.Attempts = 0;
            c.CreatedAt = Now;
            c.ExpiresAt = Now.AddMinutes(5);
            c.ConsumedAt = c.RevokedAt = null;
            c.State = "PENDING";
            return new()
            {
                UserId = user.Id,
                Nonce = nonce,
                Destination = user.Email,
                Otp = otp
            };
        });
        if (delivery is not null && !queue.Enqueue(delivery))
        {
            await FinishDeliveryAsync(delivery, false);
        }        // Unknown, disabled, Google-only, throttled and eligible accounts have the same public response.
        return new(GenericMessage, 300, 60, nonce);
    }
    public async Task DeliverAsync(PasswordResetDelivery d, CancellationToken token = default)
    {
        var current = await CredentialTransaction.RunAsync(db, async () =>
        {
            var u = await CredentialTransaction.LockUserAsync(db, d.UserId);
            var c = await db.PasswordResetChallenges.SingleOrDefaultAsync(c => c.UserId == d.UserId);
            if (u is null || c is null || c.Nonce != d.Nonce || c.State != "PENDING")
            {
                return false;
            }
            if (!Current(u, c) || Now >= c.ExpiresAt)
            {
                Revoke(c);
                return false;
            }
            return true;
        });
        if (!current)
        {
            return;
        }
        var sent = false;
        try
        {
            Ready();
            await mail.SendAsync(d.Destination, d.Otp, token);
            sent = true;
        }
        catch { /* No retry of uncertain delivery, and no raw SMTP errors. */ }
        await FinishDeliveryAsync(d, sent);
    }
    private Task<bool> FinishDeliveryAsync(
        PasswordResetDelivery d,
        bool sent) =>
        CredentialTransaction.RunAsync(db, async () =>
    {
        var u = await CredentialTransaction.LockUserAsync(db, d.UserId);
        var c = await db.PasswordResetChallenges.SingleOrDefaultAsync(c => c.UserId == d.UserId);
        if (c is not null && c.Nonce == d.Nonce && c.State == "PENDING")
        {
            if (sent && u is not null && Current(u, c) && Now < c.ExpiresAt)
            {
                c.State = "SENT";
            }
            else
            {
                Revoke(c);
            }
        }
        return true;
    });
    public async Task<GrantResult> VerifyAsync(string address, string nonce, string otp, string ip)
    {
        Ready();
        var email = PasswordResetCrypto.Email(address);
        if (!Guid.TryParseExact(
            nonce,
            "D",
            out _)
            || otp is null
            || otp.Length != 6
            || otp.Any(c => c is < '0' or > '9'))
        {
            throw new PasswordResetFault(400);
        }
        var result = await CredentialTransaction.RunAsync<(int, GrantResult?)>(db, async () =>
        {
            if (!await AdmitAsync(email, ip, "verify"))
            {
                return (429, null);
            }
            var u = await UserAsync(email);
            if (!Eligible(u))
            {
                return (400, null);
            }
            var c = await db.PasswordResetChallenges.SingleOrDefaultAsync(c => c.UserId == u!.Id);
            if (c is null
                || c.Nonce != nonce
                || c.State != "SENT"
                || !Current(u!, c)
                || Now >= c.ExpiresAt
                || c.Attempts >= 5)
            {
                return (400, null);
            }
            if (!PasswordResetCrypto.Equal(c.OtpMac, crypto.Mac($"otp:{u!.Id}:{nonce}:{otp}")))
            {
                c.Attempts++;
                if (c.Attempts >= 5)
                {
                    Revoke(c);
                }
                return (400, null);
            }
            var grant = PasswordResetCrypto.Grant();
            c.GrantHash = PasswordResetCrypto.Hash(grant);
            c.GrantExpiresAt = Now.AddMinutes(5);
            c.OtpMac = null;
            c.State = "VERIFIED";
            return (200, new(grant, 300));
        });
        return result.Item2 ?? throw new PasswordResetFault(result.Item1);
    }
    public async Task ResetAsync(
        string address,
        string token,
        string password,
        string confirmation,
        string ip)
    {
        Ready();
        var email = PasswordResetCrypto.Email(address);
        if (token is null || !System.Text.RegularExpressions.Regex.IsMatch(token, "\\A[A-Za-z0-9_-]{43}\\z") ||
            string.IsNullOrWhiteSpace(password) || password.Length is < 8 or > 100 || password != confirmation)
        {
            throw new PasswordResetFault(400);
        }
        var status = await CredentialTransaction.RunAsync(db, async () =>
        {
            if (!await AdmitAsync(email, ip, "reset"))
            {
                return 429;
            }
            var u = await UserAsync(email);
            if (!Eligible(u))
            {
                return 400;
            }
            var c = await db.PasswordResetChallenges.SingleOrDefaultAsync(c => c.UserId == u!.Id);
            if (c is null
                || c.State != "VERIFIED"
                || !Current(u!, c)
                || c.GrantExpiresAt is null
                || Now >= c.GrantExpiresAt
                ||
                !PasswordResetCrypto.Equal(c.GrantHash, PasswordResetCrypto.Hash(token)))
            {
                return 400;
            }
            if (hasher.VerifyHashedPassword(u!, u!.PasswordHash!, password) != PasswordVerificationResult.Failed)
            {
                return 400;
            }
            u.PasswordHash = hasher.HashPassword(u, password);
            u.UpdatedAt = Now;
            c.State = "CONSUMED";
            c.ConsumedAt = Now;
            c.OtpMac = c.GrantHash = null;
            return 200;
        });
        if (status != 200)
        {
            throw new PasswordResetFault(status);
        }
    }
}
