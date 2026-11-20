using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Data.Seed;

// Builders for separately guarded sandbox commands. Never called by normal startup.
public static class DevelopmentSeeder
{
    public sealed record DemoAccount(string Username, string Email, string FullName, string Role = "USER");
    public static IReadOnlyList<DemoAccount> Accounts => Names.Select((name, index) =>
        new DemoAccount($"user{index + 1:00}", $"user{index + 1:00}@example.com", name)).ToArray();
    private static readonly string[] Names =
    [
        "Nguyễn Minh Anh", "Trần Quốc Bảo", "Lê Hoàng Dũng", "Phạm Ngọc Hà",
        "Hoàng Gia Huy", "Vũ Thu Hương", "Đặng Tuấn Kiệt", "Bùi Khánh Linh",
        "Đỗ Hải Long", "Hồ Quang Minh", "Ngô Bảo Ngọc", "Dương Thanh Phong",
        "Lý Phương Thảo", "Đinh Anh Thư", "Mai Đức Toàn", "Trịnh Bích Trâm",
        "Phan Minh Tú", "Cao Thanh Vân", "Võ Nhật Vy", "Tạ Hải Yến"
    ];

    public static IReadOnlyList<DemoAccount> AllAccounts => Accounts.Concat(new[]
    {
        new DemoAccount("admin01", "admin01@example.com", "Quản trị demo", "ADMIN"),
        new DemoAccount("owner01", "owner01@example.com", "Chủ sân demo", "OWNER"),
        new DemoAccount("staff01", "staff01@example.com", "Nhân viên demo", "STAFF")
    }).ToArray();

    // Pure builder: existing identities reserved, never edited. Used by offline tests too.
    public static IReadOnlyList<User> BuildMissingUsers(IReadOnlyCollection<User> existing,
        int userRoleId, Func<string, string?> passwordFor, IPasswordHasher<User> hasher, DateTime now)
        => BuildMissing(existing, Accounts, new Dictionary<string,int> { ["USER"] = userRoleId }, passwordFor, hasher, now, 12);

    // Accounts-only command validates Development/target/explicit privileged approval before calling.
    // Legacy season command still uses the 20-USER builder and its original password rules.
    public static IReadOnlyList<User> BuildMissingDemoAccounts(IReadOnlyCollection<User> existing,
        IReadOnlyDictionary<string,int> roleIds, Func<string,string?> passwordFor, IPasswordHasher<User> hasher, DateTime now)
        => BuildMissing(existing, AllAccounts, roleIds, passwordFor, hasher, now, 8);

    private static IReadOnlyList<User> BuildMissing(IReadOnlyCollection<User> existing,
        IReadOnlyList<DemoAccount> accounts, IReadOnlyDictionary<string,int> roleIds,
        Func<string,string?> passwordFor, IPasswordHasher<User> hasher, DateTime now, int minimumLength)
    {
        if (now.Kind != DateTimeKind.Utc || accounts.Any(a => !roleIds.TryGetValue(a.Role, out var id) || id <= 0))
            throw new ArgumentException("Valid roles and UTC time required.");
        var created = new List<User>();
        foreach (var account in accounts)
        {
            var matches = existing.Where(u => string.Equals(u.Username, account.Username, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length > 1) throw new InvalidOperationException("Ambiguous existing demo identity.");
            if (matches.Length == 1) continue;
            if (existing.Any(u => string.Equals(u.Email, account.Email, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Reserved demo email is already used by another account.");
            var password = passwordFor(account.Username);
            if (string.IsNullOrWhiteSpace(password) || password.Length < minimumLength || password.Length > 256)
                throw new InvalidOperationException("Each missing demo account needs a valid configured development password.");
            var user = new User
            {
                Username = account.Username, Email = account.Email, Status = UserStatus.Active, CreatedAt = now,
                Profile = new UserProfile { FullName = account.FullName, CreatedAt = now },
                UserRoles = [new UserRole { RoleId = roleIds[account.Role], CreatedAt = now }]
            };
            user.PasswordHash = hasher.HashPassword(user, password);
            created.Add(user);
        }
        return created;
    }

    internal static async Task<IReadOnlyList<User>> SeedAsync(AppDbContext context,
        IConfiguration configuration, IPasswordHasher<User> hasher, DemoSeedJournal journal, CancellationToken token)
    {
        var names = Accounts.Select(a => a.Username).ToArray();
        var emails = Accounts.Select(a => a.Email).ToArray();
        var existing = await context.Users.Include(u => u.Profile).Include(u => u.UserRoles)
            .Where(u => names.Contains(u.Username) || emails.Contains(u.Email)).ToListAsync(token);
        var role = await context.Roles.SingleAsync(r => r.Name == "USER", token);
        var created = BuildMissingUsers(existing, role.Id, name => configuration[$"DemoSeed2026:Passwords:{name}"],
            hasher, DateTime.UtcNow);
        await using var transaction = await context.Database.BeginTransactionAsync(token);
        context.Users.AddRange(created);
        await context.SaveChangesAsync(token);
        foreach (var user in created)
        {
            journal.Records.Add(new("Users", user.Id, true));
            journal.Records.Add(new("UserProfiles", user.Profile!.Id, true));
            journal.Records.Add(new("UserRoles", user.UserRoles.Single().Id, true));
        }
        // Exact generated IDs persisted BEFORE commit. Interrupted commits are never auto-replayed.
        journal.Save();
        await transaction.CommitAsync(token);
        context.ChangeTracker.Clear();
        return await context.Users.AsNoTracking().Where(u => names.Contains(u.Username)).OrderBy(u => u.Username).ToListAsync(token);
    }
}
