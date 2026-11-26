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
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Domain.Support;
using SportHub.API.DTOs;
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

// Real Policy B queries over InMemory + recording transaction and lock seams. No socket,
// SQL engine, relational rollback, database row lock or HTTP/JWT acceptance is claimed.
public sealed class SupportConversationAdministrationTests : SupportPolicyFixture
{
    private readonly HttpContextAccessor http = new() { HttpContext = new DefaultHttpContext() };
    private static readonly DateTime Old = new(2026, 11, 20, 1, 2, 3, DateTimeKind.Utc);
    private void Login(int id = 1) => http.HttpContext!.User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "offline"));
    private Harness CreateHarness() => new(Db, Policy, http);
    private static AssignSupportConversationRequest Assign(int target = 1, long? version = 7, string? reason = null) => new() { StaffId = target, ExpectedVersion = version, Reason = reason };
    private static UpdateSupportConversationStatusRequest Status(string next = "CLOSED", long? version = 7, string? reason = null) => new() { Status = next, ExpectedVersion = version, Reason = reason };
    private async Task Ticket(ConversationStatus status = ConversationStatus.Pending, int? assignee = null,
        int? venue = null, int? tournament = null, long version = 7, int customer = 100)
    {
        Db.Conversations.Add(new() { Id = 10, CustomerId = customer, InitiatedByUserId = 100, Subject = "Support subject",
            Status = status, AssignedStaffId = assignee, AssignedAt = assignee.HasValue ? Old : null,
            ResolvedAt = status == ConversationStatus.Resolved ? Old : null, ClosedAt = status == ConversationStatus.Closed ? Old : null,
            VenueId = venue, TournamentId = tournament, Version = version, CreatedAt = Old, UpdatedAt = Old, LastMessageAt = Old });
        await Save(); Login();
    }
    private async Task Target(string[]? roles = null, string[]? permissions = null, UserStatus status = UserStatus.Active)
    {
        var user = new User { Id = 2, Username = "target", Email = "target@example.invalid", Status = status };
        foreach (var role in roles ?? ["STAFF"])
            user.UserRoles.Add(new() { Role = await Db.Roles.SingleOrDefaultAsync(r => r.Name == role) ?? new Role { Name = role } });
        var capability = new Role { Name = "TARGET_CAPABILITY" };
        foreach (var code in permissions ?? [Permissions.ManageGeneralSupport])
            capability.RolePermissions.Add(new() { Permission = await Db.Permissions.SingleOrDefaultAsync(p => p.Name == code) ?? new Permission { Name = code } });
        user.UserRoles.Add(new() { Role = capability }); Db.Users.Add(user); await Save();
    }
    private async Task<Conversation> Row() => await Db.Conversations.AsNoTracking().SingleAsync();
    private async Task Unchanged(long version = 7)
    {
        Assert.Equal(version, (await Row()).Version); Assert.Empty(await Db.Messages.ToListAsync());
        Assert.Empty(await Db.Set<SupportConversationEvent>().ToListAsync());
    }
    private static void Privacy(SupportConversationResponse result)
    {
        var json = JsonSerializer.Serialize(result);
        foreach (var field in new[] { "Email", "Phone", "PasswordHash", "RolePermissions", "GrantedByUserId", "@example.invalid" }) Assert.DoesNotContain(field, json);
    }
    private async Task Event(string type, string oldStatus, string newStatus, int? oldAssignee, int? newAssignee, int actor = 1)
    {
        var e = Assert.Single(await Db.Set<SupportConversationEvent>().ToListAsync());
        Assert.Equal(type, e.EventType); Assert.Equal(oldStatus, e.OldStatus); Assert.Equal(newStatus, e.NewStatus);
        Assert.Equal(oldAssignee, e.OldAssigneeId); Assert.Equal(newAssignee, e.NewAssigneeId); Assert.Equal(actor, e.ActorUserId);
        Assert.Equal(10, e.ConversationId); Assert.Equal(DateTimeKind.Utc, e.CreatedAt.Kind); Assert.InRange(e.Note!.Length, 1, 500);
        var c = await Row(); Assert.Equal(e.CreatedAt, c.UpdatedAt); Assert.Equal(e.CreatedAt, c.LastMessageAt);
        Assert.Empty(await Db.Messages.ToListAsync());
    }

    [Theory]
    [InlineData("ADMIN", "", false)][InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", false)]
    [InlineData("OWNER,STAFF", "MANAGE_GENERAL_SUPPORT", false)][InlineData("STAFF", "MANAGE_SUPPORT", true)]
    public async Task SelfAssignmentUsesActualScopeAndStagesOneLogicalMutation(string roles, string permission, bool scoped)
    {
        await Actor(roles.Split(','), permission == "" ? [] : [permission]); await Ticket(venue: scoped ? 7 : null);
        if (scoped) await Grant(100, venue: 7); using var h = CreateHarness();
        var result = await h.Service.ClaimAsync(10, new() { ExpectedVersion = 7 });
        Assert.Equal(1, result.AssignedStaff!.Id); Assert.Equal(8, result.Version); Assert.Equal("OPEN", result.Status);
        Assert.Equal(ConversationStatus.InProgress, (await Row()).Status); Assert.Equal(result.UpdatedAt, result.AssignedAt);
        await Event("ASSIGNED", "OPEN", "OPEN", null, 1); Assert.Equal(1, h.Stage.Saves); Assert.Equal(1, h.PersistCalls);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "LOCK", "SAVE", "COMMIT", "DISPOSE" }, h.Connection.Log);
        Assert.Empty(h.Connection.Commands); Assert.Empty(await Db.Set<SupportContactGrant>().Where(g => !scoped).ToListAsync()); Privacy(result);
    }
    [Theory][InlineData("VENUE")][InlineData("CREATOR")][InlineData("ASSOCIATED")]
    public async Task OwnerAssignmentRequiresCurrentOwnership(string kind)
    {
        await Actor(["OWNER", "STAFF"], [Permissions.ManageSupport]);
        await Ticket(venue: kind == "VENUE" ? 7 : null, tournament: kind == "VENUE" ? null : 9);
        await Grant(100, venue: kind == "VENUE" ? 7 : null, tournament: kind == "VENUE" ? null : 9);
        Ownership.Venues[7] = new(7, 1); Ownership.Tournaments[9] = new(9, kind == "CREATOR" ? 1 : 99, 7, kind == "ASSOCIATED" ? 1 : 99);
        using var h = CreateHarness(); Assert.Equal(8, (await h.Service.AssignAsync(10, Assign())).Version);
    }
    [Theory]
    [InlineData("STAFF", "VIEW_GENERAL_SUPPORT", false, false)]
    [InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", true, true)]
    [InlineData("STAFF", "MANAGE_SUPPORT", true, false)]
    [InlineData("STAFF", "MANAGE_SUPPORT", true, true)]
    [InlineData("OWNER", "MANAGE_GENERAL_SUPPORT", false, false)]
    [InlineData("OWNER,STAFF", "MANAGE_SUPPORT", true, true)]
    [InlineData("USER", "MANAGE_GENERAL_SUPPORT", false, false)]
    public async Task AssignmentDoesNotReplaceCapabilitiesExactGrantOrOwnerOwnership(string roles, string permission, bool scoped, bool grant)
    {
        await Actor(roles.Split(','), [permission]); await Ticket(venue: scoped ? 7 : null, assignee: 1);
        if (grant) await Grant(100, venue: 8); // Wrong tuple must not authorize even an assigned actor.
        using var h = CreateHarness(); await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.AssignAsync(10, Assign()));
        await Unchanged(); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task UnassignedOtherRequiresManage(bool manage)
    {
        await Actor(manage ? ["ADMIN"] : ["STAFF"], manage ? [] : [Permissions.ManageGeneralSupport]);
        await Target(); await Ticket(); using var h = CreateHarness();
        if (manage) { Assert.Equal(2, (await h.Service.AssignAsync(10, Assign(2))).AssignedStaff!.Id); await Event("ASSIGNED", "OPEN", "OPEN", null, 2); }
        else { await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.AssignAsync(10, Assign(2))); await Unchanged(); }
    }
    [Theory][InlineData(true, "reason", true)][InlineData(true, null, false)][InlineData(true, "   ", false)][InlineData(false, "reason", false)]
    public async Task ExplicitReassignmentIncludingSelfNeedsManageAndReason(bool manage, string? reason, bool allowed)
    {
        await Actor(manage ? ["ADMIN"] : ["STAFF"], manage ? [] : [Permissions.ManageGeneralSupport]);
        await Target(); await Ticket(ConversationStatus.InProgress, 2); using var h = CreateHarness();
        if (allowed)
        {
            var result = await h.Service.AssignAsync(10, Assign(reason: reason)); Assert.Equal(8, result.Version);
            await Event("REASSIGNED", "OPEN", "OPEN", 2, 1); Assert.NotEqual(Old, result.AssignedAt);
        }
        else { await Assert.ThrowsAsync<ConflictException>(() => h.Service.AssignAsync(10, Assign(reason: reason))); await Unchanged(); }
    }
    [Theory][InlineData(ConversationStatus.Pending)][InlineData(ConversationStatus.InProgress)][InlineData(ConversationStatus.Resolved)]
    public async Task SameAssigneeNoOpRetainsEveryTimestampAndVersion(ConversationStatus status)
    {
        await Actor(["STAFF"], [Permissions.ManageGeneralSupport]); await Ticket(status, 1); using var h = CreateHarness();
        var result = await h.Service.AssignAsync(10, Assign()); Assert.Equal(7, result.Version); Assert.Equal(Old, result.AssignedAt);
        Assert.Equal(Old, result.UpdatedAt); Assert.Equal(Old, result.LastMessageAt); Assert.Equal(status, (await Row()).Status);
        await Unchanged(); Assert.Equal(1, h.Stage.Saves);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task ClosedRejectsEvenSameAssignee(bool same)
    {
        await Actor(["ADMIN"]); await Target(); await Ticket(ConversationStatus.Closed, same ? 1 : 2); using var h = CreateHarness();
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.AssignAsync(10, Assign(reason: "reason"))); await Unchanged();
    }
    [Fact]
    public async Task ResolvedAssignmentDoesNotReopenOrClearResolvedAt()
    {
        await Actor(["ADMIN"]); await Ticket(ConversationStatus.Resolved); using var h = CreateHarness();
        var result = await h.Service.AssignAsync(10, Assign()); Assert.Equal("RESOLVED", result.Status); Assert.Equal(Old, result.ResolvedAt);
        await Event("ASSIGNED", "RESOLVED", "RESOLVED", null, 1);
    }
    [Theory][InlineData("MISSING")][InlineData("INACTIVE")][InlineData("USER")][InlineData("VIEW_ONLY")][InlineData("NO_CAPABILITY")][InlineData("WRONG_SCOPE")]
    public async Task TargetMustIndependentlyHaveReplyAuthority(string kind)
    {
        await Actor(["ADMIN"]);
        if (kind != "MISSING") await Target(kind == "USER" ? ["USER"] : ["STAFF"],
            kind == "VIEW_ONLY" ? [Permissions.ViewGeneralSupport] : kind == "NO_CAPABILITY" ? [] : kind == "WRONG_SCOPE" ? [Permissions.ManageSupport] : null,
            kind == "INACTIVE" ? UserStatus.Inactive : UserStatus.Active);
        await Ticket(); using var h = CreateHarness(); var exception = await Record.ExceptionAsync(() => h.Service.AssignAsync(10, Assign(2)));
        if (kind == "MISSING") Assert.IsType<KeyNotFoundException>(exception); else Assert.IsType<SupportAccessDeniedException>(exception);
        await Unchanged(); Assert.Equal(0, h.Stage.Saves);
    }
    [Fact]
    public async Task ExistingOwnCustomerPolicyExceptionIsPreservedForTarget()
    {
        await Actor(["ADMIN"]); await Target(["STAFF"], [Permissions.ManageSupport]); await Ticket(venue: 7, customer: 2);
        using var h = CreateHarness(); Assert.Equal(2, (await h.Service.AssignAsync(10, Assign(2))).AssignedStaff!.Id);
        Assert.Empty(await Db.Set<SupportContactGrant>().ToListAsync());
    }

    public static TheoryData<ConversationStatus, string, string?, bool, string?> StatusTransitions => new()
    {
        { ConversationStatus.Pending, "OPEN", null, false, null },
        { ConversationStatus.InProgress, "OPEN", null, false, null },
        { ConversationStatus.Pending, "RESOLVED", null, true, "RESOLVED" },
        { ConversationStatus.Pending, "CLOSED", null, true, "CLOSED" },
        { ConversationStatus.Resolved, "OPEN", " reopen ", true, "REOPENED" },
        { ConversationStatus.Resolved, "RESOLVED", null, false, null },
        { ConversationStatus.Resolved, "CLOSED", null, true, "CLOSED" },
        { ConversationStatus.Closed, "OPEN", " reopen ", true, "REOPENED" },
        { ConversationStatus.Closed, "CLOSED", null, false, null }
    };
    [Theory][MemberData(nameof(StatusTransitions))]
    public async Task AdministrativeStatusMatrixPreservesAssignmentAndCorrectEvents(ConversationStatus old, string next, string? reason, bool changed, string? eventType)
    {
        await Actor(["ADMIN"]); await Target(status: UserStatus.Inactive); await Ticket(old, 2); using var h = CreateHarness();
        var r = await h.Service.ChangeStatusAsync(10, Status(next, reason: reason));
        Assert.Equal(changed ? 8 : 7, r.Version); Assert.Equal(next, r.Status); Assert.Equal(2, r.AssignedStaff!.Id); Assert.Equal(Old, r.AssignedAt);
        var c = await Row(); Assert.Equal(changed ? SupportStatusContract.ToStored(next, 2) : old, c.Status);
        if (changed)
        {
            await Event(eventType!, SupportStatusContract.ToApi(old), next, 2, 2);
            Assert.Equal(next == "RESOLVED" ? r.UpdatedAt : next == "OPEN" ? null : old == ConversationStatus.Resolved ? Old : null, r.ResolvedAt);
            Assert.Equal(next == "CLOSED" ? r.UpdatedAt : null, r.ClosedAt);
        }
        else { await Unchanged(); Assert.Equal(Old, r.UpdatedAt); Assert.Equal(old == ConversationStatus.Closed ? Old : null, r.ClosedAt); }
        Assert.Equal(1, h.Stage.Saves); Privacy(r);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task ReopenMapsOpenByExistingAssignee(bool assigned)
    {
        await Actor(["ADMIN"]); await Ticket(ConversationStatus.Closed, assigned ? 1 : null); using var h = CreateHarness();
        await h.Service.ChangeStatusAsync(10, Status("OPEN", reason: "approved"));
        Assert.Equal(assigned ? ConversationStatus.InProgress : ConversationStatus.Pending, (await Row()).Status);
    }
    [Fact]
    public async Task ClosedToResolvedIsConflict()
    {
        await Actor(["ADMIN"]); await Ticket(ConversationStatus.Closed); using var h = CreateHarness();
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.ChangeStatusAsync(10, Status("RESOLVED"))); await Unchanged();
    }
    [Theory][InlineData(null)][InlineData("")][InlineData("   ")]
    public async Task AdministrativeReopenRequiresNonblankReason(string? reason)
    {
        await Actor(["ADMIN"]); await Ticket(ConversationStatus.Closed); using var h = CreateHarness();
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.ChangeStatusAsync(10, Status("OPEN", reason: reason))); await Unchanged();
    }
    [Theory][InlineData(null, "CLOSED", false)][InlineData(2, "CLOSED", false)][InlineData(1, "CLOSED", true)]
    [InlineData(1, "RESOLVED", true)][InlineData(null, "OPEN", false)][InlineData(2, "OPEN", false)][InlineData(1, "OPEN", true)]
    public async Task NonManagingStaffNeedsCurrentAssignmentEvenForNoOp(int? assignee, string next, bool allowed)
    {
        await Actor(["STAFF"], [Permissions.ManageGeneralSupport]); await Target(); await Ticket(ConversationStatus.InProgress, assignee);
        using var h = CreateHarness();
        if (allowed) await h.Service.ChangeStatusAsync(10, Status(next));
        else { await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.ChangeStatusAsync(10, Status(next))); await Unchanged(); }
        Assert.Equal(assignee, (await Row()).AssignedStaffId);
    }
    [Fact]
    public async Task AssignedReplyOnlyStaffCannotAdministrativeReopen()
    {
        await Actor(["STAFF"], [Permissions.ManageGeneralSupport]); await Ticket(ConversationStatus.Resolved, 1); using var h = CreateHarness();
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.ChangeStatusAsync(10, Status("OPEN", reason: "reason"))); await Unchanged();
    }
    [Fact]
    public async Task ScopedOwnerCanReopenWithoutBeingAssigned()
    {
        await Actor(["OWNER", "STAFF"], [Permissions.ManageSupport]); await Ticket(ConversationStatus.Closed, venue: 7);
        await Grant(100, venue: 7); Ownership.Venues[7] = new(7, 1); using var h = CreateHarness();
        var r = await h.Service.ChangeStatusAsync(10, Status("OPEN", reason: " reason ")); Assert.Null(r.AssignedStaff);
        await Event("REOPENED", "CLOSED", "OPEN", null, null); Assert.Equal("reason", (await Db.Set<SupportConversationEvent>().SingleAsync()).Note);
    }

    [Theory][InlineData(null)][InlineData(-1L)]
    public async Task MandatoryExpectedVersionIsCheckedInServiceForEveryOperation(long? version)
    {
        using var h = CreateHarness();
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.AssignAsync(10, Assign(version: version)));
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.ClaimAsync(10, new() { ExpectedVersion = version }));
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.ChangeStatusAsync(10, Status(version: version)));
        Assert.Empty(h.Connection.Transactions);
    }
    [Theory][InlineData(false, false)][InlineData(false, true)][InlineData(true, false)][InlineData(true, true)]
    public async Task StaleVersionConflictsIncludingNoOp(bool status, bool noOp)
    {
        await Actor(["ADMIN"]); await Ticket(assignee: noOp ? 1 : null); using var h = CreateHarness();
        await Assert.ThrowsAsync<ConflictException>(() => status ? h.Service.ChangeStatusAsync(10, Status(noOp ? "OPEN" : "CLOSED", 6)) : h.Service.AssignAsync(10, Assign(version: 6)));
        await Unchanged(); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task OverflowConflictsBeforeStagingButNoOpAtMaximumRemainsValid(bool status)
    {
        await Actor(["ADMIN"]); await Ticket(version: long.MaxValue); using var h = CreateHarness();
        await Assert.ThrowsAsync<ConflictException>(() => status ? h.Service.ChangeStatusAsync(10, Status(version: long.MaxValue)) : h.Service.AssignAsync(10, Assign(version: long.MaxValue)));
        await Unchanged(long.MaxValue); Assert.Equal(0, h.Stage.Saves);
        Assert.Equal(long.MaxValue, (await h.Service.ChangeStatusAsync(10, Status("OPEN", long.MaxValue))).Version);
    }
    [Theory][InlineData(-1, ConversationStatus.Pending)][InlineData(7, (ConversationStatus)99)]
    public async Task InvalidPersistedVersionOrStatusFailsClosed(long version, ConversationStatus status)
    {
        await Actor(["ADMIN"]); await Ticket(status, version: version); using var h = CreateHarness();
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.AssignAsync(10, Assign()));
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.ChangeStatusAsync(10, Status()));
        await Unchanged(version); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData("MISSING")][InlineData("INACTIVE")][InlineData("UNAUTHENTICATED")][InlineData("DUPLICATE_ID")][InlineData("USER")]
    public async Task ActorCannotUseClaimsOrAssignmentAsAuthority(string kind)
    {
        if (kind != "MISSING") await Actor(kind == "USER" ? ["USER"] : ["ADMIN"], status: kind == "INACTIVE" ? UserStatus.Inactive : UserStatus.Active);
        await Ticket(assignee: 1);
        if (kind == "UNAUTHENTICATED") http.HttpContext!.User = new(new ClaimsIdentity());
        if (kind == "DUPLICATE_ID") http.HttpContext!.User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1"), new Claim(ClaimTypes.NameIdentifier, "1")], "offline"));
        using var h = CreateHarness(); var ex = await Record.ExceptionAsync(() => h.Service.AssignAsync(10, Assign()));
        if (kind is "UNAUTHENTICATED" or "DUPLICATE_ID") Assert.IsType<SupportAuthenticationRequiredException>(ex); else Assert.IsType<SupportAccessDeniedException>(ex);
        await Unchanged();
    }
    [Theory][InlineData("DROP_EVENT")][InlineData("DUP_EVENT")][InlineData("EVENT_ACTOR")][InlineData("CHANGE_CUSTOMER")][InlineData("EXTRA_MESSAGE")]
    public async Task IncompleteAggregateIsRejectedBeforeSave(string fault)
    {
        await Actor(["ADMIN"]); await Ticket(); using var h = CreateHarness(); h.Store.Fault = fault;
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.AssignAsync(10, Assign()));
        await Unchanged(); Assert.Equal(0, h.Stage.Saves); Assert.Empty(h.Stage.ChangeTracker.Entries());
    }
    [Theory][InlineData("GRANT")][InlineData("OWNERSHIP")][InlineData("PERMISSION")][InlineData("ACTOR")]
    public async Task FinalRecheckRejectsRevokedActorAuthority(string change)
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]); await Ticket(venue: 7); await Grant(100, venue: 7); Ownership.Venues[7] = new(7, 1);
        using var h = CreateHarness(); h.Store.AfterEvent = () => Revoke(change);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.AssignAsync(10, Assign())); await Unchanged(); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData("GRANT")][InlineData("OWNERSHIP")][InlineData("PERMISSION")][InlineData("ACTOR")]
    public async Task StatusRechecksOriginalOperationAuthorityBeforeSave(string change)
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]); await Ticket(venue: 7); await Grant(100, venue: 7); Ownership.Venues[7] = new(7, 1);
        using var h = CreateHarness(); h.Store.AfterEvent = () => Revoke(change);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.ChangeStatusAsync(10, Status())); await Unchanged(); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData("EXACT", true)][InlineData("VENUE", false)][InlineData("CUSTOMER", false)][InlineData("ABSENT", false)]
    public async Task ScopedTargetNeedsItsOwnExactGrant(string match, bool allowed)
    {
        await Actor(["ADMIN"]); await Target(permissions: [Permissions.ManageSupport]); await Ticket(venue: 7);
        if (match != "ABSENT") await Grant(match == "CUSTOMER" ? 101 : 100, venue: match == "VENUE" ? 8 : 7, op: 2);
        using var h = CreateHarness();
        if (allowed) Assert.Equal(2, (await h.Service.AssignAsync(10, Assign(2))).AssignedStaff!.Id);
        else { await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.AssignAsync(10, Assign(2))); await Unchanged(); }
    }
    [Theory][InlineData("VENUE", true)][InlineData("VENUE", false)][InlineData("CREATOR", true)][InlineData("CREATOR", false)]
    [InlineData("ASSOCIATED", true)][InlineData("ASSOCIATED", false)]
    public async Task OwnerTargetMustIndependentlyOwnResourceEvenWhenActorIsAdmin(string kind, bool owns)
    {
        await Actor(["ADMIN"]); await Target(["OWNER", "STAFF"], [Permissions.ManageSupport]);
        await Ticket(venue: kind == "VENUE" ? 7 : null, tournament: kind == "VENUE" ? null : 9);
        await Grant(100, venue: kind == "VENUE" ? 7 : null, tournament: kind == "VENUE" ? null : 9, op: 2);
        Ownership.Venues[7] = new(7, owns ? 2 : 99);
        Ownership.Tournaments[9] = new(9, kind == "CREATOR" && owns ? 2 : 99, 7, kind == "ASSOCIATED" && owns ? 2 : 99);
        using var h = CreateHarness();
        if (owns) Assert.Equal(2, (await h.Service.AssignAsync(10, Assign(2))).AssignedStaff!.Id);
        else { await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.AssignAsync(10, Assign(2))); await Unchanged(); }
    }
    [Theory][InlineData("INACTIVE")][InlineData("VIEW_ONLY")][InlineData("REVOKED_GRANT")]
    public async Task SameAssigneeCannotSkipTargetAuthorization(string change)
    {
        await Actor(["ADMIN"]);
        await Target(permissions: change == "VIEW_ONLY" ? [Permissions.ViewGeneralSupport] : change == "REVOKED_GRANT" ? [Permissions.ManageSupport] : null,
            status: change == "INACTIVE" ? UserStatus.Inactive : UserStatus.Active);
        await Ticket(assignee: 2, venue: change == "REVOKED_GRANT" ? 7 : null); using var h = CreateHarness();
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.AssignAsync(10, Assign(2))); await Unchanged(); Assert.Equal(0, h.Stage.Saves);
    }
    [Fact]
    public async Task AssignedViewOnlyCannotPerformStatusNoOpAndForgedRoleClaimIsIgnored()
    {
        await Actor(["STAFF"], [Permissions.ViewGeneralSupport]); await Ticket(assignee: 1);
        ((ClaimsIdentity)http.HttpContext!.User.Identity!).AddClaim(new Claim(ClaimTypes.Role, "ADMIN"));
        using var h = CreateHarness(); await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.ChangeStatusAsync(10, Status("OPEN"))); await Unchanged();
    }
    [Fact]
    public async Task FinalStatusCheckDoesNotTreatAdministrativeCloseAsCustomerClosedDenial()
    {
        await Actor(["STAFF"], [Permissions.ManageGeneralSupport]); await Ticket(assignee: 1); using var h = CreateHarness();
        Assert.Equal("CLOSED", (await h.Service.ChangeStatusAsync(10, Status())).Status);
        await Event("CLOSED", "OPEN", "CLOSED", 1, 1);
    }
    [Theory][InlineData("TARGET_GRANT")][InlineData("TARGET_OWNERSHIP")]
    public async Task TargetScopeIsRecheckedAfterEventAndBeforeSave(string change)
    {
        await Actor(["ADMIN"]); await Target(["OWNER"], [Permissions.ManageSupport]); await Ticket(venue: 7);
        await Grant(100, venue: 7, op: 2); Ownership.Venues[7] = new(7, 2); using var h = CreateHarness();
        h.Store.AfterEvent = () =>
        {
            if (change == "TARGET_GRANT") { Db.RemoveRange(Db.Set<SupportContactGrant>()); Db.SaveChanges(); Db.ChangeTracker.Clear(); }
            else Ownership.Venues[7] = new(7, 99);
        };
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.AssignAsync(10, Assign(2))); await Unchanged(); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData("TARGET_STATUS")][InlineData("TARGET_PERMISSION")]
    public async Task FinalRecheckRejectsRevokedTargetAuthority(string change)
    {
        await Actor(["ADMIN"]); await Target(); await Ticket(); using var h = CreateHarness();
        h.Store.AfterEvent = () =>
        {
            if (change == "TARGET_STATUS") Db.Users.Single(u => u.Id == 2).Status = UserStatus.Inactive;
            else Db.RolePermissions.RemoveRange(Db.RolePermissions.Where(p => p.Role.Name == "TARGET_CAPABILITY"));
            Db.SaveChanges(); Db.ChangeTracker.Clear();
        };
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.AssignAsync(10, Assign(2))); await Unchanged(); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData(1213)][InlineData(1205)]
    public async Task RetryUsesFreshRowsAndUnchangedClientVersion(int code)
    {
        await Actor(["ADMIN"]); await Ticket(); using var h = CreateHarness(); var calls = 0;
        h.Stage.SaveFailure = () => ++calls == 1 ? SupportRecordingDb.Mysql(code) : null;
        var r = await h.Service.AssignAsync(10, Assign()); Assert.Equal(8, r.Version); Assert.Equal(2, h.Store.Locked.Count);
        Assert.NotSame(h.Store.Locked[0], h.Store.Locked[1]); Assert.Equal(2, h.Stage.Saves); Assert.Equal(1, h.PersistCalls);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "LOCK", "SAVE", "ROLLBACK", "DISPOSE", "BEGIN:ReadCommitted", "LOCK", "SAVE", "COMMIT", "DISPOSE" }, h.Connection.Log);
        await Event("ASSIGNED", "OPEN", "OPEN", null, 1);
    }
    [Theory][InlineData("GRANT")][InlineData("OWNERSHIP")][InlineData("PERMISSION")][InlineData("ACTOR")]
    public async Task RetryReloadsAuthorizationInsteadOfReusingCapabilities(string change)
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]); await Ticket(venue: 7); await Grant(100, venue: 7); Ownership.Venues[7] = new(7, 1);
        using var h = CreateHarness(); h.Stage.SaveFailure = () => { Revoke(change); return SupportRecordingDb.Mysql(1213); };
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.AssignAsync(10, Assign())); Assert.Equal(1, h.Stage.Saves); await Unchanged();
    }
    [Fact]
    public async Task ConcurrentReplyOrStatusVersionAdvanceIsNotAdoptedOnRetry()
    {
        await Actor(["ADMIN"]); await Ticket(); using var h = CreateHarness();
        h.Stage.SaveFailure = () => { Db.Conversations.Single().Version = 8; Db.SaveChanges(); Db.ChangeTracker.Clear(); return SupportRecordingDb.Mysql(1213); };
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.AssignAsync(10, Assign()));
        Assert.Equal(1, h.Stage.Saves); Assert.Equal(2, h.Store.Locked.Count); await Unchanged(8);
    }
    [Theory][InlineData(1213)][InlineData(1205)]
    public async Task RetryIsLimitedToThreeAttempts(int code)
    {
        await Actor(["ADMIN"]); await Ticket(); using var h = CreateHarness(); h.Stage.SaveFailure = () => SupportRecordingDb.Mysql(code);
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => h.Service.AssignAsync(10, Assign()));
        Assert.Equal(3, h.Stage.Saves); Assert.Equal(3, h.Store.Locked.Count); await Unchanged();
    }
    [Theory][InlineData("FORBIDDEN")][InlineData("VERSION")][InlineData("1062")][InlineData("1045")]
    public async Task BusinessAndOtherProviderFailuresAreNeverRetried(string kind)
    {
        await Actor(["ADMIN"]); await Ticket(); using var h = CreateHarness();
        if (kind == "FORBIDDEN") h.Store.AfterEvent = () => throw new SupportAccessDeniedException();
        else if (kind == "VERSION") h.Store.AfterEvent = () => throw new ConflictException("synthetic version conflict");
        else h.Stage.SaveFailure = () => SupportRecordingDb.Mysql(int.Parse(kind));
        Assert.NotNull(await Record.ExceptionAsync(() => h.Service.AssignAsync(10, Assign())));
        Assert.Single(h.Connection.Transactions); await Unchanged(); Assert.Empty(h.Stage.ChangeTracker.Entries());
    }
    [Theory][InlineData(true)][InlineData(false)]
    public async Task UncertainCommitAndUnconfirmedRollbackQuarantineTheScope(bool commit)
    {
        await Actor(["ADMIN"]); await Ticket(); using var h = CreateHarness();
        if (commit) h.Connection.CommitFailure = SupportRecordingDb.Mysql(1213);
        else { h.Stage.SaveFailure = () => SupportRecordingDb.Mysql(1213); h.Connection.RollbackFailure = new InvalidOperationException("synthetic rollback failure"); }
        var error = await Record.ExceptionAsync(() => h.Service.AssignAsync(10, Assign()));
        if (commit) Assert.IsType<SupportCommitOutcomeUnknownException>(error); else Assert.IsType<SupportTransactionUnavailableException>(error);
        h.Connection.CommitFailure = null; h.Connection.RollbackFailure = null; h.Stage.SaveFailure = null;
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => h.Service.AssignAsync(10, Assign())); Assert.Single(h.Store.Locked);
        // Do not construct a new runner: quarantine is runner-local; production must discard the scope.
    }
    [Fact]
    public async Task SequentialAssignmentAndStatusDoNotDoubleIncrementAndRejectOldVersions()
    {
        await Actor(["ADMIN"]); await Ticket(); using var h = CreateHarness();
        Assert.Equal(8, (await h.Service.AssignAsync(10, Assign())).Version);
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.ChangeStatusAsync(10, Status()));
        Assert.Equal(9, (await h.Service.ChangeStatusAsync(10, Status(version: 8))).Version);
        Assert.Equal(2, await Db.Set<SupportConversationEvent>().CountAsync()); Assert.Equal(2, h.Stage.Saves);
    }
    [Fact]
    public async Task MissingConversationAndInvalidRequestNeverSave()
    {
        await Actor(["ADMIN"]); Login(); using var h = CreateHarness();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => h.Service.AssignAsync(10, Assign()));
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.AssignAsync(0, Assign()));
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.AssignAsync(10, Assign(0)));
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.AssignAsync(10, Assign(reason: new string('x', 501))));
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.ChangeStatusAsync(10, Status("open")));
        Assert.Equal(0, h.Stage.Saves);
    }
    [Fact]
    public async Task NotesAreBoundedByWriterAndRequestsValidatedBeforeTrim()
    {
        await Actor(["ADMIN"]); await Target(); await Ticket(assignee: 1); using var h = CreateHarness();
        await h.Service.AssignAsync(10, Assign(2, reason: new string('x', 500)));
        Assert.Equal(500, (await Db.Set<SupportConversationEvent>().SingleAsync()).Note!.Length);
    }
    [Fact]
    public async Task ActualCanonicalAndLegacyActionsShareServiceAndReturnSafe200Or204()
    {
        await Actor(["ADMIN"]); await Ticket(); using var h = CreateHarness(); var canonical = new SupportAdministrationController(h.Service);
        var response = Assert.IsType<OkObjectResult>((await canonical.Assign(10, Assign(), default)).Result);
        Privacy(Assert.IsType<SupportConversationResponse>(response.Value)); Assert.Equal(200, response.StatusCode);
        var legacy = new SupportChatController(h.Service, null!, null!, null!) { ControllerContext = new() { HttpContext = http.HttpContext! } };
        Assert.IsType<NoContentResult>(await legacy.AssignConversation(10, new() { ExpectedVersion = 8 }));
        Assert.IsType<NoContentResult>(await legacy.UpdateConversationStatus(10, new() { Status = ConversationStatus.Closed, ExpectedVersion = 8 }));
        Assert.Equal(9, (await Row()).Version);
        var reopened = Assert.IsType<OkObjectResult>((await canonical.Status(10, Status("OPEN", 9, "reason"), default)).Result);
        Assert.Equal(10, Assert.IsType<SupportConversationResponse>(reopened.Value).Version);
    }
    [Theory][InlineData(ConversationStatus.Pending)][InlineData(ConversationStatus.InProgress)]
    public async Task LegacyNumericOpenValuesMapToSameNoOp(ConversationStatus value)
    {
        await Actor(["ADMIN"]); await Ticket(); using var h = CreateHarness();
        var legacy = new SupportChatController(h.Service, null!, null!, null!) { ControllerContext = new() { HttpContext = http.HttpContext! } };
        Assert.IsType<NoContentResult>(await legacy.UpdateConversationStatus(10, new() { Status = value, ExpectedVersion = 7 }));
        await Unchanged(); Assert.Equal(ConversationStatus.Pending, (await Row()).Status);
        await Assert.ThrowsAsync<ArgumentException>(() => legacy.UpdateConversationStatus(10, new() { Status = (ConversationStatus)99, ExpectedVersion = 7 }));
    }
    [Fact]
    public void MandatoryContractsRejectMissingNegativeUndefinedAndMalformedVersions()
    {
        static bool Valid(object value) => Validator.TryValidateObject(value, new(value), [], true);
        Assert.False(Valid(new ClaimSupportConversationRequest())); Assert.False(Valid(new ClaimSupportConversationRequest { ExpectedVersion = -1 }));
        Assert.False(Valid(new UpdateStatusRequest { ExpectedVersion = 7 }));
        Assert.False(Valid(new UpdateStatusRequest { ExpectedVersion = 7, Status = (ConversationStatus)99 }));
        Assert.False(Valid(Assign(version: null))); Assert.False(Valid(Status(version: -1)));
        Assert.False(Valid(Assign(reason: new string(' ', 501))));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ClaimSupportConversationRequest>("{\"ExpectedVersion\":\"bad\"}"));
        Assert.Null(typeof(ClaimSupportConversationRequest).GetProperty("StaffId")); Assert.Null(typeof(ClaimSupportConversationRequest).GetProperty("ActorId"));
    }
    [Fact]
    public void RoutesAreAuthenticatedFilteredNoncollidingAndOldMutationTypesAreGone()
    {
        Assert.NotNull(typeof(SupportAdministrationController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.Equal(typeof(SupportExceptionFilter), typeof(SupportAdministrationController).GetCustomAttribute<ServiceFilterAttribute>()!.ServiceType);
        Assert.NotNull(typeof(SupportChatController).GetCustomAttribute<AuthorizeAttribute>());
        foreach (var name in new[] { "AssignConversation", "UpdateConversationStatus" })
        {
            var method = typeof(SupportChatController).GetMethod(name)!;
            Assert.Null(method.GetCustomAttribute<AuthorizeAttribute>());
            Assert.Equal(typeof(SupportExceptionFilter), method.GetCustomAttribute<ServiceFilterAttribute>()!.ServiceType);
        }
        var controllers = new[] { typeof(SupportAdministrationController), typeof(SupportChatController), typeof(SupportReadController), typeof(SupportCreationController), typeof(SupportReplyController) };
        var routes = controllers.SelectMany(t => t.GetMethods()).SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>())
            .SelectMany(a => a.HttpMethods.Select(v => v + ":" + a.Template)).ToArray();
        Assert.Equal(routes.Length, routes.Distinct().Count());
        foreach (var path in new[] { "PUT:api/staff/support/conversations/{id}/assign", "PUT:api/staff/support/conversations/{id}/status", "POST:api/staff/conversations/{id}/assign", "PATCH:api/staff/conversations/{id}/status" }) Assert.Contains(path, routes);
        Assert.DoesNotContain(routes, r => r.Contains("contact-grants"));
        Assert.Null(typeof(SupportChatController).Assembly.GetType("SportHub.API.Services.SupportChatService"));
        Assert.Null(typeof(SupportChatController).Assembly.GetType("SportHub.API.Services.Interfaces.ISupportChatService"));
        Assert.All(typeof(ISupportConversationAdminService).GetMethods().SelectMany(m => m.GetParameters()), p => Assert.DoesNotContain(p.Name!, new[] { "actorId", "permissions", "role" }));
    }
    [Fact]
    public void RegistrationResolvesScopedInfrastructureWithoutStartup()
    {
        var services = new ServiceCollection(); services.AddLogging(); services.AddOptions();
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddSupportInfrastructure(); services.AddSupportAdministration();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope(); Assert.IsType<SupportConversationAdminService>(scope.ServiceProvider.GetRequiredService<ISupportConversationAdminService>());
        Assert.Same(scope.ServiceProvider.GetRequiredService<SupportTransaction>(), scope.ServiceProvider.GetRequiredService<SupportTransaction>());
    }
    private void Revoke(string change)
    {
        if (change == "GRANT") Db.RemoveRange(Db.Set<SupportContactGrant>());
        if (change == "OWNERSHIP") Ownership.Venues[7] = new(7, 99);
        if (change == "PERMISSION") Db.RolePermissions.RemoveRange(Db.RolePermissions);
        if (change == "ACTOR") Db.Users.Single(u => u.Id == 1).Status = UserStatus.Inactive;
        Db.SaveChanges(); Db.ChangeTracker.Clear(); // Synthetic other administrative commit, never production I/O.
    }
    private sealed class Harness : IDisposable
    {
        public readonly SupportRecordingConnection Connection = new();
        public readonly SupportRecordingDb Stage;
        public readonly Store Store;
        public readonly SupportConversationAdminService Service;
        public int PersistCalls;
        public Harness(AppDbContext backend, ISupportAccessPolicy policy, IHttpContextAccessor http)
        {
            Stage = new(Connection); Stage.Users = backend.Users; // Test-only query seam; production has ONE scoped context.
            Store = new(Stage, backend, Connection); var actor = new SupportActorContext(http, backend); var clock = new Clock();
            Service = new(Stage, actor, policy, Store, new SupportEventWriter(actor, Store, clock, Stage), new SupportTransaction(Stage));
            Stage.SaveImplementation = async token =>
            {
                var entry = Stage.ChangeTracker.Entries<Conversation>().Single();
                Assert.Empty(Stage.ChangeTracker.Entries<Message>());
                var events = Stage.ChangeTracker.Entries<SupportConversationEvent>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToArray();
                var state = entry.State; var original = entry.Property(c => c.Version).OriginalValue;
                backend.Attach(entry.Entity); backend.Entry(entry.Entity).State = state; backend.Entry(entry.Entity).Property(c => c.Version).OriginalValue = original;
                backend.AddRange(events); PersistCalls++; var count = await backend.SaveChangesAsync(token); backend.ChangeTracker.Clear(); return count;
            };
        }
        public void Dispose() { Stage.Dispose(); Connection.Dispose(); }
    }
    private sealed class Store(AppDbContext stage, AppDbContext backend, SupportRecordingConnection connection) : ISupportWorkflowStore
    {
        private readonly SupportWorkflowStore inner = new(stage);
        public readonly List<Conversation> Locked = [];
        public Action? AfterEvent; public string? Fault;
        public IQueryable<Conversation> Conversations => backend.Conversations.AsNoTracking();
        public IQueryable<Message> PublicMessages => inner.PublicMessages;
        public IQueryable<SupportConversationEvent> Events => inner.Events;
        public IQueryable<SupportContactGrant> Grants => backend.Set<SupportContactGrant>().AsNoTracking();
        public async Task<Conversation?> LockConversationAsync(int id, CancellationToken token = default)
        {
            Assert.NotNull(stage.Database.CurrentTransaction); Assert.Empty(stage.ChangeTracker.Entries()); connection.Log.Add("LOCK");
            var c = await backend.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, token);
            if (c != null) { stage.Attach(c); Locked.Add(c); } return c;
        }
        public void StageEvent(SupportConversationEvent e)
        {
            if (Fault != "DROP_EVENT") inner.StageEvent(e);
            if (Fault == "DUP_EVENT") inner.StageEvent(new() { ConversationId = e.ConversationId, EventType = e.EventType, NewStatus = e.NewStatus });
            if (Fault == "EVENT_ACTOR") e.ActorUserId = 100;
            if (Fault == "CHANGE_CUSTOMER") stage.ChangeTracker.Entries<Conversation>().Single().Entity.CustomerId = 101;
            if (Fault == "EXTRA_MESSAGE") inner.StageMessage(new() { ConversationId = e.ConversationId, SenderId = 1, Content = "unexpected" });
            AfterEvent?.Invoke();
        }
        public void StageConversation(Conversation c) => throw new InvalidOperationException("Never stage a persisted conversation.");
        public void StageMessage(Message m) => throw new InvalidOperationException("No message in administrative mutations.");
        public void StageGrant(SupportContactGrant g) => throw new InvalidOperationException("No grant writes in N3.3.4A.");
        public void StageGrantRemoval(SupportContactGrant g) => throw new InvalidOperationException("No grant writes in N3.3.4A.");
    }
    private sealed class Clock : TimeProvider
    {
        private long reads;
        public override DateTimeOffset GetUtcNow() => new(new DateTime(2026, 11, 24, 12, 0, 0, DateTimeKind.Utc).AddTicks(10 * Interlocked.Increment(ref reads)));
    }
}
