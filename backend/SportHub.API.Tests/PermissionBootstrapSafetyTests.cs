using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Data.Seed;
using SportHub.API.Entities;
using SportHub.API.Helpers;
using Xunit;

namespace SportHub.API.Tests;

// Existing seeders are invoked ONLY against isolated EF InMemory state, never a real database.
public sealed class PermissionBootstrapSafetyTests
{
    private static CountingContext Context() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    [Fact]
    public void Current45CodesKeepIndependentPinned43Fingerprint()
    {
        var current = Permissions.All;
        Assert.Equal(45, current.Length); Assert.Equal(45, current.Distinct(StringComparer.Ordinal).Count());
        foreach (var code in new[] { Permissions.ViewGeneralSupport, Permissions.ManageGeneralSupport })
            Assert.Single(current, p => p == code);
        var original = current.Except([Permissions.ViewGeneralSupport, Permissions.ManageGeneralSupport], StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(43, original.Length);
        // Independent literal fingerprint from approved HEAD 8e602a2, not derived from live catalog.
        Assert.Equal("E35345170D73140FA4DC39E6E843AA21BAFB582582624D5F760B5B08E762D52B",
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', original)))));
    }

    [Fact]
    public async Task FreshAndRepeatedBootstrapRegistersSupportOnceWithoutBroadeningDefaults()
    {
        using var db = Context(); var created = await RoleSeeder.SeedAsync(db);
        await PermissionSeeder.SeedAsync(db, created);
        foreach (var code in new[] { Permissions.ViewSupport, Permissions.ManageSupport, Permissions.ViewGeneralSupport, Permissions.ManageGeneralSupport })
        {
            var permission = Assert.Single(await db.Permissions.Where(p => p.Name == code).ToListAsync());
            Assert.Equal(PermissionCatalog.Definitions[code].Description, permission.Description);
        }
        var expectedLinks = await db.RolePermissions.OrderBy(r => r.Id).Select(r => new { r.Id, r.RoleId, r.PermissionId }).ToArrayAsync();
        await PermissionSeeder.SeedAsync(db, created); // Repeated original IDs also must be safe.
        Assert.Empty(await RoleSeeder.SeedAsync(db));
        await PermissionSeeder.SeedAsync(db, []);
        Assert.Equal(45, await db.Permissions.CountAsync()); Assert.Equal(4, await db.Roles.CountAsync());
        Assert.Equal(expectedLinks, await db.RolePermissions.OrderBy(r => r.Id).Select(r => new { r.Id, r.RoleId, r.PermissionId }).ToArrayAsync());
        Assert.Equal(await db.RolePermissions.CountAsync(), await db.RolePermissions.Select(r => new { r.RoleId, r.PermissionId }).Distinct().CountAsync());
        Assert.Empty(await db.RolePermissions.Where(r => r.Permission.Name == Permissions.ViewGeneralSupport ||
            r.Permission.Name == Permissions.ManageGeneralSupport || r.Permission.Name == Permissions.ManageRankSeasons ||
            r.Permission.Name == Permissions.FinalizeRankSeasons).ToListAsync());
    }

    [Theory]
    [InlineData("view_support")][InlineData("Manage_Support")]
    [InlineData("view_general_support")][InlineData("Manage_General_Support")]
    [InlineData("VIEW_general_SUPPORT")]
    public async Task PermissionDriftFailsBeforeSaveOrStagingAndPreservesLinks(string drift)
    {
        using var db = Context();
        var permission = new Permission { Name = drift, Description = "owner existing description" };
        var role = new Role { Name = "custom_operator", RolePermissions = [new RolePermission { Permission = permission }] };
        var user = new User { Username = "offline", UserRoles = [new UserRole { Role = role }] };
        db.Users.Add(user); await db.SaveChangesAsync(); db.ChangeTracker.Clear(); db.Saves = 0;
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => PermissionSeeder.SeedAsync(db, []));
        Assert.Equal("Permission catalog casing drift requires owner review.", failure.Message);
        Assert.Equal(0, db.Saves); Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(drift, (await db.Permissions.AsNoTracking().SingleAsync()).Name);
        Assert.Single(await db.RolePermissions.AsNoTracking().ToListAsync());
        Assert.Single(await db.UserRoles.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData("user")][InlineData("Owner")][InlineData("staff")][InlineData("AdMiN")]
    public async Task RoleDriftFailsBeforeAnyCanonicalRoleIsStaged(string drift)
    {
        using var db = Context(); var role = new Role { Name = drift };
        var p = new Permission { Name = "custom_permission" };
        role.RolePermissions.Add(new() { Permission = p });
        db.Users.Add(new User { Username = "offline", UserRoles = [new UserRole { Role = role }] });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear(); db.Saves = 0;
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => RoleSeeder.SeedAsync(db));
        Assert.Equal("Role catalog casing drift requires owner review.", failure.Message);
        Assert.Equal(0, db.Saves); Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(drift, (await db.Roles.AsNoTracking().SingleAsync()).Name);
        Assert.Single(await db.RolePermissions.AsNoTracking().ToListAsync());
        Assert.Single(await db.UserRoles.AsNoTracking().ToListAsync());
    }

    [Theory]
    [InlineData(true)][InlineData(false)]
    public async Task CanonicalAndVariantPairIsRejectedRatherThanDeduplicated(bool roles)
    {
        using var db = Context();
        if (roles) db.Roles.AddRange(new Role { Name = "STAFF" }, new Role { Name = "staff" });
        else db.Permissions.AddRange(new Permission { Name = Permissions.ViewGeneralSupport }, new Permission { Name = "view_general_support" });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear(); db.Saves = 0;
        if (roles) await Assert.ThrowsAsync<InvalidOperationException>(() => RoleSeeder.SeedAsync(db));
        else await Assert.ThrowsAsync<InvalidOperationException>(() => PermissionSeeder.SeedAsync(db, []));
        Assert.Equal(0, db.Saves); Assert.Empty(db.ChangeTracker.Entries());
        Assert.Equal(2, roles ? await db.Roles.CountAsync() : await db.Permissions.CountAsync());
    }

    [Fact]
    public async Task CustomRolesPermissionsAndManualGeneralGrantsSurviveSync()
    {
        using var db = Context(); await PermissionSeeder.SeedAsync(db, await RoleSeeder.SeedAsync(db));
        var staff = await db.Roles.SingleAsync(r => r.Name == "STAFF");
        var general = await db.Permissions.SingleAsync(p => p.Name == Permissions.ViewGeneralSupport);
        var custom = new Role { Name = "Staff_Support_Cohort" };
        var customPermission = new Permission { Name = "view_general_support_extension", Description = "owner custom" };
        custom.RolePermissions.Add(new() { Permission = customPermission });
        custom.RolePermissions.Add(new() { Permission = general }); db.Roles.Add(custom);
        staff.RolePermissions.Add(new() { Permission = general }); // Existing explicit grant, not a new default.
        db.Users.Add(new User { Username = "cohort", UserRoles = [new UserRole { Role = custom }] });
        await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var links = await db.RolePermissions.OrderBy(r => r.Id).Select(r => new { r.Id, r.RoleId, r.PermissionId }).ToArrayAsync();
        var userLinks = await db.UserRoles.OrderBy(r => r.Id).Select(r => new { r.Id, r.UserId, r.RoleId }).ToArrayAsync();
        // Simulate old DB missing the other new catalog code. No existing assignments should change.
        db.Permissions.Remove(await db.Permissions.SingleAsync(p => p.Name == Permissions.ManageGeneralSupport)); await db.SaveChangesAsync();
        Assert.Empty(await RoleSeeder.SeedAsync(db)); await PermissionSeeder.SeedAsync(db, []);
        Assert.Equal(46, await db.Permissions.CountAsync());
        Assert.Equal(links, await db.RolePermissions.OrderBy(r => r.Id).Select(r => new { r.Id, r.RoleId, r.PermissionId }).ToArrayAsync());
        Assert.Equal(userLinks, await db.UserRoles.OrderBy(r => r.Id).Select(r => new { r.Id, r.UserId, r.RoleId }).ToArrayAsync());
        Assert.Equal("owner custom", (await db.Permissions.SingleAsync(p => p.Id == customPermission.Id)).Description);
        Assert.Equal("Staff_Support_Cohort", (await db.Roles.SingleAsync(r => r.Id == custom.Id)).Name);
    }

    [Fact]
    public async Task GuardDoesNotFlushPendingCallerChanges()
    {
        using var db = Context(); db.Permissions.Add(new Permission { Name = "view_support" }); await db.SaveChangesAsync();
        db.ChangeTracker.Clear(); db.Saves = 0;
        var pending = new Role { Name = "pending_custom_role" }; db.Add(pending);
        await Assert.ThrowsAsync<InvalidOperationException>(() => PermissionSeeder.SeedAsync(db, []));
        Assert.Equal(0, db.Saves); Assert.Equal(EntityState.Added, db.Entry(pending).State);
        Assert.Empty(await db.Roles.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task RejectedBootstrapWithExistingRolesLeavesPersistedStateUntouched()
    {
        using var db = Context(); await RoleSeeder.SeedAsync(db);
        db.Permissions.Add(new Permission { Name = "view_general_support" }); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var roles = await db.Roles.OrderBy(r => r.Id).Select(r => new { r.Id, r.Name }).ToArrayAsync();
        db.Saves = 0; var created = await RoleSeeder.SeedAsync(db);
        Assert.Empty(created);
        await Assert.ThrowsAsync<InvalidOperationException>(() => PermissionSeeder.SeedAsync(db, created));
        Assert.Equal(roles, await db.Roles.AsNoTracking().OrderBy(r => r.Id).Select(r => new { r.Id, r.Name }).ToArrayAsync());
        Assert.Single(await db.Permissions.AsNoTracking().ToListAsync()); Assert.Empty(await db.RolePermissions.AsNoTracking().ToListAsync());
        Assert.Empty(db.ChangeTracker.Entries());
    }

    [Fact]
    public async Task SeparateSeedersDoNotPromiseAtomicityWithoutCallerTransaction()
    {
        using var db = Context(); db.Permissions.Add(new Permission { Name = "view_support" }); await db.SaveChangesAsync(); db.ChangeTracker.Clear();
        var created = await RoleSeeder.SeedAsync(db); Assert.Equal(4, created.Count);
        db.Saves = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => PermissionSeeder.SeedAsync(db, created));
        Assert.Equal(0, db.Saves); Assert.Equal(4, await db.Roles.CountAsync());
        Assert.Single(await db.Permissions.ToListAsync()); Assert.Empty(await db.RolePermissions.ToListAsync());
        // This is intentional boundary evidence: InMemory cannot prove relational rollback.
        // Production callers must wrap BOTH seeders in their existing shared transaction.
    }

    private sealed class CountingContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        public int Saves;
        public override Task<int> SaveChangesAsync(CancellationToken token = default)
        { Saves++; return base.SaveChangesAsync(token); }
    }
}
