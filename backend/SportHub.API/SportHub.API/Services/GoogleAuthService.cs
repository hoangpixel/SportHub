using System.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySql.Data.MySqlClient;
using SportHub.API.Data;
using SportHub.API.DTOs.Auth;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public sealed class GoogleAuthService(AppDbContext db, IGoogleTokenVerifier verifier,
    IUserRepository users, IRoleRepository roles, IPasswordHasher<User> passwords, JwtHelper jwt)
{
    public async Task<LoginResponse> LoginAsync(GoogleLoginRequest request, CancellationToken token = default)
    {
        RequestValidation.Validate(request);
        var identity = await verifier.VerifyAsync(request.IdToken, token);
        return await WriteAsync(async () =>
        {
            var provider = await db.UserAuthProviders
                .AsNoTracking()
                .SingleOrDefaultAsync(
                p => p.Provider == UserAuthProvider.Google && p.ProviderSubject == identity.Subject, token);
            User user;
            if (provider is not null)
            {
                user = await LockedUserAsync(provider.UserId, token);
                // Identity association and existing profile/roles/rank are never rewritten.
                if (!user.AuthProviders.Any(p => p.Provider == UserAuthProvider.Google
                    && p.ProviderSubject == identity.Subject))
                {
                    throw IdentityConflict();
                }
            }
            else
            {
                if (await users.ExistsByEmailAsync(identity.Email))
                {
                    throw new GoogleAuthException(
                        409,
                        "GOOGLE_EMAIL_CONFLICT",
                        "Email đã có tài khoản SportHub. Hãy đăng nhập tài khoản hiện có rồi liên kết Google trong hồ sơ.");
                }
                var role = await roles.GetByNameAsync("USER") ?? throw new GoogleAuthException(503,
                    "GOOGLE_AUTH_UNAVAILABLE", "Chưa thể tạo tài khoản Google. Vui lòng liên hệ quản trị viên.");
                await RankInitializationService.AcquireEligibilityBarrierAsync(db, token);
                var now = DateTime.UtcNow;
                user = new User
                {
                    Username = "google" + Guid.NewGuid().ToString("N"),
                    Email = identity.Email,
                    PasswordHash = null,
                    Status = UserStatus.Active,
                    CreatedAt = now,
                    Profile = new UserProfile
                    {
                        FullName = Limit(identity.Name, 100),
                        AvatarUrl = GooglePicture(identity.Picture),
                        CreatedAt = now
                    }
                };
                user.UserRoles.Add(new UserRole
                {
                    User = user,
                    Role = role,
                    CreatedAt = now
                });
                user.AuthProviders.Add(new UserAuthProvider
                {
                    User = user,
                    ProviderSubject = identity.Subject,
                    CreatedAt = now
                });
                await users.AddAsync(user);
                await db.SaveChangesAsync(token); // One graph/transaction: user + profile + USER + identity.
                await new RankInitializationService(db, TimeProvider.System).InitializeLockedAsync(
                    [user.Id],
                    null,
                    token);
            }
            RequireActive(user);
            return jwt.CreateLoginResponse(user);
        }, token);
    }

    public async Task LinkAsync(int actor, GoogleLinkRequest request, CancellationToken token = default)
    {
        RequestValidation.Validate(request);
        // Reauthenticate before provider work, then again under the user lock after verification.
        var existing = actor > 0 ? await users.GetByIdAsync(actor) : null;
        RequireActive(existing);
        RequirePassword(existing!, request.CurrentPassword);
        var identity = await verifier.VerifyAsync(request.IdToken, token);
        await WriteAsync(async () =>
        {
            var user = await LockedUserAsync(actor, token);
            RequireActive(user);
            RequirePassword(user, request.CurrentPassword);
            var provider = await db.UserAuthProviders
                .AsNoTracking()
                .SingleOrDefaultAsync(
                p => p.Provider == UserAuthProvider.Google && p.ProviderSubject == identity.Subject, token);
            if (provider is not null)
            {
                if (provider.UserId != actor)
                {
                    throw IdentityConflict();
                }
                return true; // Exact same link is idempotent; password/account still rechecked.
            }
            if (user.AuthProviders.Any(p => p.Provider == UserAuthProvider.Google))
            {
                throw IdentityConflict();
            }
            db.UserAuthProviders.Add(new UserAuthProvider
            {
                User = user,
                ProviderSubject = identity.Subject
            });
            await db.SaveChangesAsync(token);
            return true;
        }, token);
    }

    private async Task<User> LockedUserAsync(int id, CancellationToken token)
    {
        if (db.Database.IsRelational())
        {
            await db.Users.FromSqlInterpolated($"SELECT * FROM `Users` WHERE `Id`={id} FOR UPDATE").LoadAsync(token);
        }
        return await users.GetByIdAsync(id) ?? throw new GoogleAuthException(
            401,
            "ACCOUNT_UNAVAILABLE",
            "Tài khoản hiện không hoạt động.");
    }

    private async Task<T> WriteAsync<T>(Func<Task<T>> operation, CancellationToken token)
    {
        if (db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
        {
            throw new InvalidOperationException("Google authentication requires a clean unit of work.");
        }
        db.ChangeTracker.Clear();
        // InMemory is used only by offline tests. Runtime DI is MySQL and always transactional.
        await using IDbContextTransaction? transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token) : null;
        try
        {
            var result = await operation();
            if (transaction is not null)
            {
                await transaction.CommitAsync(token);
            }
            return result;
        }
        catch (DbUpdateException ex) when (ex.InnerException is MySqlException { Number: 1062 })
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            throw IdentityConflict(); // DB unique constraints arbitrate concurrent link/create; never auto-merge/retry.
        }
        finally
        {
            db.ChangeTracker.Clear();
        } // Dispose rolls back other failures, including partial saves.
    }

    private static void RequireActive(User? user)
    {
        if (user is null || user.Status != UserStatus.Active)
        {
            throw new GoogleAuthException(401, "ACCOUNT_UNAVAILABLE", "Tài khoản hiện không hoạt động.");
        }
    }

    private void RequirePassword(User user, string password)
    {
        if (string.IsNullOrEmpty(user.PasswordHash)
            || passwords.VerifyHashedPassword(
            user,
            user.PasswordHash,
            password) == PasswordVerificationResult.Failed)
        {
            throw new GoogleAuthException(
                403,
                "GOOGLE_LINK_PASSWORD_INVALID",
                "Mật khẩu SportHub xác nhận không đúng hoặc tài khoản chưa có mật khẩu.");
        }
    }

    private static GoogleAuthException IdentityConflict() => new(409, "GOOGLE_IDENTITY_CONFLICT",
        "Google hoặc tài khoản SportHub đã có liên kết khác. Không thể thay thế hay gộp tài khoản.");
    private static string? Limit(
        string? value,
        int length) =>
        value is null ? null : value[..Math.Min(value.Length, length)];
    private static string? GooglePicture(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)
            || value.Length > 255
            || !Uri.TryCreate(
            value,
            UriKind.Absolute,
            out var uri))
        {
            return null;
        }
        var host = uri.Host;
        var googleHost = new[]
        {
            "googleusercontent.com",
            "ggpht.com"
        }.Any(h => host.Equals(h, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
        return uri.Scheme == "https"
            && googleHost
            && uri.IsDefaultPort
            && uri.UserInfo.Length == 0
            && uri.Fragment.Length == 0 ? value : null;
    }
}
