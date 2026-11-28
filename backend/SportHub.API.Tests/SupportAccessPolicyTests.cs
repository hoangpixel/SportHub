using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

// No host/configuration/network. Every policy evaluation uses current InMemory persisted state.
public sealed class SupportAccessPolicyTests : SupportPolicyFixture
{
    [Theory]
    [InlineData("ADMIN", UserStatus.Active, true, true)]
    [InlineData("ADMIN", UserStatus.Inactive, false, false)]
    [InlineData("ADMIN", UserStatus.Banned, false, false)]
    [InlineData("STAFF", UserStatus.Active, false, true)]
    [InlineData("STAFF", UserStatus.Inactive, false, false)]
    [InlineData("OWNER", UserStatus.Active, false, true)]
    [InlineData("USER", UserStatus.Active, false, false)]
    public async Task CurrentAccountHelpers(string role, UserStatus status, bool admin, bool op)
    {
        await Actor([role], [], status);
        Assert.True(await Policy.HasRoleAsync(1, role));
        Assert.Equal(admin, await Policy.IsAdminAsync(1)); Assert.Equal(op, await Policy.IsOperatorAsync(1));
        Assert.Equal(admin, await Policy.HasPermissionAsync(1, "UNASSIGNED"));
        Assert.False(await Policy.IsOperatorAsync(999));
    }
    [Theory]
    [InlineData("STAFF", "VIEW_GENERAL_SUPPORT", true, false)]
    [InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", true, true)]
    [InlineData("STAFF", "VIEW_SUPPORT", false, false)]
    [InlineData("STAFF", "MANAGE_SUPPORT", false, false)]
    [InlineData("STAFF", "", false, false)]
    [InlineData("OWNER", "VIEW_GENERAL_SUPPORT", false, false)]
    [InlineData("OWNER", "MANAGE_GENERAL_SUPPORT", false, false)]
    [InlineData("OWNER,STAFF", "VIEW_GENERAL_SUPPORT", true, false)]
    [InlineData("OWNER,STAFF", "MANAGE_GENERAL_SUPPORT", true, true)]
    [InlineData("OWNER,STAFF", "MANAGE_SUPPORT", false, false)]
    public async Task GeneralRequiresExplicitStaffCapabilityWithoutAssignmentOrGrant(string roles, string permission, bool view, bool reply)
    {
        await Actor(roles.Split(','), permission.Length == 0 ? [] : [permission]);
        await Conversation(10, assignee: 88);
        Assert.Equal(view, await Policy.CanViewGeneralAsync(1)); Assert.Equal(reply, await Policy.CanReplyGeneralAsync(1));
        await Access(10, view, reply, false);
        Assert.Empty(Db.Set<SupportContactGrant>());
    }
    [Fact]
    public async Task ActiveAdminIsGlobalWithoutPermissionsGrantsOrOwnershipAndInactiveDenies()
    {
        await Actor(["ADMIN"]); await Conversation(10); await Conversation(11, venue: 7); await Conversation(12, tournament: 8);
        foreach (var id in new[] { 10, 11, 12 }) await Access(id, true, true, true);
        Assert.True(await Policy.CanContactCustomerAsync(1, 100)); Assert.Equal(0, Ownership.Reads);
        await ChangeActor(u => u.Status = UserStatus.Inactive);
        foreach (var id in new[] { 10, 11, 12 }) await Access(id, false, false, false);
        Assert.False(await Policy.CanContactCustomerAsync(1, 100));
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Policy.RequireOperatorAsync(1));
    }
    [Theory]
    [InlineData(UserStatus.Active, true)] [InlineData(UserStatus.Inactive, false)] [InlineData(UserStatus.Banned, false)]
    public async Task CustomerOwnershipIsSeparateFromOperatorAuthorization(UserStatus status, bool expected)
    {
        await Conversation(10); await Conversation(11, customer: 101, venue: 7);
        var user = await Db.Users.FindAsync(100); user!.Status = status; await Save();
        Assert.Equal(expected, await Policy.CanViewConversationAsync(100, 10));
        Assert.False(await Policy.CanViewConversationAsync(100, 11));
        Assert.False(await Policy.CanReplyConversationAsync(100, 10));
        Assert.False(await Policy.CanManageConversationAsync(100, 10));
    }
    [Theory]
    [InlineData("VIEW_SUPPORT", true, false)] [InlineData("MANAGE_SUPPORT", true, true)]
    [InlineData("VIEW_GENERAL_SUPPORT", false, false)] [InlineData("MANAGE_GENERAL_SUPPORT", false, false)]
    [InlineData("", false, false)]
    public async Task ScopedViewAndReplyAreSeparateAndStaffDoesNotGainManagement(string permission, bool view, bool reply)
    {
        await Actor(["STAFF"], permission.Length == 0 ? [] : [permission]);
        await Conversation(10, venue: 7); await Grant(100, venue: 7);
        await Access(10, view, reply, false);
    }
    [Theory]
    [InlineData(101, 7, null, 7, null)] // wrong customer
    [InlineData(100, 8, null, 7, null)] // wrong venue
    [InlineData(100, null, 9, null, 8)] // wrong tournament
    [InlineData(100, 7, null, null, 8)] // venue cannot grant tournament
    [InlineData(100, null, 8, 7, null)] // tournament cannot grant venue
    [InlineData(100, null, null, 7, null)] // generic cannot grant scoped
    public async Task GrantMustMatchWholeCustomerAndScopeTuple(int customer, int? venue, int? tournament, int? conversationVenue, int? conversationTournament)
    {
        await Actor(["STAFF"], [Permissions.ManageSupport]);
        await Conversation(10, venue: conversationVenue, tournament: conversationTournament);
        await Grant(customer, venue, tournament); await Access(10, false, false, false);
    }
    [Fact]
    public async Task GrantForDifferentOperatorOrMissingGrantNeverAuthorizesAssignee()
    {
        await Actor(["STAFF"], [Permissions.ManageSupport]); await Conversation(10, venue: 7, assignee: 1);
        await Access(10, false, false, false);
        await Grant(100, venue: 7, op: 2); await Access(10, false, false, false);
    }
    [Theory]
    [InlineData("OWNER", "MANAGE_SUPPORT", true, true, true)]
    [InlineData("OWNER", "VIEW_SUPPORT", true, true, false)]
    [InlineData("OWNER", "MANAGE_SUPPORT", false, true, false)]
    [InlineData("OWNER", "MANAGE_SUPPORT", true, false, false)]
    [InlineData("OWNER", "", true, true, false)]
    [InlineData("OWNER,STAFF", "MANAGE_SUPPORT", false, true, false)]
    public async Task OwnerRequiresPermissionGrantAndCurrentOwnership(string roles, string permission, bool owns, bool grant, bool manage)
    {
        await Actor(roles.Split(','), permission.Length == 0 ? [] : [permission]);
        await Conversation(10, venue: 7); Ownership.Venues[7] = new(7, owns ? 1 : 99);
        if (grant) await Grant(100, venue: 7);
        var view = permission.Length > 0 && grant && owns;
        await Access(10, view, view && permission == Permissions.ManageSupport, manage);
    }
    [Theory]
    [InlineData(1, 99, true)] [InlineData(99, 1, true)] [InlineData(99, 99, false)]
    [InlineData(99, null, false)] [InlineData(1, null, true)]
    public async Task TournamentCreatorOrAssociatedVenueOwnerWithGrant(int creator, int? venueOwner, bool allowed)
    {
        await Actor(["OWNER", "STAFF"], [Permissions.ManageSupport]); await Conversation(10, tournament: 8);
        Ownership.Tournaments[8] = new(8, creator, venueOwner.HasValue ? 7 : null, venueOwner);
        await Grant(100, tournament: 8); await Access(10, allowed, allowed, allowed);
    }
    [Fact]
    public async Task MissingResourceOrMismatchedReaderIdentityFailsClosed()
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]); await Conversation(10, venue: 7); await Grant(100, venue: 7);
        await Access(10, false, false, false); Ownership.Venues[7] = new(8, 1);
        await Access(10, false, false, false);
    }
    [Theory]
    [InlineData("ADMIN", "", false, false, true)]
    [InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", false, false, true)]
    [InlineData("STAFF", "VIEW_GENERAL_SUPPORT", false, false, false)]
    [InlineData("STAFF", "VIEW_SUPPORT", true, false, true)]
    [InlineData("STAFF", "VIEW_SUPPORT", false, false, false)]
    [InlineData("OWNER", "MANAGE_SUPPORT", true, false, false)]
    [InlineData("OWNER", "MANAGE_SUPPORT", true, true, true)]
    public async Task ContactCapabilityMatchesReference(string role, string permission, bool grant, bool scoped, bool expected)
    {
        await Actor([role], permission.Length == 0 ? [] : [permission]);
        if (grant) await Grant(100, venue: scoped ? 7 : null);
        Ownership.Venues[7] = new(7, 1);
        Assert.Equal(expected, await Policy.CanContactCustomerAsync(1, 100));
        if (expected) await Policy.RequireContactAsync(1, 100);
        else await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Policy.RequireContactAsync(1, 100));
    }
    [Fact]
    public async Task BareGrantContactStillRequiresOperatorPermissionAtRequireContactBoundary()
    {
        await Actor(["STAFF"]); await Grant(100);
        Assert.True(await Policy.CanContactCustomerAsync(1, 100)); // J2EE contact()
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Policy.RequireContactAsync(1, 100));
    }
    [Fact]
    public async Task OwnerContactRequiresCurrentTournamentOwnership()
    {
        await Actor(["OWNER", "STAFF"], [Permissions.ManageSupport]); await Grant(100, tournament: 9);
        Ownership.Tournaments[9] = new(9, 99, 7, 1);
        Assert.True(await Policy.CanContactCustomerAsync(1, 100)); await Policy.RequireContactAsync(1, 100);
        Ownership.Tournaments[9] = new(9, 99, 7, 99);
        Assert.False(await Policy.CanContactCustomerAsync(1, 100));
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Policy.RequireContactAsync(1, 100));
    }
    [Fact]
    public async Task GeneralManagementCapabilityDoesNotBypassScopedGrantOwnershipForMultiRoleActor()
    {
        await Actor(["OWNER", "STAFF"], [Permissions.ManageSupport, Permissions.ManageGeneralSupport]);
        await Conversation(10, venue: 7); await Grant(100, venue: 7);
        Ownership.Venues[7] = new(7, 99);
        Assert.True(await Policy.CanContactCustomerAsync(1, 100)); // contact() GENERAL path is separate from final-scope authorization.
        await Access(10, false, false, false);
    }
    [Fact]
    public async Task InactiveStaffAndMissingConversationCannotGainAnyConversationCapability()
    {
        await Actor(["STAFF"], [Permissions.ManageSupport, Permissions.ManageGeneralSupport], UserStatus.Inactive);
        await Conversation(10); await Conversation(11, venue: 7); await Grant(100, venue: 7);
        await Access(10, false, false, false); await Access(11, false, false, false); await Access(999, false, false, false);
        Assert.False(await Policy.CanContactCustomerAsync(1, 100));
    }
    [Fact]
    public async Task RepeatedEvaluationsObservePermissionStatusRoleAndGrantRevocationDespiteTrackedUser()
    {
        await Actor(["STAFF"], [Permissions.ManageSupport]); await Conversation(10, venue: 7); await Grant(100, venue: 7);
        await Access(10, true, true, false);
        // Independent context commits changes while original context deliberately retains its identity map.
        await Db.Users.Include(u => u.UserRoles).ThenInclude(r => r.Role).ThenInclude(r => r.RolePermissions).ThenInclude(p => p.Permission).LoadAsync();
        using (var writer = new AppDbContext(Options)) { writer.RolePermissions.RemoveRange(writer.RolePermissions); await writer.SaveChangesAsync(); }
        await Access(10, false, false, false);
        using (var writer = new AppDbContext(Options)) { var u = await writer.Users.FindAsync(1); u!.Status = UserStatus.Inactive; await writer.SaveChangesAsync(); }
        Assert.False(await Policy.IsOperatorAsync(1));
        using (var writer = new AppDbContext(Options)) { writer.UserRoles.RemoveRange(writer.UserRoles.Where(r => r.UserId == 1)); await writer.SaveChangesAsync(); }
        Assert.False(await Policy.HasRoleAsync(1, "STAFF"));
    }
}

public abstract class SupportPolicyFixture : IDisposable
{
    protected readonly DbContextOptions<AppDbContext> Options = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
    protected readonly AppDbContext Db;
    protected readonly FakeSupportOwnership Ownership = new();
    protected readonly SupportAccessPolicy Policy;
    protected SupportPolicyFixture(bool queryOwnership = false)
    {
        Db = queryOwnership ? new SupportVisibilityContext(Options) : new(Options); Policy = new(Db, Ownership);
        var role = new Role { Name = "USER" };
        foreach (var id in new[] { 100, 101 }) Db.Users.Add(new User { Id = id, Username = "customer" + id, Email = $"customer{id}@example.invalid",
            UserRoles = [new UserRole { Role = role }] });
        Db.SaveChanges(); Db.ChangeTracker.Clear();
    }
    protected async Task Actor(string[] roles, string[]? permissions = null, UserStatus status = UserStatus.Active)
    {
        var u = new User { Id = 1, Username = "operator", Email = "operator@example.invalid", Status = status };
        foreach (var role in roles) u.UserRoles.Add(new() { Role = await Db.Roles.SingleOrDefaultAsync(r => r.Name == role) ?? new Role { Name = role } });
        var capability = new Role { Name = "CAPABILITY_FIXTURE" };
        foreach (var code in permissions ?? []) capability.RolePermissions.Add(new() { Permission = new Permission { Name = code } });
        u.UserRoles.Add(new() { Role = capability }); Db.Users.Add(u); await Save();
    }
    protected async Task Conversation(int id, int customer = 100, int? venue = null, int? tournament = null, int? assignee = null)
    { Db.Conversations.Add(new() { Id = id, CustomerId = customer, VenueId = venue, TournamentId = tournament, AssignedStaffId = assignee }); await Save(); }
    protected async Task Grant(int customer, int? venue = null, int? tournament = null, int op = 1)
    { Db.Set<SupportContactGrant>().Add(new() { OperatorId = op, CustomerId = customer, VenueId = venue, TournamentId = tournament, GrantedByUserId = 1, Reason = "offline fixture" }); await Save(); }
    protected async Task ChangeActor(Action<User> change)
    { var u = await Db.Users.FindAsync(1); change(u!); await Save(); }
    protected async Task Save() { await Db.SaveChangesAsync(); Db.ChangeTracker.Clear(); }
    protected async Task Access(int id, bool view, bool reply, bool manage)
    { Assert.Equal(view, await Policy.CanViewConversationAsync(1, id)); Assert.Equal(reply, await Policy.CanReplyConversationAsync(1, id)); Assert.Equal(manage, await Policy.CanManageConversationAsync(1, id)); }
    public void Dispose() => Db.Dispose();
}
public sealed class FakeSupportOwnership : ISupportResourceOwnershipReader
{
    public readonly Dictionary<int, SupportVenueOwnership> Venues = [];
    public readonly Dictionary<int, SupportTournamentOwnership> Tournaments = [];
    public int Reads;
    public Task<SupportVenueOwnership?> ReadVenueAsync(int id, CancellationToken token = default)
    { token.ThrowIfCancellationRequested(); Reads++; return Task.FromResult(Venues.GetValueOrDefault(id)); }
    public Task<SupportTournamentOwnership?> ReadTournamentAsync(int id, CancellationToken token = default)
    { token.ThrowIfCancellationRequested(); Reads++; return Task.FromResult(Tournaments.GetValueOrDefault(id)); }
}
