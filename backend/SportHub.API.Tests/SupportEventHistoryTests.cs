using System.Linq.Expressions;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Data.ReadModels;
using SportHub.API.DTOs.Support;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Exceptions;
using SportHub.API.Helpers;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;
using Xunit.Abstractions;

namespace SportHub.API.Tests;

// InMemory behavior and actual-expression MySQL ToQueryString only. No server, SQL
// execution, HTTP host or claim of relational snapshot/atomicity acceptance.
public sealed class SupportEventHistoryTests(ITestOutputHelper output) : SupportPolicyFixture(queryOwnership: true)
{
    private readonly HttpContextAccessor http = new() { HttpContext = new DefaultHttpContext() };
    private static readonly DateTime Time = new(2026, 11, 25, 12, 0, 0, DateTimeKind.Utc);
    private void Login(int id = 100) => http.HttpContext!.User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "offline"));
    private SupportEventHistoryService Service(ISupportActorContext? actor = null) => new(Db, actor ?? new SupportActorContext(http, Db), Policy);
    private async Task Ticket(int customer = 100, int? venue = null, int? tournament = null, int? assigned = null)
    {
        Db.Conversations.Add(new() { Id = 10, CustomerId = customer, VenueId = venue, TournamentId = tournament,
            AssignedStaffId = assigned, Version = 900, Status = ConversationStatus.Closed, UpdatedAt = Time.AddDays(1), LastMessageAt = Time.AddDays(-1) });
        await Save(); Login();
    }
    private async Task HistoricalActor(bool profile = true, UserStatus status = UserStatus.Inactive)
    {
        Db.Users.Add(new() { Id = 2, Username = "must-not-fallback@example.invalid", Email = "private@example.invalid", Status = status,
            Profile = profile ? new() { FullName = "Current display", Phone = "private-phone", AvatarUrl = "private-avatar" } : null }); await Save();
    }
    private async Task AddEvent(int id = 11, string type = "CREATED", string? old = null, string next = "OPEN", int? before = null,
        int? after = null, string? note = "private administrative reason", int conversation = 10, int actor = 2, DateTime? time = null)
    {
        Db.Set<SupportConversationEvent>().Add(new() { Id = id, ConversationId = conversation, ActorUserId = actor, EventType = type,
            OldStatus = old, NewStatus = next, OldAssigneeId = before, NewAssigneeId = after, Note = note, CreatedAt = time ?? Time }); await Save();
    }
    private async Task<string> Snapshot() => JsonSerializer.Serialize(new
    {
        Conversations = await Db.Conversations.AsNoTracking().OrderBy(c => c.Id).Select(c => new { c.Id, c.CustomerId, c.Version, c.Status,
            c.AssignedStaffId, c.AssignedAt, c.ResolvedAt, c.ClosedAt, c.UpdatedAt, c.LastMessageAt, c.Subject, c.VenueId, c.TournamentId, c.InitiatedByUserId, c.CreatedAt }).ToListAsync(),
        Events = await Db.Set<SupportConversationEvent>().AsNoTracking().OrderBy(e => e.Id).ToListAsync(), Messages = await Db.Messages.CountAsync()
    });
    private static void PrivateFieldsAbsent(object result)
    {
        var json = JsonSerializer.Serialize(result);
        foreach (var word in new[] { "Username", "Email", "Phone", "PasswordHash", "Roles", "Permissions", "AvatarUrl", "ContactGrant", "private@example", "must-not-fallback", "private-phone", "private-avatar" })
            Assert.DoesNotContain(word, json);
    }
    [Fact]
    public async Task CustomerReadsPersistedHistoryWithNullNoteAndNoStateChanges()
    {
        await Ticket(); await HistoricalActor(); await AddEvent(); var snapshot = await Snapshot(); var page = await Service().ReadAsync(10);
        var e = Assert.Single(page.Content); Assert.Null(e.Note); Assert.Equal(2, e.ActorUserId); Assert.Equal("Current display", e.ActorDisplayName);
        Assert.Equal(11, e.Id); Assert.Equal(10, e.ConversationId); Assert.Equal("CREATED", e.EventType); Assert.Null(e.OldStatus); Assert.Equal("OPEN", e.NewStatus);
        Assert.Equal(0, page.Number); Assert.Equal(30, page.Size); Assert.Equal(1, page.TotalElements); Assert.Equal(1, page.TotalPages);
        Assert.True(page.First); Assert.True(page.Last); Assert.False(page.Empty); Assert.Equal(Time, e.CreatedAt); Assert.Equal(DateTimeKind.Utc, e.CreatedAt.Kind);
        Assert.Equal(snapshot, await Snapshot()); Assert.Empty(Db.ChangeTracker.Entries()); PrivateFieldsAbsent(page);
    }
    [Theory][InlineData("ADMIN")][InlineData("STAFF")][InlineData("OWNER")][InlineData("OWNER,STAFF,ADMIN")]
    public async Task ActualCustomerRelationshipOverridesEveryOperatorRole(string roles)
    {
        await Actor(roles.Split(','), [Permissions.ManageGeneralSupport, Permissions.ManageSupport]); await Ticket(customer: 1); await AddEvent(); Login(1);
        Assert.Null(Assert.Single((await Service().ReadAsync(10)).Content).Note);
    }
    [Theory][InlineData("ADMIN", "")][InlineData("STAFF", "VIEW_GENERAL_SUPPORT")][InlineData("STAFF", "MANAGE_GENERAL_SUPPORT")]
    [InlineData("OWNER,STAFF", "VIEW_GENERAL_SUPPORT")]
    public async Task AuthorizedNoncustomerViewIsEnoughToReadStoredNotes(string roles, string permission)
    {
        await Actor(roles.Split(','), permission == "" ? [] : [permission]); await Ticket(); await AddEvent(); Login(1);
        var page = await Service().ReadAsync(10); Assert.Equal("private administrative reason", Assert.Single(page.Content).Note); PrivateFieldsAbsent(page);
    }
    [Theory][InlineData("MISSING_ID")][InlineData("BAD_ID")][InlineData("DUPLICATE_ID")][InlineData("ANONYMOUS")]
    public async Task InvalidPrincipalCannotRead(string kind)
    {
        await Ticket(); await AddEvent(); http.HttpContext!.User = kind switch
        {
            "BAD_ID" => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "bad")], "offline")),
            "DUPLICATE_ID" => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "100"), new Claim(ClaimTypes.NameIdentifier, "100")], "offline")),
            "MISSING_ID" => new(new ClaimsIdentity([new Claim(ClaimTypes.Role, "ADMIN")], "offline")),
            _ => new(new ClaimsIdentity())
        };
        await Assert.ThrowsAsync<SupportAuthenticationRequiredException>(() => Service().ReadAsync(10));
    }
    [Theory][InlineData("CUSTOMER")][InlineData("ADMIN")][InlineData("MISSING")]
    public async Task BackendInactiveOrMissingRequesterIsDenied(string caller)
    {
        if (caller == "ADMIN") await Actor(["ADMIN"], status: UserStatus.Inactive);
        await Ticket(); await AddEvent();
        if (caller == "CUSTOMER") { Db.Users.Single(u => u.Id == 100).Status = UserStatus.Inactive; await Save(); }
        Login(caller == "CUSTOMER" ? 100 : caller == "ADMIN" ? 1 : 999);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().ReadAsync(10));
    }
    [Fact]
    public async Task EventActorIdentityAndAssignmentNeverGrantVisibility()
    {
        await Ticket(customer: 101, assigned: 100); await AddEvent(actor: 100);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().ReadAsync(10));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().ReadAsync(999)); // Established 403/404 contract.
    }
    [Theory][InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", false)][InlineData("STAFF", "VIEW_SUPPORT", true)]
    [InlineData("OWNER", "VIEW_SUPPORT", true)][InlineData("OWNER,STAFF", "MANAGE_GENERAL_SUPPORT", true)]
    public async Task ScopedAccessNeedsExactGrantAndOwnerOwnership(string roles, string permission, bool grant)
    {
        await Actor(roles.Split(','), [permission]); await Ticket(venue: 7, assigned: 1); await AddEvent();
        if (grant) await Grant(100, venue: 8); Login(1);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().ReadAsync(10));
    }
    [Theory][InlineData("VENUE")][InlineData("CREATOR")][InlineData("ASSOCIATED")]
    public async Task OwnerViewUsesCurrentOwnedResource(string kind)
    {
        await Actor(["OWNER", "STAFF"], [Permissions.ViewSupport]);
        Db.Venues.Add(new() { Id = 7, OwnerId = kind is "VENUE" or "ASSOCIATED" ? 1 : 99, Name = "fixture" });
        Db.Add(new SupportTournamentFixtureRow { Id = 9, CreatedByUserId = kind == "CREATOR" ? 1 : 99, VenueId = 7 }); await Save();
        await Ticket(venue: kind == "VENUE" ? 7 : null, tournament: kind == "VENUE" ? null : 9); await AddEvent();
        await Grant(100, venue: kind == "VENUE" ? 7 : null, tournament: kind == "VENUE" ? null : 9); Login(1);
        Assert.NotNull(Assert.Single((await Service().ReadAsync(10)).Content).Note);
        using (var writer = new SupportVisibilityContext(Options))
        {
            writer.Venues.Single(v => v.Id == 7).OwnerId = 99;
            writer.Set<SupportTournamentFixtureRow>().Single(t => t.Id == 9).CreatedByUserId = 99; await writer.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().ReadAsync(10));
    }
    [Fact]
    public async Task StaffScopedViewWorksWithoutManageAndFreshGrantRevocationDenies()
    {
        await Actor(["STAFF"], [Permissions.ViewSupport]); await Ticket(venue: 7); await AddEvent(); await Grant(100, venue: 7); Login(1);
        Assert.Equal("private administrative reason", Assert.Single((await Service().ReadAsync(10)).Content).Note);
        Db.RemoveRange(Db.Set<SupportContactGrant>()); await Save();
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().ReadAsync(10));
    }
    public static TheoryData<string, string?, string, int?, int?> ValidEvents => new()
    {
        { "CREATED", null, "OPEN", null, null }, { "CREATED", null, "OPEN", null, 2 },
        { "ASSIGNED", null, "OPEN", null, 2 }, { "ASSIGNED", "OPEN", "OPEN", null, 2 },
        { "ASSIGNED", "RESOLVED", "RESOLVED", null, 2 },
        { "REASSIGNED", "OPEN", "OPEN", 3, 2 }, { "REASSIGNED", "RESOLVED", "RESOLVED", 3, 2 },
        { "REOPENED", "RESOLVED", "OPEN", null, null }, { "REOPENED", "CLOSED", "OPEN", 3, 3 },
        { "RESOLVED", "OPEN", "RESOLVED", null, null }, { "CLOSED", "OPEN", "CLOSED", 3, 3 },
        { "CLOSED", "RESOLVED", "CLOSED", null, null }
    };
    [Theory][MemberData(nameof(ValidEvents))]
    public async Task PersistedLifecycleFormsAreReadWithoutComparingCurrentVersionOrState(string type, string? old, string next, int? before, int? after)
    {
        await Ticket(); await AddEvent(type: type, old: old, next: next, before: before, after: after);
        var e = Assert.Single((await Service().ReadAsync(10)).Content);
        Assert.Equal(type, e.EventType); Assert.Equal(old, e.OldStatus); Assert.Equal(next, e.NewStatus); Assert.Equal(before, e.OldAssigneeId); Assert.Equal(after, e.NewAssigneeId);
        Assert.Equal(900, (await Db.Conversations.AsNoTracking().SingleAsync()).Version);
    }
    [Fact]
    public async Task CreationPairAtVersionZeroAndOrdinaryMessageDoNotInventLifecycleRows()
    {
        await Ticket(); Db.Conversations.Single().Version = 0; await Save(); await AddEvent(); await AddEvent(id: 12, type: "ASSIGNED", after: 2);
        Db.Messages.Add(new() { ConversationId = 10, SenderId = 100, Content = "ordinary reply" }); await Save();
        var page = await Service().ReadAsync(10); Assert.Equal(2, page.TotalElements); Assert.Equal(new[] { "ASSIGNED", "CREATED" }, page.Content.Select(e => e.EventType));
        Assert.DoesNotContain(page.Content, e => e.EventType == "MESSAGE_SENT"); Assert.Equal(0, (await Db.Conversations.AsNoTracking().SingleAsync()).Version);
    }
    public static TheoryData<string, string?, string, int?, int?> BadEvents => new()
    {
        { "MESSAGE_SENT", null, "OPEN", null, null }, { "UNKNOWN", null, "OPEN", null, null },
        { "CREATED", "OPEN", "OPEN", null, null }, { "CREATED", null, "CLOSED", null, null },
        { "CREATED", null, "OPEN", null, 3 }, { "ASSIGNED", null, "OPEN", null, 3 },
        { "ASSIGNED", null, "RESOLVED", null, 2 }, { "ASSIGNED", "OPEN", "OPEN", null, null },
        { "ASSIGNED", "OPEN", "OPEN", 3, 2 }, { "ASSIGNED", "CLOSED", "CLOSED", null, 2 },
        { "REASSIGNED", "OPEN", "OPEN", 2, 2 }, { "REASSIGNED", null, "OPEN", 3, 2 },
        { "REASSIGNED", "OPEN", "RESOLVED", 3, 2 }, { "REOPENED", "OPEN", "OPEN", 3, 3 },
        { "REOPENED", "RESOLVED", "OPEN", 3, 2 }, { "RESOLVED", "CLOSED", "RESOLVED", 3, 3 },
        { "RESOLVED", "OPEN", "RESOLVED", 3, 2 }, { "CLOSED", "OPEN", "CLOSED", 3, 2 },
        { "CLOSED", "CLOSED", "CLOSED", 3, 3 }, { "CLOSED", "OPEN", "BAD", 3, 3 }
    };
    [Theory][MemberData(nameof(BadEvents))]
    public async Task MalformedEventRejectsEntirePageWithoutRawData(string type, string? old, string next, int? before, int? after)
    {
        await Ticket(); await AddEvent(); await AddEvent(id: 12, type: type, old: old, next: next, before: before, after: after);
        var error = await Assert.ThrowsAsync<ConflictException>(() => Service().ReadAsync(10)); Assert.DoesNotContain("private administrative", error.Message);
        Assert.Equal(2, await Db.Set<SupportConversationEvent>().CountAsync()); Assert.Empty(Db.ChangeTracker.Entries());
    }
    [Theory][InlineData("ACTOR_ID")][InlineData("OLD_ASSIGNEE")][InlineData("NEW_ASSIGNEE")][InlineData("TIME")][InlineData("LOCAL_TIME")][InlineData("EVENT_ID")]
    public async Task InvalidStructuralFieldsFailClosed(string field)
    {
        await Ticket(); await AddEvent(id: field == "EVENT_ID" ? -1 : 11, actor: field == "ACTOR_ID" ? 0 : 2,
            before: field == "OLD_ASSIGNEE" ? -1 : null, after: field == "NEW_ASSIGNEE" ? 0 : null,
            time: field == "TIME" ? default(DateTime) : field == "LOCAL_TIME" ? DateTime.SpecifyKind(Time, DateTimeKind.Local) : Time);
        await Assert.ThrowsAsync<ConflictException>(() => Service().ReadAsync(10));
    }
    [Theory][InlineData(DateTimeKind.Utc)][InlineData(DateTimeKind.Unspecified)]
    public async Task UtcSerializationPreservesStoredTicksWithoutLocalConversion(DateTimeKind kind)
    {
        var stored = DateTime.SpecifyKind(Time, kind); await Ticket(); await AddEvent(time: stored);
        var e = Assert.Single((await Service().ReadAsync(10)).Content); Assert.Equal(stored.Ticks, e.CreatedAt.Ticks); Assert.Equal(DateTimeKind.Utc, e.CreatedAt.Kind);
        Assert.Equal(kind, (await Db.Set<SupportConversationEvent>().AsNoTracking().SingleAsync()).CreatedAt.Kind);
    }
    [Theory][InlineData("INACTIVE")][InlineData("RENAMED")][InlineData("NO_PROFILE")][InlineData("NO_USER")]
    public async Task ActorMetadataIsCurrentNullableAndNeverRequiresActiveHistoricalActor(string state)
    {
        await Ticket(); if (state != "NO_USER") await HistoricalActor(state != "NO_PROFILE"); await AddEvent();
        if (state == "RENAMED") { Db.UserProfiles.Single().FullName = "New name"; await Save(); }
        var page = await Service().ReadAsync(10); var e = Assert.Single(page.Content); Assert.Equal(2, e.ActorUserId);
        Assert.Equal(state is "NO_USER" or "NO_PROFILE" ? null : state == "RENAMED" ? "New name" : "Current display", e.ActorDisplayName); PrivateFieldsAbsent(page);
    }
    [Theory][InlineData(0)][InlineData(1)][InlineData(101)]
    public async Task PaginationIsBoundedDeterministicAndUsesIdRatherThanTimestamp(int count)
    {
        await Ticket(); for (var i = 1; i <= count; i++) await AddEvent(i, time: Time.AddMinutes(i % 2));
        var first = await Service().ReadAsync(10, 0, 100); var second = await Service().ReadAsync(10, 1, 100);
        Assert.Equal(count, first.TotalElements); Assert.Equal(Math.Min(100, count), first.Content.Count);
        Assert.Equal(Enumerable.Range(1, count).Reverse().Take(100), first.Content.Select(e => e.Id));
        Assert.Equal(Enumerable.Range(1, count).Reverse().Skip(100), second.Content.Select(e => e.Id));
        Assert.Empty(first.Content.Select(e => e.Id).Intersect(second.Content.Select(e => e.Id)));
        Assert.Equal(count, first.Content.Count + second.Content.Count); Assert.Equal(count == 0, first.Empty);
    }
    [Fact]
    public async Task EqualTimestampsAndCrossConversationRowsCannotChangeCountOrPage()
    {
        await Ticket(); await Conversation(20, customer: 101); await AddEvent(11); await AddEvent(12); await AddEvent(99, conversation: 20);
        var first = await Service().ReadAsync(10, 0, 1); var second = await Service().ReadAsync(10, 1, 1);
        Assert.Equal(2, first.TotalElements); Assert.Equal(12, Assert.Single(first.Content).Id); Assert.Equal(11, Assert.Single(second.Content).Id);
        Assert.All(first.Content.Concat(second.Content), e => Assert.Equal(10, e.ConversationId));
    }
    [Theory][InlineData(-1, 30)][InlineData(0, 0)][InlineData(0, 101)][InlineData(int.MaxValue, 100)]
    public async Task BadPaginationNeverClampsOrQueries(int page, int size)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Service().ReadAsync(10, page, size));
        await Assert.ThrowsAsync<ArgumentException>(() => Service().ReadAsync(0));
    }
    [Theory][InlineData("ACTOR")][InlineData("GRANT")][InlineData("OWNERSHIP")][InlineData("RELATIONSHIP")][InlineData("IDENTITY")]
    public async Task ResponseBoundaryRecheckFailsClosedAfterMaterialization(string change)
    {
        await Actor(["OWNER"], [Permissions.ViewSupport]); Db.Venues.Add(new() { Id = 7, OwnerId = 1, Name = "fixture" }); await Save();
        await Ticket(venue: 7); await AddEvent(); await Grant(100, venue: 7); Login(1);
        var actual = new SupportActorContext(http, Db); var actor = new BoundaryActor(actual, () =>
        {
            using var writer = new SupportVisibilityContext(Options);
            if (change == "ACTOR") writer.Users.Single(u => u.Id == 1).Status = UserStatus.Inactive;
            if (change == "GRANT") writer.RemoveRange(writer.Set<SupportContactGrant>());
            if (change == "OWNERSHIP") writer.Venues.Single(v => v.Id == 7).OwnerId = 99;
            if (change == "RELATIONSHIP") writer.Conversations.Single().CustomerId = 1;
            if (change == "IDENTITY") Login(100);
            writer.SaveChanges(); return Task.CompletedTask;
        }, 6);
        var error = await Record.ExceptionAsync(() => Service(actor).ReadAsync(10));
        if (change == "RELATIONSHIP") Assert.IsType<ConflictException>(error);
        else if (change == "IDENTITY") Assert.IsType<SupportAuthenticationRequiredException>(error);
        else Assert.IsType<SupportAccessDeniedException>(error);
        Assert.True(actor.Calls >= 6); Assert.Single(await Db.Set<SupportConversationEvent>().ToListAsync());
    }
    [Theory][InlineData(true, 4)][InlineData(true, 5)][InlineData(true, 6)]
    [InlineData(false, 4)][InlineData(false, 5)][InlineData(false, 6)]
    public async Task RelationshipDriftInEitherDirectionRejectsTheResponse(bool initiallyCustomer, int boundary)
    {
        await Actor(["ADMIN"]); await Ticket(customer: initiallyCustomer ? 1 : 100); await AddEvent(); Login(1);
        var actor = new BoundaryActor(new SupportActorContext(http, Db), async () =>
        {
            using var writer = new SupportVisibilityContext(Options); writer.Conversations.Single().CustomerId = initiallyCustomer ? 100 : 1;
            await writer.SaveChangesAsync();
        }, boundary);
        await Assert.ThrowsAsync<ConflictException>(() => Service(actor).ReadAsync(10));
    }
    [Theory]
    [InlineData("ADMIN", false)][InlineData("ADMIN", true)]
    [InlineData("ADMIN,STAFF", false)][InlineData("ADMIN,STAFF", true)]
    [InlineData("ADMIN,STAFF,OWNER", false)][InlineData("ADMIN,STAFF,OWNER", true)]
    public async Task LateFinalRelationshipDriftRejectsPreviouslyMaterializedPage(string roles, bool initiallyCustomer)
    {
        await Actor(roles.Split(',')); await Ticket(customer: initiallyCustomer ? 1 : 100); await AddEvent(); Login(1);
        // Prove the unchanged relationship permits the intended page before simulating drift.
        var stable = Assert.Single((await Service().ReadAsync(10)).Content);
        Assert.Equal(initiallyCustomer ? null : "private administrative reason", stable.Note);
        var actor = new BoundaryActor(new SupportActorContext(http, Db), async () =>
        {
            // Boundary 7 was AFTER the old final CustomerId SELECT, before its visibility SELECT.
            // The remediated service observes both together AFTER this controlled change.
            using var writer = new SupportVisibilityContext(Options);
            writer.Conversations.Single().CustomerId = initiallyCustomer ? 100 : 1;
            await writer.SaveChangesAsync();
        }, 7);
        var error = await Assert.ThrowsAsync<ConflictException>(() => Service(actor).ReadAsync(10));
        Assert.Equal(7, actor.Calls); Assert.DoesNotContain("private administrative reason", error.Message);
        var context = new ExceptionContext(new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), []) { Exception = error };
        new SupportExceptionFilter().OnException(context);
        Assert.Equal(409, Assert.IsType<ObjectResult>(context.Result).StatusCode);
        Assert.DoesNotContain("private administrative reason", JsonSerializer.Serialize(context.Result));
    }
    [Theory][InlineData("GRANT")][InlineData("OWNERSHIP")]
    public async Task LateFinalVisibilityRevocationDeniesMaterializedOperatorPage(string change)
    {
        await Actor(["OWNER"], [Permissions.ViewSupport]);
        Db.Venues.Add(new() { Id = 7, OwnerId = 1, Name = "fixture" }); await Save();
        await Ticket(venue: 7); await AddEvent(); await Grant(100, venue: 7); Login(1);
        var actor = new BoundaryActor(new SupportActorContext(http, Db), async () =>
        {
            using var writer = new SupportVisibilityContext(Options);
            if (change == "GRANT") writer.RemoveRange(writer.Set<SupportContactGrant>());
            else writer.Venues.Single().OwnerId = 99;
            await writer.SaveChangesAsync();
        }, 7);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service(actor).ReadAsync(10));
        Assert.Equal(7, actor.Calls);
    }
    [Theory][InlineData("USER")][InlineData("ADMIN")][InlineData("OWNER,STAFF,ADMIN")]
    public async Task CustomerActualSqlProjectionNeverReferencesNoteRegardlessOfRoles(string roles)
    {
        await Actor(roles.Split(',')); await Ticket(customer: 1); await AddEvent(); Login(1);
        Assert.Null(Assert.Single((await Service().ReadAsync(10)).Content).Note);
        var task = (Task<IQueryable<SupportConversationEvent>>)typeof(SupportEventHistoryService).GetMethod("Source", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(Service(), new object[] { 1, 10, CancellationToken.None })!;
        using var mysql = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=translation_only;User ID=unused;Pooling=false").Options);
        var translated = mysql.Set<SupportConversationEvent>().AsQueryable().Provider.CreateQuery<SupportConversationEvent>(new MySqlSources(mysql).Visit((await task).Expression));
        var sql = SupportEventHistoryQueries.Page(translated, mysql.Users, 1, true, 0, 30).ToQueryString();
        Assert.DoesNotContain("`Note`", sql); Assert.DoesNotContain("`Username`", sql); Assert.DoesNotContain("`Email`", sql);
        Assert.Equal(System.Data.ConnectionState.Closed, mysql.Database.GetDbConnection().State);
        output.WriteLine("CUSTOMER ROLE={0}; RAW NOTE SELECTED=false\n{1}", roles, sql);
    }
    [Fact]
    public async Task OperatorProjectionGuardDoesNotExposeNoteAfterBecomingCustomer()
    {
        await Actor(["ADMIN"]); await Ticket(customer: 1); await AddEvent(); Login(1);
        var task = (Task<IQueryable<SupportConversationEvent>>)typeof(SupportEventHistoryService).GetMethod("Source", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(Service(), new object[] { 1, 10, CancellationToken.None })!;
        // Simulate an old noncustomer mode: SQL guard, not the bool alone, determines visibility.
        var items = await SupportEventHistoryQueries.Page(await task, Db.Users, 1, false, 0, 30).ToListAsync();
        Assert.Null(Assert.Single(items).Note);
    }
    [Theory][InlineData(500, true)][InlineData(501, false)]
    public async Task OperatorNotePreservesStoredTextAndRejectsMalformedProjectedLength(int length, bool valid)
    {
        await Actor(["ADMIN"]); await Ticket(); await AddEvent(note: new string('x', length)); Login(1);
        if (valid) Assert.Equal(new string('x', length), Assert.Single((await Service().ReadAsync(10)).Content).Note);
        else await Assert.ThrowsAsync<ConflictException>(() => Service().ReadAsync(10));
    }
    [Theory][InlineData("STAFF", false)][InlineData("OWNER", false)][InlineData("OWNER", true)]
    public async Task ActualSourceCountAndPageContainPolicyBAndCustomerSqlDoesNotSelectNote(string role, bool customer)
    {
        await Actor([role], [Permissions.ViewSupport]); Login(1);
        var task = (Task<IQueryable<SupportConversationEvent>>)typeof(SupportEventHistoryService).GetMethod("Source", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(Service(), new object[] { 1, 10, CancellationToken.None })!;
        var source = await task;
        using var mysql = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=translation_only;User ID=unused;Pooling=false").Options);
        var translated = mysql.Set<SupportConversationEvent>().AsQueryable().Provider.CreateQuery<SupportConversationEvent>(new MySqlSources(mysql).Visit(source.Expression));
        var count = SupportEventHistoryQueries.Count(translated).ToQueryString();
        var page = SupportEventHistoryQueries.Page(translated, mysql.Users, 1, customer, 30, 30).ToQueryString();
        foreach (var sql in new[] { count, page })
        {
            Assert.Contains("EXISTS", sql); Assert.Contains("SupportContactGrants", sql); Assert.Contains("ConversationId", sql); Assert.Contains("CustomerId", sql);
            Assert.Contains("OperatorId", sql); Assert.Contains("VenueId", sql); Assert.Contains("TournamentId", sql);
            Assert.DoesNotContain("PasswordHash", sql); Assert.DoesNotContain("`Email`", sql); Assert.DoesNotContain("`Username`", sql);
            Assert.DoesNotContain("`Phone`", sql); Assert.DoesNotContain("AvatarUrl", sql);
        }
        Assert.Contains("COUNT(", count); Assert.Contains("LIMIT", page); Assert.Contains("ORDER BY", page); Assert.Contains("DESC", page);
        Assert.True(page.IndexOf("WHERE", StringComparison.Ordinal) < page.IndexOf("LIMIT", StringComparison.Ordinal));
        Assert.Contains("LEFT JOIN", page); Assert.Contains("FullName", page);
        if (customer) Assert.DoesNotContain("`Note`", page); else { Assert.Contains("`Note`", page); Assert.Contains("CASE", page); }
        if (role == "OWNER") { Assert.Contains("tournaments", page); Assert.Contains("owner_id", page); Assert.Contains("created_by", page); }
        Assert.Equal(System.Data.ConnectionState.Closed, mysql.Database.GetDbConnection().State);
        output.WriteLine("CUSTOMER={0}\nACTUAL COUNT:\n{1}\nACTUAL PAGE:\n{2}", customer, count, page);
    }
    [Theory][InlineData("ADMIN")][InlineData("STAFF")][InlineData("OWNER")]
    public async Task ActualFinalParentQueryCombinesVisibilityAndCustomerProjectionInOneSql(string role)
    {
        await Actor([role], [Permissions.ViewSupport]); Login(1);
        var task = (Task<IQueryable<int?>>)typeof(SupportEventHistoryService).GetMethod("FinalParentSource", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(Service(), new object[] { 1, 10, CancellationToken.None })!;
        var source = await task;
        using var mysql = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=translation_only;User ID=unused;Pooling=false").Options);
        var translated = mysql.Conversations.AsQueryable().Provider.CreateQuery<int?>(new MySqlSources(mysql).Visit(source.Expression));
        var sql = translated.ToQueryString();
        // ToQueryString prefixes diagnostic SET parameter declarations; none are executed.
        var statement = Assert.Single(sql.Split(';', StringSplitOptions.RemoveEmptyEntries),
            s => !s.TrimStart().StartsWith("SET ", StringComparison.Ordinal)).Trim();
        Assert.StartsWith("SELECT `c`.`CustomerId`", statement);
        Assert.Contains("WHERE", sql); Assert.Contains("`c`.`Id` =", sql); Assert.Contains("EXISTS", sql);
        Assert.DoesNotContain("`Note`", sql); Assert.DoesNotContain("PasswordHash", sql);
        if (role != "ADMIN")
        {
            Assert.Contains("SupportContactGrants", sql); Assert.Contains("OperatorId", sql);
            Assert.Contains("VenueId", sql); Assert.Contains("TournamentId", sql);
        }
        if (role == "OWNER") { Assert.Contains("tournaments", sql); Assert.Contains("owner_id", sql); Assert.Contains("created_by", sql); }
        // Nullable scalar + SingleOrDefault in Parent: exact unique Id bounds the result to 0/1.
        Assert.Equal(System.Data.ConnectionState.Closed, mysql.Database.GetDbConnection().State);
        output.WriteLine("ACTUAL FINAL AUTHORIZED CUSTOMER PROJECTION ({0}):\n{1}", role, sql);
    }
    [Fact]
    public async Task ReadOnlyContextRejectingEverySaveStillServesHistory()
    {
        await Ticket(); await AddEvent(); var before = await Snapshot();
        using var read = new ReadOnlyDb(Options); var service = new SupportEventHistoryService(read, new SupportActorContext(http, read), new SupportAccessPolicy(read, Ownership));
        Assert.Single((await service.ReadAsync(10)).Content); Assert.Equal(0, read.Saves); Assert.Empty(read.ChangeTracker.Entries());
        Assert.Null(read.Database.CurrentTransaction); Assert.Equal(before, await Snapshot());
    }
    [Fact]
    public async Task RouteDefaultsSafeResponseFiltersAndRegistrationAreAdditive()
    {
        await Ticket(); await AddEvent(); var controller = new SupportEventHistoryController(Service());
        var result = Assert.IsType<OkObjectResult>((await controller.Events(10)).Result); Assert.Equal(200, result.StatusCode);
        var page = Assert.IsType<SupportReadPage<SupportHistoryEventResponse>>(result.Value); Assert.Equal(0, page.Number); Assert.Equal(30, page.Size); PrivateFieldsAbsent(page);
        Assert.NotNull(typeof(SupportEventHistoryController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.Equal(typeof(SupportExceptionFilter), typeof(SupportEventHistoryController).GetCustomAttribute<ServiceFilterAttribute>()!.ServiceType);
        var methods = typeof(SupportEventHistoryController).GetMethods(); var routes = methods.SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>()).ToArray();
        Assert.Equal("api/support/conversations/{id}/events", Assert.Single(routes).Template); Assert.Equal("GET", Assert.Single(routes[0].HttpMethods));
        var all = typeof(SupportEventHistoryController).Assembly.GetTypes().Where(t => t.Namespace == "SportHub.API.Controllers")
            .SelectMany(t => t.GetMethods()).SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>()).SelectMany(a => a.HttpMethods.Select(v => v + ":" + a.Template)).Where(r => r.Contains("api/support/") && r.Contains("/events")).ToArray();
        Assert.Single(all);
        Assert.Equal(new[] { "id", "page", "size", "token" }, typeof(SupportEventHistoryController).GetMethod("Events")!.GetParameters().Select(p => p.Name));
        var services = new ServiceCollection(); services.AddLogging(); services.AddOptions(); services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddSupportInfrastructure(); services.AddSupportReads(); using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope(); Assert.IsType<SupportEventHistoryService>(scope.ServiceProvider.GetRequiredService<ISupportEventHistoryService>());
        Assert.All(typeof(ISupportEventHistoryService).GetMethods().SelectMany(m => m.GetParameters()), p => Assert.DoesNotContain(p.Name!, new[] { "actorId", "includeNotes", "roles", "permissions" }));
    }
    [Theory][InlineData(400)][InlineData(401)][InlineData(403)][InlineData(404)][InlineData(409)]
    public void ExistingSupportFilterMapsKnownErrorsWithoutEchoingRawData(int status)
    {
        Exception error = status switch { 400 => new ArgumentException("private input"), 401 => new SupportAuthenticationRequiredException(),
            403 => new SupportAccessDeniedException(), 404 => new KeyNotFoundException("private id"), _ => new ConflictException("private malformed history") };
        var context = new ExceptionContext(new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), []) { Exception = error };
        new SupportExceptionFilter().OnException(context); Assert.True(context.ExceptionHandled);
        var result = Assert.IsType<ObjectResult>(context.Result); Assert.Equal(status, result.StatusCode); Assert.DoesNotContain("private", JsonSerializer.Serialize(result.Value));
    }
    private sealed class BoundaryActor(ISupportActorContext actual, Func<Task> change, int boundary) : ISupportActorContext
    {
        public int Calls;
        public int RequireActorId() => actual.RequireActorId();
        public async Task<int> RequireActiveActorIdAsync(CancellationToken token = default)
        { if (++Calls == boundary) await change(); return await actual.RequireActiveActorIdAsync(token); }
    }
    private sealed class MySqlSources(AppDbContext mysql) : ExpressionVisitor
    {
        private Expression? Source(Type type) => type == typeof(SupportConversationEvent) ? mysql.Set<SupportConversationEvent>().AsQueryable().Expression :
            type == typeof(Conversation) ? mysql.Conversations.AsQueryable().Expression : type == typeof(User) ? mysql.Users.AsQueryable().Expression :
            type == typeof(SupportContactGrant) ? mysql.Set<SupportContactGrant>().AsQueryable().Expression : type == typeof(Venue) ? mysql.Venues.AsQueryable().Expression :
            type == typeof(SupportTournamentOwnershipRow) ? mysql.Set<SupportTournamentOwnershipRow>().AsQueryable().Expression : null;
        protected override Expression VisitExtension(Expression node) => node is EntityQueryRootExpression root
            ? Source(root.EntityType.ClrType) ?? base.VisitExtension(node) : base.VisitExtension(node);
        protected override Expression VisitMember(MemberExpression node)
        {
            if (typeof(IQueryable).IsAssignableFrom(node.Type) && node.Expression is ConstantExpression closure && node.Member is FieldInfo field && field.GetValue(closure.Value) is IQueryable query)
                return Visit(query.Expression); // Keep all captured Where predicates, not merely bare DbSets.
            return base.VisitMember(node);
        }
    }
    private sealed class ReadOnlyDb(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        public int Saves;
        public override int SaveChanges(bool acceptAllChangesOnSuccess) { Saves++; throw new InvalidOperationException("Reads must never save."); }
        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken token = default)
        { Saves++; throw new InvalidOperationException("Reads must never save."); }
        protected override void OnModelCreating(ModelBuilder model)
        {
            base.OnModelCreating(model); model.Entity<SupportTournamentFixtureRow>().HasKey(x => x.Id);
            model.Entity<SupportTournamentOwnershipRow>().ToInMemoryQuery(() => Set<SupportTournamentFixtureRow>()
                .Select(x => new SupportTournamentOwnershipRow { Id = x.Id, CreatedByUserId = x.CreatedByUserId, VenueId = x.VenueId }));
        }
    }
}
