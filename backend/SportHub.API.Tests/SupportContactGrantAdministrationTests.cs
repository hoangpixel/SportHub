using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MySql.Data.MySqlClient;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.DTOs.Support;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

// Real InMemory policy queries, stage-only store and recording transaction doubles.
// This is NOT relational unique/FK/locking/rollback or HTTP/JWT acceptance.
public sealed class SupportContactGrantAdministrationTests : SupportPolicyFixture
{
    private readonly HttpContextAccessor http = new() { HttpContext = new DefaultHttpContext() };
    private static readonly DateTime Now = new(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc);
    private static SupportContactGrantRequest Request(int op = 2, int customer = 100, int? venue = null, int? tournament = null, string? reason = "  approved reason  ") =>
        new() { OperatorId = op, CustomerUserId = customer, VenueId = venue, TournamentId = tournament, Reason = reason! };
    private void Login(int id = 1) => http.HttpContext!.User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "offline"));
    private async Task Setup(string[]? actorRoles = null, string[]? permissions = null, UserStatus actorStatus = UserStatus.Active)
    { await Actor(actorRoles ?? ["ADMIN"], permissions, actorStatus); Login(); }
    private async Task Target(string[]? roles = null, UserStatus status = UserStatus.Active, int id = 2)
    {
        var u = new User { Id = id, Username = "operator" + id, Email = $"target{id}@example.invalid", Status = status };
        foreach (var role in roles ?? ["STAFF"])
            u.UserRoles.Add(new() { Role = await Db.Roles.SingleOrDefaultAsync(r => r.Name == role) ?? new Role { Name = role } });
        Db.Users.Add(u); await Save();
    }
    private Harness CreateHarness() => new(Db, Policy, Ownership, http);
    private async Task<SupportContactGrant[]> Grants() => await Db.Set<SupportContactGrant>().AsNoTracking().OrderBy(g => g.Id).ToArrayAsync();
    private async Task<string> Business()
    {
        var rows = await Db.Conversations.AsNoTracking().OrderBy(c => c.Id).Select(c => new { c.Id, c.CustomerId, c.Status, c.Version,
            c.AssignedStaffId, c.AssignedAt, c.ResolvedAt, c.ClosedAt, c.UpdatedAt, c.LastMessageAt, c.Subject, c.VenueId, c.TournamentId, c.InitiatedByUserId, c.CreatedAt }).ToListAsync();
        var roles = await Db.UserRoles.OrderBy(r => r.UserId).ThenBy(r => r.RoleId).Select(r => new { r.UserId, r.RoleId }).ToListAsync();
        var permissions = await Db.RolePermissions.OrderBy(p => p.RoleId).ThenBy(p => p.PermissionId).Select(p => new { p.RoleId, p.PermissionId }).ToListAsync();
        return JsonSerializer.Serialize(new { rows, roles, permissions, Messages = await Db.Messages.CountAsync(), Events = await Db.Set<SupportConversationEvent>().CountAsync(),
            PermissionCount = await Db.Permissions.CountAsync() });
    }
    private async Task SeedConversation()
    {
        Db.Conversations.Add(new() { Id = 10, CustomerId = 100, AssignedStaffId = 2, VenueId = 7, Subject = "Existing",
            Version = 19, Status = ConversationStatus.Resolved, CreatedAt = Now.AddDays(-2), AssignedAt = Now.AddDays(-1),
            ResolvedAt = Now, UpdatedAt = Now, LastMessageAt = Now }); await Save();
    }

    [Theory][InlineData("STAFF")][InlineData("ADMIN")]
    public async Task ActiveOperatorWithoutSupportPermissionReceivesGenericGrant(string role)
    {
        await Setup(); await Target([role]); await SeedConversation(); var before = await Business(); using var h = CreateHarness();
        var id = await h.Service.CreateAsync(Request()); var row = Assert.Single(await Grants());
        Assert.True(id > 0); Assert.Equal(id, row.Id); Assert.Equal(2, row.OperatorId); Assert.Equal(100, row.CustomerId);
        Assert.Equal(1, row.GrantedByUserId); Assert.Equal("approved reason", row.Reason); Assert.Equal(Now, row.CreatedAt); Assert.Equal(DateTimeKind.Utc, row.CreatedAt.Kind);
        Assert.Null(row.VenueId); Assert.Null(row.TournamentId); Assert.Equal(before, await Business());
        if (role == "STAFF") Assert.False(await Policy.HasPermissionAsync(2, Permissions.ManageSupport)); // ADMIN bypass is not a permission-row side effect.
        Assert.Equal(1, h.Stage.Saves); Assert.Equal(1, h.PersistCalls); Assert.Equal(new[] { "BEGIN:ReadCommitted", "SAVE", "COMMIT", "DISPOSE" }, h.Connection.Log);
        Assert.Empty(h.Connection.Commands); Assert.Single(h.Store.Added);
    }
    [Theory][InlineData("MISSING")][InlineData("ANONYMOUS")][InlineData("BAD_ID")][InlineData("DUPLICATE_ID")][InlineData("INACTIVE")]
    public async Task MissingInvalidOrInactiveActorCannotCreateOrRevoke(string kind)
    {
        if (kind != "MISSING") await Setup(actorStatus: kind == "INACTIVE" ? UserStatus.Inactive : UserStatus.Active); else Login();
        await Target();
        if (kind == "ANONYMOUS") http.HttpContext!.User = new(new ClaimsIdentity());
        if (kind == "BAD_ID") http.HttpContext!.User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "bad")], "offline"));
        if (kind == "DUPLICATE_ID") ((ClaimsIdentity)http.HttpContext!.User.Identity!).AddClaim(new Claim(ClaimTypes.NameIdentifier, "1"));
        using var h = CreateHarness();
        var create = await Record.ExceptionAsync(() => h.Service.CreateAsync(Request())); var revoke = await Record.ExceptionAsync(() => h.Service.RevokeAsync(1));
        if (kind is "MISSING" or "INACTIVE") { Assert.IsType<SupportAccessDeniedException>(create); Assert.IsType<SupportAccessDeniedException>(revoke); }
        else { Assert.IsType<SupportAuthenticationRequiredException>(create); Assert.IsType<SupportAuthenticationRequiredException>(revoke); }
        Assert.Empty(await Grants()); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData("STAFF", "MANAGE_SUPPORT")][InlineData("STAFF", "MANAGE_GENERAL_SUPPORT")]
    [InlineData("OWNER", "MANAGE_SUPPORT")][InlineData("OWNER,STAFF", "MANAGE_GENERAL_SUPPORT")][InlineData("USER", "MANAGE_SUPPORT")]
    public async Task OnlyActualBackendAdminMayAdministerRegardlessOfClaimOrCapability(string roles, string capability)
    {
        await Setup(roles.Split(','), [capability]); await Target(); ((ClaimsIdentity)http.HttpContext!.User.Identity!).AddClaim(new Claim(ClaimTypes.Role, "ADMIN"));
        using var h = CreateHarness(); await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.CreateAsync(Request()));
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.RevokeAsync(1)); Assert.Empty(await Grants()); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData("MISSING_OPERATOR")][InlineData("MISSING_CUSTOMER")][InlineData("INACTIVE_OPERATOR")][InlineData("NONOPERATOR")][InlineData("NONUSER_CUSTOMER")]
    public async Task InvalidTargetHasPinnedErrorWithoutStaging(string kind)
    {
        await Setup(); if (kind != "MISSING_OPERATOR") await Target(kind == "NONOPERATOR" ? ["USER"] : null,
            kind == "INACTIVE_OPERATOR" ? UserStatus.Inactive : UserStatus.Active);
        if (kind == "NONUSER_CUSTOMER") { Db.UserRoles.RemoveRange(Db.UserRoles.Where(r => r.UserId == 100)); await Save(); }
        using var h = CreateHarness(); var ex = await Record.ExceptionAsync(() => h.Service.CreateAsync(Request(customer: kind == "MISSING_CUSTOMER" ? 999 : 100)));
        if (kind.StartsWith("MISSING")) Assert.IsType<KeyNotFoundException>(ex); else Assert.IsType<ArgumentException>(ex);
        Assert.Empty(await Grants()); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData(UserStatus.Inactive)][InlineData(UserStatus.Banned)]
    public async Task CustomerUserNeedNotBeActive(UserStatus status)
    {
        await Setup(); await Target(); Db.Users.Single(u => u.Id == 100).Status = status; await Save(); using var h = CreateHarness();
        Assert.True(await h.Service.CreateAsync(Request()) > 0);
    }
    [Fact]
    public async Task SameOperatorAndCustomerIdentityAndMixedNonOwnerRolesAreAllowed()
    {
        await Setup(); await Target(["STAFF", "ADMIN", "USER"]); using var h = CreateHarness();
        Assert.True(await h.Service.CreateAsync(Request(customer: 2)) > 0); var row = Assert.Single(await Grants()); Assert.Equal(row.OperatorId, row.CustomerId);
    }
    [Theory][InlineData("VENUE", "STAFF")][InlineData("TOURNAMENT", "STAFF")][InlineData("VENUE", "ADMIN")][InlineData("TOURNAMENT", "ADMIN")]
    public async Task NonOwnerRequiresResourceExistenceButNotResourceOwnership(string scope, string role)
    {
        await Setup(); await Target([role]); Ownership.Venues[7] = new(7, 99); Ownership.Tournaments[9] = new(9, 99, 7, 99); using var h = CreateHarness();
        await h.Service.CreateAsync(Request(venue: scope == "VENUE" ? 7 : null, tournament: scope == "TOURNAMENT" ? 9 : null));
        var row = Assert.Single(await Grants()); Assert.Equal(scope == "VENUE" ? 7 : null, row.VenueId); Assert.Equal(scope == "TOURNAMENT" ? 9 : null, row.TournamentId);
    }
    [Theory][InlineData("VENUE")][InlineData("TOURNAMENT")]
    public async Task MissingResourcesAreNotNormalizedToGeneric(string scope)
    {
        await Setup(); await Target(); using var h = CreateHarness();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => h.Service.CreateAsync(Request(venue: scope == "VENUE" ? 7 : null, tournament: scope == "TOURNAMENT" ? 9 : null)));
        Assert.Empty(await Grants()); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData("OPERATOR")][InlineData("CUSTOMER")][InlineData("VENUE")][InlineData("TOURNAMENT")][InlineData("DUAL")]
    public async Task NonpositiveAndDualScopeInputsAreRejected(string field)
    {
        using var h = CreateHarness(); var request = Request();
        if (field == "OPERATOR") request.OperatorId = 0; if (field == "CUSTOMER") request.CustomerUserId = -1;
        if (field == "VENUE") request.VenueId = 0; if (field == "TOURNAMENT") request.TournamentId = -1;
        if (field == "DUAL") { request.VenueId = 7; request.TournamentId = 9; }
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.CreateAsync(request)); Assert.Empty(h.Store.Added); Assert.Equal(0, h.Stage.Saves);
        Assert.False(Validator.TryValidateObject(request, new(request), [], true));
    }
    [Theory][InlineData(null)][InlineData("")][InlineData("   ")][InlineData("TOO_LONG")][InlineData("WHITESPACE_OVER_LIMIT")]
    public async Task RawReasonIsRequiredAndNeverSilentlyTruncated(string? reason)
    {
        using var h = CreateHarness(); var value = reason == "TOO_LONG" ? new string('x', 501) : reason == "WHITESPACE_OVER_LIMIT" ? new string(' ', 501) : reason;
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.CreateAsync(Request(reason: value))); Assert.Empty(h.Store.Added); Assert.Equal(0, h.Stage.Saves);
    }
    [Fact]
    public async Task MaximumReasonIsStoredAndRequestCannotSpoofGrantedByOrRoles()
    {
        await Setup(); await Target(); using var h = CreateHarness();
        var request = JsonSerializer.Deserialize<SupportContactGrantRequest>("""{"operatorId":2,"customerUserId":100,"reason":"approved","grantedByUserId":999,"roles":["ADMIN"],"id":99,"expectedVersion":-1}""", new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        await h.Service.CreateAsync(request); Assert.Equal(1, (await Grants()).Single().GrantedByUserId);
        await h.Service.CreateAsync(Request(customer: 101, reason: new string('x', 500))); Assert.Equal(500, (await Grants()).Single(g => g.CustomerId == 101).Reason.Length);
    }
    [Theory][InlineData("OWNER")][InlineData("OWNER,STAFF")][InlineData("OWNER,ADMIN")][InlineData("OWNER,STAFF,ADMIN")]
    public async Task AnyOwnerRoleRequiresActualScopeEvenAlongsideAdmin(string roles)
    {
        await Setup(); await Target(roles.Split(',')); using var h = CreateHarness();
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.CreateAsync(Request())); Assert.Empty(await Grants()); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData("VENUE", true)][InlineData("VENUE", false)][InlineData("CREATOR", true)][InlineData("CREATOR", false)]
    [InlineData("ASSOCIATED", true)][InlineData("ASSOCIATED", false)]
    public async Task OwnerEvidenceBelongsToTargetNotActingAdmin(string kind, bool owns)
    {
        await Setup(); await Target(["OWNER", "ADMIN", "STAFF"]);
        Ownership.Venues[7] = new(7, owns ? 2 : 1);
        Ownership.Tournaments[9] = new(9, kind == "CREATOR" && owns ? 2 : 1, 7, kind == "ASSOCIATED" && owns ? 2 : 1);
        using var h = CreateHarness(); var request = Request(venue: kind == "VENUE" ? 7 : null, tournament: kind == "VENUE" ? null : 9);
        if (owns) Assert.True(await h.Service.CreateAsync(request) > 0);
        else { await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.CreateAsync(request)); Assert.Empty(await Grants()); Assert.Equal(0, h.Stage.Saves); }
    }
    [Theory][InlineData("VENUE")][InlineData("TOURNAMENT")][InlineData("OWNER_ROLE_ADDED")][InlineData("TARGET_STATUS")][InlineData("TARGET_ROLE")][InlineData("CUSTOMER_ROLE")][InlineData("ADMIN_ROLE")][InlineData("ADMIN_STATUS")]
    public async Task PreSaveRechecksRejectChangedEligibilityAndOwnership(string change)
    {
        await Setup(); await Target(change is "VENUE" or "TOURNAMENT" ? ["OWNER"] : ["STAFF"]);
        Ownership.Venues[7] = new(7, 2); Ownership.Tournaments[9] = new(9, 2, 7, 2); using var h = CreateHarness();
        h.Store.AfterStage = () => RevokeEligibility(change);
        var error = await Record.ExceptionAsync(() => h.Service.CreateAsync(Request(venue: change == "VENUE" ? 7 : null, tournament: change == "TOURNAMENT" ? 9 : null)));
        if (change is "TARGET_STATUS" or "TARGET_ROLE" or "CUSTOMER_ROLE") Assert.IsType<ArgumentException>(error);
        else Assert.IsType<SupportAccessDeniedException>(error);
        Assert.Empty(await Grants()); Assert.Equal(0, h.Stage.Saves); Assert.Empty(h.Stage.ChangeTracker.Entries());
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task DuplicatePairRejectsEveryScopeWithoutUpsert(bool differentScope)
    {
        await Setup(); await Target(); await Grant(100, venue: 7, op: 2); var existing = JsonSerializer.Serialize(await Grants()); using var h = CreateHarness();
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.CreateAsync(Request(venue: differentScope ? null : 7)));
        Assert.Equal(existing, JsonSerializer.Serialize(await Grants())); Assert.Empty(h.Store.Added); Assert.Equal(0, h.Stage.Saves);
    }
    [Fact]
    public async Task PairAppearingAfterStageIsRejectedByFinalPrecheck()
    {
        await Setup(); await Target(); using var h = CreateHarness(); h.Store.AfterStage = () =>
        { Db.Set<SupportContactGrant>().Add(new() { OperatorId = 2, CustomerId = 100, GrantedByUserId = 1, Reason = "concurrent" }); Db.SaveChanges(); Db.ChangeTracker.Clear(); };
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.CreateAsync(Request())); Assert.Equal("concurrent", Assert.Single(await Grants()).Reason); Assert.Equal(0, h.Stage.Saves);
    }
    [Fact]
    public async Task DistinctPairsAreIndependent()
    {
        await Setup(); await Target(); await Target(id: 3); using var h = CreateHarness();
        await h.Service.CreateAsync(Request()); await h.Service.CreateAsync(Request(customer: 101)); await h.Service.CreateAsync(Request(op: 3));
        Assert.Equal(3, (await Grants()).Length); Assert.Equal(3, h.Stage.Saves);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task OnlyIdentifiedPairUniqueViolationMapsToSafeConflict(bool wrapped)
    {
        await Setup(); await Target(); using var h = CreateHarness();
        var provider = Mysql(1062, "Duplicate entry '2-100' for key 'SupportContactGrants.IX_SupportContactGrants_OperatorId_CustomerId'");
        h.Stage.SaveFailure = () => wrapped ? new DbUpdateException("synthetic", provider) : provider;
        var error = await Assert.ThrowsAsync<ConflictException>(() => h.Service.CreateAsync(Request())); Assert.DoesNotContain("Duplicate entry", error.Message);
        Assert.Single(h.Connection.Transactions); Assert.Empty(await Grants()); Assert.Empty(h.Stage.ChangeTracker.Entries());
    }
    [Theory][InlineData(1062, "PRIMARY")][InlineData(1062, "IX_Other")][InlineData(1452, "IX_SupportContactGrants_OperatorId_CustomerId")]
    [InlineData(1045, "IX_SupportContactGrants_OperatorId_CustomerId")]
    public async Task OtherProviderErrorsAreNotMislabelledOrRetried(int code, string key)
    {
        await Setup(); await Target(); using var h = CreateHarness(); var provider = Mysql(code, $"synthetic failure for key '{key}'"); h.Stage.SaveFailure = () => provider;
        Assert.Same(provider, await Assert.ThrowsAsync<MySqlException>(() => h.Service.CreateAsync(Request()))); Assert.Single(h.Connection.Transactions); Assert.Empty(await Grants());
    }
    [Fact]
    public async Task DuplicateEntryTextCannotSpoofTheFinalKeyName()
    {
        await Setup(); await Target(); using var h = CreateHarness();
        var provider = Mysql(1062, "Duplicate entry 'x for key 'IX_SupportContactGrants_OperatorId_CustomerId' x' for key 'PRIMARY'"); h.Stage.SaveFailure = () => provider;
        Assert.Same(provider, await Assert.ThrowsAsync<MySqlException>(() => h.Service.CreateAsync(Request()))); Assert.Single(h.Connection.Transactions);
    }
    [Theory][InlineData(true)][InlineData(false)]
    public async Task RevokeExistingOrAbsentIsAuthorizedAndBusinessStateIsUnchanged(bool exists)
    {
        await Setup(); await Target(); await SeedConversation(); await Grant(101, op: 2);
        if (exists) await Grant(100, venue: 7, op: 2);
        var target = (await Grants()).SingleOrDefault(g => g.CustomerId == 100); var other = JsonSerializer.Serialize((await Grants()).Single(g => g.CustomerId == 101));
        var business = await Business(); using var h = CreateHarness();
        await h.Service.RevokeAsync(target?.Id ?? 999); Assert.Equal(other, JsonSerializer.Serialize(Assert.Single(await Grants())));
        Assert.Equal(business, await Business()); Assert.Equal(exists ? 1 : 0, h.Store.Removed.Count); Assert.Equal(1, h.Stage.Saves);
    }
    [Theory][InlineData(0)][InlineData(-1)]
    public async Task RevokeRejectsNonpositiveIdentity(int id)
    {
        using var h = CreateHarness(); await Assert.ThrowsAsync<ArgumentException>(() => h.Service.RevokeAsync(id)); Assert.Empty(h.Connection.Transactions);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task RevokeRechecksAdminIncludingAbsentGrant(bool present)
    {
        await Setup(); await Target(); if (present) await Grant(100, op: 2); var existing = JsonSerializer.Serialize(await Grants()); using var h = CreateHarness();
        if (present) h.Store.AfterStage = () => RevokeEligibility("ADMIN_ROLE");
        else h.Store.AfterGrantRead = () => RevokeEligibility("ADMIN_ROLE");
        var id = present ? (await Grants()).Single().Id : 999;
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.RevokeAsync(id));
        Assert.Equal(existing, JsonSerializer.Serialize(await Grants())); Assert.Equal(0, h.Stage.Saves);
    }
    [Fact]
    public async Task ConcurrentDeleteConflictsAndDoesNotDeleteReplacementWithDifferentId()
    {
        await Setup(); await Target(); await Grant(100, op: 2); var old = (await Grants()).Single().Id; using var h = CreateHarness();
        h.Store.AfterStage = () =>
        {
            Db.RemoveRange(Db.Set<SupportContactGrant>()); Db.SaveChanges(); Db.ChangeTracker.Clear();
            Db.Set<SupportContactGrant>().Add(new() { OperatorId = 2, CustomerId = 100, GrantedByUserId = 1, Reason = "replacement" }); Db.SaveChanges(); Db.ChangeTracker.Clear();
        };
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => h.Service.RevokeAsync(old));
        var replacement = Assert.Single(await Grants()); Assert.NotEqual(old, replacement.Id); Assert.Equal("replacement", replacement.Reason); Assert.Single(h.Connection.Transactions);
    }
    [Fact]
    public async Task FreshPolicyChecksObserveRevocationWithoutChangingConversationOrPermissions()
    {
        await Setup(["ADMIN", "STAFF"], [Permissions.ManageSupport]); await Target(); await SeedConversation(); await Grant(100, venue: 7, op: 2);
        // Give target existing scoped capability, separately from the grant workflow.
        var role = new Role { Name = "TARGET_SUPPORT" };
        role.RolePermissions.Add(new() { Permission = await Db.Permissions.SingleAsync(p => p.Name == Permissions.ManageSupport) });
        Db.UserRoles.Add(new() { UserId = 2, Role = role }); await Save();
        Assert.True(await Policy.CanContactCustomerAsync(2, 100)); Assert.True(await Policy.CanViewConversationAsync(2, 10)); Assert.True(await Policy.CanReplyConversationAsync(2, 10));
        var business = await Business(); using var h = CreateHarness(); await h.Service.RevokeAsync((await Grants()).Single().Id);
        Assert.False(await Policy.CanContactCustomerAsync(2, 100)); Assert.False(await Policy.CanViewConversationAsync(2, 10)); Assert.False(await Policy.CanReplyConversationAsync(2, 10));
        Assert.Equal(business, await Business());
    }
    [Fact]
    public async Task GenericGrantDoesNotAuthorizeGeneralRepliesOrAddCapabilities()
    {
        await Setup(); await Target(); await Conversation(10); var business = await Business(); using var h = CreateHarness(); await h.Service.CreateAsync(Request());
        Assert.True(await Policy.CanContactCustomerAsync(2, 100)); Assert.False(await Policy.CanViewConversationAsync(2, 10)); Assert.False(await Policy.CanReplyConversationAsync(2, 10));
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Policy.RequireOperatorAsync(2)); Assert.Equal(business, await Business());
    }
    [Theory][InlineData(1213)][InlineData(1205)]
    public async Task RetryCreatesFreshGrantAndReloadsAllAuthority(int code)
    {
        await Setup(); await Target(["OWNER"]); Ownership.Venues[7] = new(7, 2); using var h = CreateHarness(); var failures = 0;
        h.Stage.SaveFailure = () => ++failures == 1 ? SupportRecordingDb.Mysql(code) : null;
        await h.Service.CreateAsync(Request(venue: 7)); Assert.Equal(2, h.Store.Added.Count); Assert.NotSame(h.Store.Added[0], h.Store.Added[1]);
        Assert.Equal(2, h.Stage.Saves); Assert.Equal(1, h.PersistCalls); Assert.True(Ownership.Reads >= 4); Assert.Single(await Grants());
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "SAVE", "ROLLBACK", "DISPOSE", "BEGIN:ReadCommitted", "SAVE", "COMMIT", "DISPOSE" }, h.Connection.Log);
    }
    [Theory][InlineData("ADMIN_STATUS")][InlineData("ADMIN_ROLE")][InlineData("TARGET_STATUS")][InlineData("TARGET_ROLE")][InlineData("CUSTOMER_ROLE")][InlineData("VENUE")]
    public async Task RetryCannotReuseRevokedEligibility(string change)
    {
        await Setup(); await Target(change == "VENUE" ? ["OWNER"] : ["STAFF"]); Ownership.Venues[7] = new(7, 2); using var h = CreateHarness();
        h.Stage.SaveFailure = () => { RevokeEligibility(change); return SupportRecordingDb.Mysql(1213); };
        var error = await Record.ExceptionAsync(() => h.Service.CreateAsync(Request(venue: change == "VENUE" ? 7 : null)));
        if (change is "TARGET_STATUS" or "TARGET_ROLE" or "CUSTOMER_ROLE") Assert.IsType<ArgumentException>(error);
        else Assert.IsType<SupportAccessDeniedException>(error);
        Assert.Empty(await Grants()); Assert.Equal(1, h.Stage.Saves); Assert.Empty(h.Stage.ChangeTracker.Entries());
    }
    [Theory][InlineData(1213)][InlineData(1205)]
    public async Task RevocationRetryReloadsGrantInsteadOfReusingDeletedEntity(int code)
    {
        await Setup(); await Target(); await Grant(100, op: 2); var id = (await Grants()).Single().Id;
        using var h = CreateHarness(); var calls = 0; h.Stage.SaveFailure = () => ++calls == 1 ? SupportRecordingDb.Mysql(code) : null;
        await h.Service.RevokeAsync(id); Assert.Empty(await Grants()); Assert.Equal(2, h.Store.Removed.Count);
        Assert.NotSame(h.Store.Removed[0], h.Store.Removed[1]); Assert.Equal(2, h.Stage.Saves); Assert.Equal(1, h.PersistCalls);
    }
    [Fact]
    public async Task RevokeRetryReloadsAdminAndDoesNotDeleteAfterRevocation()
    {
        await Setup(); await Target(); await Grant(100, op: 2); var id = (await Grants()).Single().Id; using var h = CreateHarness();
        h.Stage.SaveFailure = () => { RevokeEligibility("ADMIN_ROLE"); return SupportRecordingDb.Mysql(1213); };
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.RevokeAsync(id)); Assert.Single(await Grants()); Assert.Equal(1, h.Stage.Saves);
    }
    [Fact]
    public async Task RetryUsesCapturedScalarsEvenIfCallerMutatesRequest()
    {
        await Setup(); await Target(); using var h = CreateHarness(); var request = Request(); var calls = 0;
        h.Store.AfterStage = () => { request.CustomerUserId = 101; request.Reason = "changed"; request.VenueId = 999; };
        h.Stage.SaveFailure = () => ++calls == 1 ? SupportRecordingDb.Mysql(1213) : null;
        await h.Service.CreateAsync(request); var row = Assert.Single(await Grants()); Assert.Equal(100, row.CustomerId);
        Assert.Equal("approved reason", row.Reason); Assert.Null(row.VenueId); Assert.Equal(2, h.Store.Added.Count);
    }
    [Theory][InlineData(1213)][InlineData(1205)]
    public async Task RetryStopsAfterThreeAttempts(int code)
    {
        await Setup(); await Target(); using var h = CreateHarness(); h.Stage.SaveFailure = () => SupportRecordingDb.Mysql(code);
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => h.Service.CreateAsync(Request())); Assert.Equal(3, h.Stage.Saves); Assert.Empty(await Grants());
    }
    [Theory][InlineData("DROP")][InlineData("MODIFY")][InlineData("EXTRA")]
    public async Task IncompleteStageNeverPersistsOrChangesBusinessState(string fault)
    {
        await Setup(); await Target(); await SeedConversation(); var business = await Business(); using var h = CreateHarness(); h.Store.Fault = fault;
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.CreateAsync(Request())); Assert.Empty(await Grants()); Assert.Equal(business, await Business());
        Assert.Equal(0, h.Stage.Saves); Assert.Empty(h.Stage.ChangeTracker.Entries());
    }
    [Theory][InlineData(true)][InlineData(false)]
    public async Task UnknownCommitOrFailedRollbackCannotReturnSuccessOrReuseRunner(bool commit)
    {
        await Setup(); await Target(); using var h = CreateHarness();
        if (commit) h.Connection.CommitFailure = Mysql(1062, "Duplicate entry 'x' for key 'IX_SupportContactGrants_OperatorId_CustomerId'");
        else { h.Stage.SaveFailure = () => SupportRecordingDb.Mysql(1213); h.Connection.RollbackFailure = new InvalidOperationException("synthetic rollback failure"); }
        var error = await Record.ExceptionAsync(() => h.Service.CreateAsync(Request()));
        if (commit) Assert.IsType<SupportCommitOutcomeUnknownException>(error); else Assert.IsType<SupportTransactionUnavailableException>(error);
        h.Connection.CommitFailure = null; h.Connection.RollbackFailure = null; h.Stage.SaveFailure = null;
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => h.Service.CreateAsync(Request())); Assert.Single(h.Connection.Transactions);
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => h.Service.RevokeAsync(999));
        // The InMemory bridge may already persist on uncertain commit: this is not rollback proof.
    }
    [Fact]
    public async Task RevokeDoesNotReturn204OnUncertainCommitOrReplay()
    {
        await Setup(); await Target(); await Grant(100, op: 2); var id = (await Grants()).Single().Id; using var h = CreateHarness();
        h.Connection.CommitFailure = SupportRecordingDb.Mysql(1205);
        await Assert.ThrowsAsync<SupportCommitOutcomeUnknownException>(() => h.Service.RevokeAsync(id)); Assert.Single(h.Connection.Transactions);
        h.Connection.CommitFailure = null;
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => h.Service.RevokeAsync(id)); Assert.Single(h.Connection.Transactions);
    }
    [Fact]
    public async Task GeneratedIdIsNotReturnedWhileSaveAndCommitArePending()
    {
        await Setup(); await Target(); using var h = CreateHarness(); var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var persist = h.Stage.SaveImplementation!;
        h.Stage.SaveImplementation = async token => { var count = await persist(token); reached.SetResult(); await release.Task; return count; };
        var pending = h.Service.CreateAsync(Request()); await reached.Task; Assert.False(pending.IsCompleted); Assert.DoesNotContain("COMMIT", h.Connection.Log);
        release.SetResult(); var id = await pending; Assert.True(id > 0); Assert.Contains("COMMIT", h.Connection.Log);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task CanonicalCreateAndRevokeExposeOnlyScalarIdAnd204(bool present)
    {
        await Setup(); await Target(); using var h = CreateHarness(); var controller = new SupportContactGrantsController(h.Service);
        var created = Assert.IsType<ObjectResult>((await controller.Create(Request(), default)).Result); Assert.Equal(201, created.StatusCode);
        var id = Assert.IsType<int>(created.Value); Assert.True(id > 0); Assert.Equal(id.ToString(), JsonSerializer.Serialize(created.Value));
        Assert.IsType<NoContentResult>(await controller.Revoke(present ? id : 999, default)); Assert.Equal(present ? 0 : 1, (await Grants()).Length);
    }
    [Fact]
    public void RoutesUseAuthenticationSupportFilterAndNoCollisionOrAlternateGrantRoute()
    {
        Assert.NotNull(typeof(SupportContactGrantsController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.Equal(typeof(SupportExceptionFilter), typeof(SupportContactGrantsController).GetCustomAttribute<ServiceFilterAttribute>()!.ServiceType);
        var controllers = typeof(SupportContactGrantsController).Assembly.GetTypes().Where(t => t.Namespace == "SportHub.API.Controllers").ToArray();
        var routes = controllers.SelectMany(t => t.GetMethods()).SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>()).SelectMany(a => a.HttpMethods.Select(v => v + ":" + a.Template)).ToArray();
        var grants = routes.Where(r => r.Contains("contact-grants")).ToArray(); Assert.Equal(2, grants.Length);
        Assert.Contains("POST:api/staff/support/conversations/contact-grants", grants); Assert.Contains("DELETE:api/staff/support/conversations/contact-grants/{grantId}", grants);
        var supportRoutes = routes.Where(r => r.Contains("/support/") || r.Contains("/conversations")).ToArray(); Assert.Equal(supportRoutes.Length, supportRoutes.Distinct().Count());
        Assert.All(typeof(ISupportContactGrantAdminService).GetMethods().SelectMany(m => m.GetParameters()), p => Assert.DoesNotContain(p.Name!, new[] { "actorId", "roles", "permissions", "expectedVersion" }));
        Assert.Null(typeof(SupportContactGrantRequest).GetProperty("GrantedByUserId"));
    }
    [Fact]
    public void RegistrationAndUniqueKeyMetadataMatchProductionWithoutStartup()
    {
        var services = new ServiceCollection(); services.AddLogging(); services.AddOptions(); services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddSupportInfrastructure(); services.AddSupportAdministration(); using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope(); Assert.IsType<SupportContactGrantAdminService>(scope.ServiceProvider.GetRequiredService<ISupportContactGrantAdminService>());
        using var connection = new SupportRecordingConnection(); using var db = new SupportRecordingDb(connection);
        var index = Assert.Single(db.Model.FindEntityType(typeof(SupportContactGrant))!.GetIndexes(), i => i.IsUnique);
        Assert.Equal(new[] { "OperatorId", "CustomerId" }, index.Properties.Select(p => p.Name)); Assert.Equal("IX_SupportContactGrants_OperatorId_CustomerId", index.GetDatabaseName());
        Assert.Null(db.Model.FindEntityType(typeof(SupportContactGrant))!.FindProperty("Version"));
    }
    private void RevokeEligibility(string change)
    {
        if (change == "VENUE") Ownership.Venues[7] = new(7, 99);
        if (change == "TOURNAMENT") Ownership.Tournaments[9] = new(9, 99, 7, 99);
        if (change == "TARGET_STATUS") Db.Users.Single(u => u.Id == 2).Status = UserStatus.Inactive;
        if (change == "ADMIN_STATUS") Db.Users.Single(u => u.Id == 1).Status = UserStatus.Inactive;
        if (change == "TARGET_ROLE") Db.UserRoles.RemoveRange(Db.UserRoles.Where(r => r.UserId == 2));
        if (change == "CUSTOMER_ROLE") Db.UserRoles.RemoveRange(Db.UserRoles.Where(r => r.UserId == 100));
        if (change == "ADMIN_ROLE") Db.UserRoles.RemoveRange(Db.UserRoles.Where(r => r.UserId == 1));
        if (change == "OWNER_ROLE_ADDED") Db.UserRoles.Add(new() { UserId = 2, Role = new() { Name = "OWNER" } });
        Db.SaveChanges(); Db.ChangeTracker.Clear(); // Test-only simulation of an independent administrative commit.
    }
    private static MySqlException Mysql(int code, string message) => (MySqlException)typeof(MySqlException).GetConstructor(
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, [typeof(string), typeof(int)], null)!.Invoke([message, code]);
    private sealed class Harness : IDisposable
    {
        public readonly SupportRecordingConnection Connection = new(); public readonly SupportRecordingDb Stage;
        public readonly Store Store; public readonly SupportContactGrantAdminService Service; public int PersistCalls;
        public Harness(AppDbContext backend, ISupportAccessPolicy policy, ISupportResourceOwnershipReader ownership, IHttpContextAccessor http)
        {
            Stage = new(Connection); Stage.Users = backend.Users; // Test query seam only; production uses one scoped context/connection.
            Store = new(Stage, backend); var actor = new SupportActorContext(http, backend);
            Service = new(Stage, actor, policy, ownership, Store, new SupportTransaction(Stage), new Clock());
            Stage.SaveImplementation = async token =>
            {
                var entries = Stage.ChangeTracker.Entries().ToArray(); Assert.All(entries, e => Assert.IsType<SupportContactGrant>(e.Entity));
                foreach (var entry in entries)
                {
                    if (entry.State == EntityState.Added) backend.Add(entry.Entity);
                    else if (entry.State == EntityState.Deleted) backend.Remove(entry.Entity);
                    else throw new InvalidOperationException("Unexpected grant state.");
                }
                PersistCalls++; var count = await backend.SaveChangesAsync(token); backend.ChangeTracker.Clear(); return count;
            };
        }
        public void Dispose() { Stage.Dispose(); Connection.Dispose(); }
    }
    private sealed class Store(AppDbContext stage, AppDbContext backend) : ISupportWorkflowStore
    {
        private readonly SupportWorkflowStore inner = new(stage);
        public readonly List<SupportContactGrant> Added = [], Removed = [];
        public Action? AfterStage, AfterGrantRead; public string? Fault;
        public IQueryable<SupportContactGrant> Grants
        {
            get { AfterGrantRead?.Invoke(); return backend.Set<SupportContactGrant>().AsNoTracking(); }
        }
        public IQueryable<Conversation> Conversations => throw new InvalidOperationException("No conversation reads needed.");
        public IQueryable<Message> PublicMessages => throw new InvalidOperationException("No message reads needed.");
        public IQueryable<SupportConversationEvent> Events => throw new InvalidOperationException("No events in grant administration.");
        public void StageGrant(SupportContactGrant g)
        {
            Assert.NotNull(stage.Database.CurrentTransaction); Added.Add(g);
            if (Fault != "DROP") inner.StageGrant(g); if (Fault == "MODIFY") g.CustomerId = 101;
            if (Fault == "EXTRA") inner.StageEvent(new() { ConversationId = 10, ActorUserId = 1, EventType = "CREATED", NewStatus = "OPEN" });
            AfterStage?.Invoke();
        }
        public void StageGrantRemoval(SupportContactGrant g) { Removed.Add(g); inner.StageGrantRemoval(g); AfterStage?.Invoke(); }
        public Task<Conversation?> LockConversationAsync(int id, CancellationToken token = default) => throw new InvalidOperationException("Grant operations must not lock a conversation.");
        public void StageConversation(Conversation c) => throw new InvalidOperationException("No conversation writes.");
        public void StageMessage(Message m) => throw new InvalidOperationException("No message writes.");
        public void StageEvent(SupportConversationEvent e) => throw new InvalidOperationException("No lifecycle events.");
    }
    private sealed class Clock : TimeProvider { public override DateTimeOffset GetUtcNow() => new(Now); }
}
