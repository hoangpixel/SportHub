using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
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
    public void Current47CodesKeepIndependentPinned43Fingerprint()
    {
        var current = Permissions.All;
        Assert.Equal(47, current.Length); Assert.Equal(47, current.Distinct(StringComparer.Ordinal).Count());
        foreach (var code in new[] { Permissions.ViewGeneralSupport, Permissions.ManageGeneralSupport })
            Assert.Single(current, p => p == code);
        var original = current.Except([Permissions.ViewGeneralSupport, Permissions.ManageGeneralSupport, Permissions.DeleteTournaments, Permissions.ManageOpenPlayParticipants], StringComparer.Ordinal)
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
        Assert.Equal(47, await db.Permissions.CountAsync()); Assert.Equal(4, await db.Roles.CountAsync());
        Assert.Equal(expectedLinks, await db.RolePermissions.OrderBy(r => r.Id).Select(r => new { r.Id, r.RoleId, r.PermissionId }).ToArrayAsync());
        Assert.Equal(await db.RolePermissions.CountAsync(), await db.RolePermissions.Select(r => new { r.RoleId, r.PermissionId }).Distinct().CountAsync());
        Assert.Empty(await db.RolePermissions.Where(r => r.Role.Name != "ADMIN" &&
            (r.Permission.Name == Permissions.ViewGeneralSupport || r.Permission.Name == Permissions.ManageGeneralSupport ||
             r.Permission.Name == Permissions.ManageRankSeasons || r.Permission.Name == Permissions.FinalizeRankSeasons)).ToListAsync());
        Assert.Equal(Permissions.All.Order(), (await db.RolePermissions.Where(r => r.Role.Name == "ADMIN").Select(r => r.Permission.Name).ToArrayAsync()).Order());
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
        // Develop repairs ADMIN catalog grants; custom/non-ADMIN grants and user assignments remain unchanged.
        var removed = await db.Permissions.SingleAsync(p => p.Name == Permissions.ManageGeneralSupport);
        var removedId = removed.Id;
        // Model a valid historical catalog: InMemory does not enforce FK cascade for unloaded links.
        db.RolePermissions.RemoveRange(await db.RolePermissions.Where(r => r.PermissionId == removedId).ToArrayAsync());
        db.Permissions.Remove(removed); await db.SaveChangesAsync();
        Assert.Empty(await RoleSeeder.SeedAsync(db)); await PermissionSeeder.SeedAsync(db, []);
        Assert.Equal(48, await db.Permissions.CountAsync());
        var restored = await db.Permissions.SingleAsync(p => p.Name == Permissions.ManageGeneralSupport);
        Assert.Equal(links.Where(r => r.PermissionId != removedId), await db.RolePermissions.Where(r => r.PermissionId != restored.Id).OrderBy(r => r.Id).Select(r => new { r.Id, r.RoleId, r.PermissionId }).ToArrayAsync());
        Assert.Single(await db.RolePermissions.Where(r => r.PermissionId == restored.Id && r.Role.Name == "ADMIN").ToArrayAsync());
        Assert.Empty(await db.RolePermissions.Where(r => r.PermissionId == restored.Id && r.Role.Name != "ADMIN").ToArrayAsync());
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

    [Theory]
    [InlineData("Development", false)][InlineData("Production", false)]
    [InlineData("Development", true)][InlineData("Production", true)]
    public async Task StartupOrchestrationIsFailClosedInEveryEnvironmentWithoutSeeders(string environment, bool fails)
    {
        var defaults = DefaultRolePermissions.Matrix.ToDictionary(p => p.Key, p => p.Value.ToArray());
        var assignments = new[] { (User: 7, Role: 3), (User: 9, Role: 2) };
        var preserved = assignments.ToArray();
        var log = new BootstrapLog(); var events = new List<string>(); var continued = false;
        var failure = new InvalidOperationException(environment + " synthetic SQL/credential detail");
        async Task Startup()
        {
            // The production helper takes no environment switch; both host environments use this path.
            await PermissionBootstrap.RunAsync(async () =>
            {
                await using var scope = new BootstrapScope(events);
                events.Add("initialize"); await Task.Yield();
                if (fails) throw failure;
                events.Add("commit");
            }, log);
            continued = true;
        }
        if (fails)
        {
            Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(Startup));
            Assert.False(continued); Assert.Equal(new[] { "initialize", "dispose" }, events);
            Assert.Single(log.Messages); Assert.Contains("Startup stopped", log.Messages[0]);
            Assert.DoesNotContain(failure.Message, log.Messages[0]); Assert.Null(log.Exception);
        }
        else
        {
            await Startup(); Assert.True(continued); Assert.Empty(log.Messages);
            Assert.Equal(new[] { "initialize", "commit", "dispose" }, events);
        }
        Assert.Equal(preserved, assignments);
        foreach (var pair in defaults) Assert.Equal(pair.Value, DefaultRolePermissions.Matrix[pair.Key]);
    }

    [Fact]
    public async Task BootstrapLoggingFailureCannotReplaceOriginalFailureOrAllowContinuation()
    {
        var failure = new InvalidOperationException("original fixture");
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() =>
            PermissionBootstrap.RunAsync(() => throw failure, new BootstrapLog { Throw = true })));
    }

    private sealed class BootstrapScope(List<string> events) : IAsyncDisposable
    { public ValueTask DisposeAsync() { events.Add("dispose"); return ValueTask.CompletedTask; } }

    private sealed class BootstrapLog : ILogger
    {
        public readonly List<string> Messages = []; public Exception? Exception; public bool Throw;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { if (Throw) throw new InvalidOperationException("logging fixture"); Exception = exception; Messages.Add(formatter(state, exception)); }
    }

    private sealed class CountingContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        public int Saves;
        public override Task<int> SaveChangesAsync(CancellationToken token = default)
        { Saves++; return base.SaveChangesAsync(token); }
    }
}
