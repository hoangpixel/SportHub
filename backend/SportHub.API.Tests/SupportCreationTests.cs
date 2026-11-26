using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SportHub.API.Controllers;
using SportHub.API.Data;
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

// Authorization queries use existing InMemory fixtures. Tracking/transaction orchestration
// uses the recording relational provider. The sole Save seam transfers the navigation graph
// to genuine InMemory persistence. No SQL engine or real rollback/isolation/FK acceptance.
public sealed class SupportCreationTests : SupportPolicyFixture
{
    private readonly HttpContextAccessor http = new() { HttpContext = new DefaultHttpContext() };
    private void Login(int actor) => http.HttpContext!.User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, actor.ToString())], "offline"));
    private static CreateSupportConversationRequest Request() => new() { Subject = "  Subject  ", InitialMessage = "  First public message  " };
    private static CreateStaffSupportConversationRequest OperatorRequest(int target = 100) => new() { CustomerUserId = target, Subject = "Subject", InitialMessage = "First public message" };
    private Harness CreateHarness() => new(Db, Policy, Ownership, http);

    [Fact]
    public async Task CustomerCreatesCompleteGeneralAggregateAndProjectsGeneratedIdentityAfterCommit()
    {
        Login(100); using var h = CreateHarness();
        var response = await h.Service.CreateCustomerAsync(Request());
        Assert.True(response.Id > 0); Assert.Equal(100, response.Customer.Id); Assert.Equal(100, response.InitiatedByUserId);
        Assert.Null(response.VenueId); Assert.Null(response.TournamentId); Assert.Null(response.AssignedStaff); Assert.Null(response.AssignedAt);
        Assert.Equal(0, response.Version); Assert.Equal("OPEN", response.Status); Assert.Equal("Subject", response.Subject);
        var c = Assert.Single(await Db.Conversations.AsNoTracking().ToListAsync());
        Assert.Equal(response.Id, c.Id); Assert.Equal(ConversationStatus.Pending, c.Status); Assert.Equal(0, c.Version);
        var m = Assert.Single(await Db.Messages.AsNoTracking().ToListAsync());
        Assert.Equal(c.Id, m.ConversationId); Assert.Equal(100, m.SenderId); Assert.Equal("First public message", m.Content);
        Assert.False(m.IsDeleted); Assert.Equal(m.SentAt, c.LastMessageAt); Assert.Equal(DateTimeKind.Utc, c.CreatedAt.Kind);
        var e = Assert.Single(await Db.Set<SupportConversationEvent>().AsNoTracking().ToListAsync());
        Assert.Equal("CREATED", e.EventType); Assert.Equal(c.Id, e.ConversationId); Assert.Equal(100, e.ActorUserId);
        Assert.Null(e.OldStatus); Assert.Null(e.OldAssigneeId); Assert.Null(e.NewAssigneeId); Assert.Equal("OPEN", e.NewStatus);
        Assert.Equal(1, h.Stage.Saves); Assert.Equal(1, h.PersistCalls);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "SAVE", "COMMIT", "DISPOSE" }, h.Connection.Log);
        Assert.Empty(h.Connection.Commands); Assert.Empty(h.Stage.ChangeTracker.Entries());
        AssertPrivacy(response);
    }
    [Theory]
    [InlineData("USER")][InlineData("OWNER")][InlineData("STAFF")][InlineData("ADMIN")]
    public async Task SelfCreationHasNoInventedRoleOrOperatorPermissionRestriction(string role)
    {
        await Actor([role]); Login(1); using var h = CreateHarness();
        Assert.Equal(1, (await h.Service.CreateCustomerAsync(Request())).Customer.Id);
    }
    [Theory]
    [InlineData("MISSING")][InlineData("INVALID")][InlineData("DUPLICATE")][InlineData("UNAUTHENTICATED")]
    public async Task InvalidAuthenticatedIdentityCannotCreate(string kind)
    {
        var claims = kind == "MISSING" ? [] : kind == "DUPLICATE" ? new[] { new Claim(ClaimTypes.NameIdentifier, "100"), new Claim(ClaimTypes.NameIdentifier, "101") } :
            new[] { new Claim(ClaimTypes.NameIdentifier, kind == "INVALID" ? "bad" : "100") };
        http.HttpContext!.User = new(new ClaimsIdentity(claims, kind == "UNAUTHENTICATED" ? null : "offline"));
        using var h = CreateHarness();
        await Assert.ThrowsAsync<SupportAuthenticationRequiredException>(() => h.Service.CreateCustomerAsync(Request()));
        await AssertNoAggregate(); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory]
    [InlineData(UserStatus.Inactive)][InlineData(UserStatus.Banned)]
    public async Task InactiveSelfCannotCreate(UserStatus status)
    {
        (await Db.Users.FindAsync(100))!.Status = status; await Save(); Login(100); using var h = CreateHarness();
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.CreateCustomerAsync(Request())); await AssertNoAggregate();
    }
    [Theory]
    [InlineData(true, 0)][InlineData(true, 201)][InlineData(false, 0)][InlineData(false, 10001)]
    public async Task InvalidSubjectOrInitialMessageRejectedBeforeTransaction(bool subject, int length)
    {
        Login(100); using var h = CreateHarness(); var request = Request();
        if (subject) request.Subject = length == 0 ? "   " : new string('s', length);
        else request.InitialMessage = length == 0 ? "   " : new string('m', length);
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.CreateCustomerAsync(request));
        Assert.Empty(h.Connection.Transactions); await AssertNoAggregate();
    }
    [Fact]
    public async Task MaximumLengthsAndUnmappedSpoofFieldsUseServerIdentityAndGeneralScope()
    {
        Login(100); using var h = CreateHarness();
        var request = JsonSerializer.Deserialize<CreateSupportConversationRequest>(
            """{"subject":"ok","initialMessage":"ok","customerUserId":101,"venueId":7,"tournamentId":9,"assignedStaffId":1,"actorId":1,"permissions":["MANAGE_SUPPORT"]}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var response = await h.Service.CreateCustomerAsync(request);
        Assert.Equal(100, response.Customer.Id); Assert.Equal(100, response.InitiatedByUserId); Assert.Null(response.VenueId);
        Assert.Null(response.TournamentId); Assert.Null(response.AssignedStaff);
        request.Subject = new string('s', 200); request.InitialMessage = new string('m', 10000);
        Assert.True((await h.Service.CreateCustomerAsync(request)).Id > response.Id);
    }
    [Theory]
    [InlineData("ADMIN", "", false)]
    [InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", false)]
    [InlineData("OWNER,STAFF", "MANAGE_GENERAL_SUPPORT", false)]
    [InlineData("STAFF", "MANAGE_SUPPORT", true)]
    public async Task AuthorizedOperatorCreationHasCompleteSelfAssignedEvents(string roles, string permission, bool scoped)
    {
        await Actor(roles.Split(','), permission.Length == 0 ? [] : [permission]); Login(1);
        if (scoped) { await Grant(100, venue: 7); Ownership.Venues[7] = new(7, 99); }
        using var h = CreateHarness(); var response = await h.Service.CreateOperatorAsync(OperatorRequest());
        Assert.Equal(100, response.Customer.Id); Assert.Equal(1, response.InitiatedByUserId); Assert.Equal(1, response.AssignedStaff!.Id);
        Assert.NotNull(response.AssignedAt); Assert.Equal(0, response.Version); Assert.Equal("OPEN", response.Status);
        Assert.Equal(scoped ? 7 : (int?)null, response.VenueId);
        var c = await Db.Conversations.AsNoTracking().SingleAsync(); Assert.Equal(ConversationStatus.InProgress, c.Status);
        var m = await Db.Messages.AsNoTracking().SingleAsync(); Assert.Equal(1, m.SenderId); Assert.Equal(c.Id, m.ConversationId);
        var events = await Db.Set<SupportConversationEvent>().AsNoTracking().OrderBy(e => e.Id).ToListAsync();
        Assert.Equal(new[] { "CREATED", "ASSIGNED" }, events.Select(e => e.EventType));
        Assert.All(events, e => { Assert.Equal(1, e.ActorUserId); Assert.Null(e.OldStatus); Assert.Null(e.OldAssigneeId);
            Assert.Equal(1, e.NewAssigneeId); Assert.Equal("OPEN", e.NewStatus); Assert.Equal(c.Id, e.ConversationId);
            Assert.Equal(DateTimeKind.Utc, e.CreatedAt.Kind); Assert.True(e.Note!.Length <= 500); });
        Assert.Equal(1, h.Stage.Saves); Assert.Equal(1, h.PersistCalls); AssertPrivacy(response);
    }
    [Theory]
    [InlineData("STAFF", "VIEW_GENERAL_SUPPORT", false)]
    [InlineData("STAFF", "VIEW_GENERAL_SUPPORT", true)]
    [InlineData("STAFF", "VIEW_SUPPORT", true)]
    [InlineData("OWNER", "MANAGE_SUPPORT", false)]
    [InlineData("USER", "MANAGE_GENERAL_SUPPORT", false)]
    public async Task ViewOnlyNonOperatorOrMissingContactCannotCreate(string role, string permission, bool grant)
    {
        await Actor([role], [permission]); Login(1); if (grant) await Grant(100);
        using var h = CreateHarness(); await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.CreateOperatorAsync(OperatorRequest()));
        Assert.Equal(0, h.Stage.Saves); await AssertNoAggregate();
    }
    [Theory]
    [InlineData("VENUE")][InlineData("CREATOR")][InlineData("ASSOCIATED_VENUE")]
    public async Task OwnerScopedCreationRequiresActualOwnership(string path)
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]); Login(1);
        if (path == "VENUE") { await Grant(100, venue: 7); Ownership.Venues[7] = new(7, 1); }
        else { await Grant(100, tournament: 9); Ownership.Tournaments[9] = path == "CREATOR" ? new(9, 1, null, null) : new(9, 99, 7, 1); }
        using var h = CreateHarness(); var result = await h.Service.CreateOperatorAsync(OperatorRequest());
        Assert.Equal(path == "VENUE" ? 7 : null, result.VenueId); Assert.Equal(path == "VENUE" ? null : 9, result.TournamentId);
        Assert.True(Ownership.Reads >= 2); Assert.Equal(1, h.Stage.Saves);
    }
    [Theory]
    [InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", 99)]
    [InlineData("OWNER,STAFF", "MANAGE_GENERAL_SUPPORT", 1)]
    [InlineData("OWNER,STAFF", "MANAGE_GENERAL_SUPPORT,MANAGE_SUPPORT", 99)]
    public async Task GeneralContactBypassCannotIgnoreGrantDerivedScopedRules(string roles, string permissions, int owner)
    {
        await Actor(roles.Split(','), permissions.Split(',')); Login(1); await Grant(100, venue: 7); Ownership.Venues[7] = new(7, owner);
        using var h = CreateHarness(); await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.CreateOperatorAsync(OperatorRequest()));
        await AssertNoAggregate(); Assert.Equal(0, h.Stage.Saves);
    }
    [Fact]
    public async Task AdminStillDerivesScopeFromGrantRatherThanSelectingGeneral()
    {
        await Actor(["ADMIN"]); Login(1); await Grant(100, venue: 7); Ownership.Venues[7] = new(7, 99);
        using var h = CreateHarness(); Assert.Equal(7, (await h.Service.CreateOperatorAsync(OperatorRequest())).VenueId);
    }
    [Theory]
    [InlineData("WRONG_OPERATOR")][InlineData("WRONG_CUSTOMER")][InlineData("GENERIC_OWNER")][InlineData("FOREIGN_OWNER")][InlineData("MISSING_RESOURCE")]
    public async Task InvalidContactOrOwnershipFailsClosed(string kind)
    {
        await Actor([kind.Contains("OWNER", StringComparison.Ordinal) ? "OWNER" : "STAFF"], [Permissions.ManageSupport]); Login(1);
        if (kind == "WRONG_OPERATOR") await Grant(100, venue: 7, op: 2);
        else if (kind == "WRONG_CUSTOMER") await Grant(101, venue: 7);
        else await Grant(100, venue: kind == "GENERIC_OWNER" ? null : 7);
        if (kind != "MISSING_RESOURCE") Ownership.Venues[7] = new(7, 99);
        using var h = CreateHarness(); await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.CreateOperatorAsync(OperatorRequest()));
        await AssertNoAggregate();
    }
    [Theory]
    [InlineData("DUPLICATE")][InlineData("BOTH_SCOPES")][InlineData("INVALID_ID")]
    public async Task AmbiguousOrInconsistentGrantCannotSelectArbitraryScope(string kind)
    {
        await Actor(["ADMIN"]); Login(1); await Grant(100, venue: kind == "INVALID_ID" ? -1 : 7, tournament: kind == "BOTH_SCOPES" ? 9 : null);
        if (kind == "DUPLICATE") await Grant(100, venue: 8);
        using var h = CreateHarness(); await Assert.ThrowsAsync<ConflictException>(() => h.Service.CreateOperatorAsync(OperatorRequest()));
        Assert.Equal(0, h.Stage.Saves); await AssertNoAggregate();
    }
    [Theory]
    [InlineData("MISSING")][InlineData("INACTIVE")][InlineData("NON_USER")][InlineData("LOWERCASE_ROLE")]
    public async Task InvalidTargetIsRejected(string kind)
    {
        await Actor(["ADMIN"]); Login(1);
        if (kind == "INACTIVE") { (await Db.Users.FindAsync(100))!.Status = UserStatus.Inactive; await Save(); }
        if (kind is "NON_USER" or "LOWERCASE_ROLE")
        {
            Db.UserRoles.RemoveRange(Db.UserRoles.Where(r => r.UserId == 100));
            if (kind == "LOWERCASE_ROLE") Db.UserRoles.Add(new() { UserId = 100, Role = new Role { Name = "user" } }); await Save();
        }
        using var h = CreateHarness(); await Assert.ThrowsAsync<ArgumentException>(() => h.Service.CreateOperatorAsync(OperatorRequest(kind == "MISSING" ? 999 : 100)));
        await AssertNoAggregate();
    }
    [Theory]
    [InlineData("GRANT")][InlineData("OWNERSHIP")][InlineData("PERMISSION")][InlineData("SCOPE")][InlineData("TARGET")]
    public async Task PreSaveAuthorizationRecheckRejectsStagedButRevokedAggregate(string kind)
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]); Login(1); await Grant(100, venue: 7);
        Ownership.Venues[7] = new(7, 1); Ownership.Venues[8] = new(8, 1);
        using var h = CreateHarness(); h.Store.AfterEvent = entry =>
        {
            if (entry.EventType != "ASSIGNED") return;
            if (kind == "GRANT") Db.RemoveRange(Db.Set<SupportContactGrant>());
            if (kind == "OWNERSHIP") Ownership.Venues[7] = new(7, 99);
            if (kind == "PERMISSION") Db.RolePermissions.RemoveRange(Db.RolePermissions);
            if (kind == "SCOPE") Db.Set<SupportContactGrant>().Single().VenueId = 8;
            if (kind == "TARGET") Db.Users.Single(u => u.Id == 100).Status = UserStatus.Inactive;
            Db.SaveChanges(); Db.ChangeTracker.Clear(); // Simulated separate administrative commit, test only.
        };
        var failure = await Record.ExceptionAsync(() => h.Service.CreateOperatorAsync(OperatorRequest()));
        Assert.True(failure is SupportAccessDeniedException or ArgumentException);
        Assert.Equal(0, h.Stage.Saves); Assert.Single(h.Connection.Transactions); Assert.Empty(h.Stage.ChangeTracker.Entries()); await AssertNoAggregate();
    }
    [Theory]
    [InlineData(1213)][InlineData(1205)]
    public async Task RetryReloadsAuthorityAndConstructsFreshGraphs(int code)
    {
        await Actor(["STAFF"], [Permissions.ManageSupport]); Login(1); await Grant(100, venue: 7); Ownership.Venues[7] = new(7, 99);
        using var h = CreateHarness(); h.Stage.SaveFailure = () => h.Stage.Saves == 1 ? SupportRecordingDb.Mysql(code) : null;
        var response = await h.Service.CreateOperatorAsync(OperatorRequest());
        Assert.True(response.Id > 0); Assert.Equal(2, h.Stage.Saves); Assert.Equal(1, h.PersistCalls);
        Assert.Equal(2, h.Store.Graphs.Count); Assert.NotSame(h.Store.Graphs[0], h.Store.Graphs[1]); Assert.Equal(0, h.Store.Graphs[0].Id);
        Assert.True(Ownership.Reads >= 4); Assert.Equal(2, h.Connection.Transactions.Count);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "SAVE", "ROLLBACK", "DISPOSE", "BEGIN:ReadCommitted", "SAVE", "COMMIT", "DISPOSE" }, h.Connection.Log);
        Assert.Single(await Db.Conversations.ToListAsync()); Assert.Equal(2, await Db.Set<SupportConversationEvent>().CountAsync());
    }
    [Theory]
    [InlineData("GRANT")][InlineData("OWNERSHIP")][InlineData("ACTOR")]
    public async Task RevocationBetweenAttemptsStopsWithoutPersistence(string change)
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]); Login(1); await Grant(100, venue: 7); Ownership.Venues[7] = new(7, 1);
        using var h = CreateHarness(); h.Stage.SaveFailure = () =>
        {
            if (h.Stage.Saves != 1) return null;
            if (change == "GRANT") Db.RemoveRange(Db.Set<SupportContactGrant>());
            if (change == "OWNERSHIP") Ownership.Venues[7] = new(7, 99);
            if (change == "ACTOR") Db.Users.Single(u => u.Id == 1).Status = UserStatus.Inactive;
            Db.SaveChanges(); Db.ChangeTracker.Clear(); return SupportRecordingDb.Mysql(1213);
        };
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.CreateOperatorAsync(OperatorRequest()));
        Assert.Equal(2, h.Connection.Transactions.Count); Assert.Equal(1, h.Stage.Saves); Assert.Equal(0, h.PersistCalls); await AssertNoAggregate();
    }
    [Theory]
    [InlineData(1213)][InlineData(1205)]
    public async Task ThirdRetryableFailureStopsWithNoPersistedAggregate(int code)
    {
        Login(100); using var h = CreateHarness(); h.Stage.SaveFailure = () => SupportRecordingDb.Mysql(code);
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => h.Service.CreateCustomerAsync(Request()));
        Assert.Equal(3, h.Stage.Saves); Assert.Equal(3, h.Store.Graphs.Count); Assert.Equal(0, h.PersistCalls); await AssertNoAggregate();
    }
    [Fact]
    public async Task MissingAssignedEventCannotBeAcceptedAsSuccessfulOperatorCreation()
    {
        await Actor(["ADMIN"]); Login(1); using var h = CreateHarness(); h.Store.DropAssigned = true;
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.CreateOperatorAsync(OperatorRequest()));
        Assert.Equal(0, h.Stage.Saves); Assert.Single(h.Connection.Transactions); Assert.Empty(h.Stage.ChangeTracker.Entries()); await AssertNoAggregate();
    }
    [Theory]
    [InlineData(true)][InlineData(false)]
    public async Task UncertainCommitOrFailedCleanupQuarantinesWithoutReplaying(bool uncertain)
    {
        Login(100); using var h = CreateHarness();
        if (uncertain) h.Connection.CommitFailure = SupportRecordingDb.Mysql(1213);
        else { h.Stage.SaveFailure = () => SupportRecordingDb.Mysql(1205); h.Connection.RollbackFailure = new InvalidOperationException("fixture cleanup failure"); }
        var failure = await Record.ExceptionAsync(() => h.Service.CreateCustomerAsync(Request()));
        if (uncertain) Assert.IsType<SupportCommitOutcomeUnknownException>(failure); else Assert.IsType<SupportTransactionUnavailableException>(failure);
        Assert.Single(h.Connection.Transactions); Assert.Single(h.Store.Graphs);
        h.Connection.CommitFailure = null; h.Connection.RollbackFailure = null; h.Stage.SaveFailure = null;
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => h.Service.CreateCustomerAsync(Request()));
        Assert.Single(h.Connection.Transactions); Assert.Single(h.Store.Graphs);
        // The bridge may already have persisted on an uncertain commit; this is NOT rollback proof.
        Assert.Equal(uncertain ? 1 : 0, h.PersistCalls);
    }
    [Fact]
    public async Task CanonicalAndLegacyRoutesUseSameServiceAndSafeContracts()
    {
        Login(100); using var h = CreateHarness(); var controller = new SupportCreationController(h.Service);
        var created = Assert.IsType<ObjectResult>((await controller.Customer(Request(), CancellationToken.None)).Result);
        Assert.Equal(201, created.StatusCode); AssertPrivacy(Assert.IsType<SupportConversationResponse>(created.Value));
        var legacy = new SupportChatController(null!, null!, h.Service, null!)
        { ControllerContext = new ControllerContext { HttpContext = http.HttpContext! } };
        var oldResponse = Assert.IsType<OkObjectResult>((await legacy.CreateCustomerConversation(Request())).Result);
        var dto = Assert.IsType<ConversationDto>(oldResponse.Value); Assert.True(dto.Id > 0); Assert.Equal(100, dto.CustomerId); Assert.Equal(ConversationStatus.Pending, dto.Status);
        http.HttpContext!.User = new ClaimsPrincipal(new ClaimsIdentity());
        await Assert.ThrowsAsync<SupportAuthenticationRequiredException>(() => legacy.CreateCustomerConversation(Request()));
    }
    [Fact]
    public void RouteAttributesKeepAuthenticationFiltersAndOtherWriteGates()
    {
        Assert.NotNull(typeof(SupportCreationController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.Equal(typeof(SupportExceptionFilter), typeof(SupportCreationController).GetCustomAttribute<ServiceFilterAttribute>()!.ServiceType);
        var legacy = typeof(SupportChatController).GetMethod("CreateCustomerConversation")!;
        Assert.Null(legacy.GetCustomAttribute<AuthorizeAttribute>()); Assert.NotNull(legacy.GetCustomAttribute<ServiceFilterAttribute>());
        Assert.NotNull(typeof(SupportChatController).GetCustomAttribute<AuthorizeAttribute>());
        foreach (var name in new[] { "AssignConversation", "UpdateConversationStatus" })
        {
            Assert.Null(typeof(SupportChatController).GetMethod(name)!.GetCustomAttribute<AuthorizeAttribute>());
            Assert.NotNull(typeof(SupportChatController).GetMethod(name)!.GetCustomAttribute<ServiceFilterAttribute>());
        }
        foreach (var name in new[] { "SendCustomerMessage", "SendStaffMessage" })
        {
            Assert.Null(typeof(SupportChatController).GetMethod(name)!.GetCustomAttribute<AuthorizeAttribute>());
            Assert.NotNull(typeof(SupportChatController).GetMethod(name)!.GetCustomAttribute<ServiceFilterAttribute>());
        }
        var routes = typeof(SupportCreationController).GetMethods().Select(m => m.GetCustomAttribute<HttpPostAttribute>()?.Template)
            .Concat(typeof(SupportChatController).GetMethods().Select(m => m.GetCustomAttribute<HttpPostAttribute>()?.Template)).Where(r => r != null).ToArray();
        Assert.Equal(routes.Length, routes.Distinct().Count()); Assert.Contains("api/support/conversations", routes); Assert.Contains("api/staff/support/conversations", routes);
        Assert.Null(typeof(SupportChatController).Assembly.GetType("SportHub.API.Services.Interfaces.ISupportChatService"));
        Assert.All(typeof(ISupportCreationService).GetMethods().SelectMany(m => m.GetParameters()), p => Assert.DoesNotContain(p.Name!, new[] { "actorId", "permissions", "role" }));
    }
    [Fact]
    public void AdditiveProductionRegistrationResolvesSameScopedDependenciesWithoutStartup()
    {
        var services = new ServiceCollection(); services.AddLogging(); services.AddOptions();
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddSupportInfrastructure(); services.AddSupportReads(); services.AddSupportCreation();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope(); Assert.IsType<SupportCreationService>(scope.ServiceProvider.GetRequiredService<ISupportCreationService>());
        Assert.Same(scope.ServiceProvider.GetRequiredService<SupportTransaction>(), scope.ServiceProvider.GetRequiredService<SupportTransaction>());
    }
    private async Task AssertNoAggregate()
    {
        Assert.Empty(await Db.Conversations.AsNoTracking().ToListAsync()); Assert.Empty(await Db.Messages.AsNoTracking().ToListAsync());
        Assert.Empty(await Db.Set<SupportConversationEvent>().AsNoTracking().ToListAsync());
    }
    private static void AssertPrivacy(SupportConversationResponse response)
    {
        var json = JsonSerializer.Serialize(response);
        foreach (var field in new[] { "Email", "Phone", "Password", "AuthProviders", "GrantedByUserId", "RolePermissions", "@example.invalid" }) Assert.DoesNotContain(field, json);
    }
    private sealed class Harness : IDisposable
    {
        public readonly SupportRecordingConnection Connection = new();
        public readonly SupportRecordingDb Stage;
        public readonly StageStore Store;
        public readonly SupportCreationService Service;
        public int PersistCalls;
        public Harness(AppDbContext backend, ISupportAccessPolicy policy, ISupportResourceOwnershipReader ownership, IHttpContextAccessor http)
        {
            Stage = new(Connection);
            // TEST-ONLY query seam: real InMemory Users projections, while aggregate tracking
            // remains on recording MySQL metadata. Production DI uses one AppDbContext normally.
            Stage.Users = backend.Users;
            Store = new(new SupportWorkflowStore(Stage), backend);
            var actor = new SupportActorContext(http, backend); var clock = new Clock();
            Service = new(Stage, actor, policy, ownership, Store, new SupportEventWriter(actor, Store, clock, Stage), new SupportTransaction(Stage), clock);
            Stage.SaveImplementation = async token =>
            {
                var c = Stage.ChangeTracker.Entries<Conversation>().Single(e => e.State == EntityState.Added).Entity;
                var events = Stage.ChangeTracker.Entries<SupportConversationEvent>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToArray();
                Assert.Equal(0, c.Id); Assert.True(Stage.Entry(c).Property(x => x.Id).IsTemporary);
                backend.Add(c); backend.AddRange(events); PersistCalls++;
                return await backend.SaveChangesAsync(token); // Genuine InMemory save, not MySQL execution.
            };
        }
        public void Dispose() { Stage.Dispose(); Connection.Dispose(); }
    }
    private sealed class StageStore(ISupportWorkflowStore inner, AppDbContext backend) : ISupportWorkflowStore
    {
        public readonly List<Conversation> Graphs = [];
        public Action<SupportConversationEvent>? AfterEvent;
        public bool DropAssigned;
        public IQueryable<Conversation> Conversations => inner.Conversations;
        public IQueryable<Message> PublicMessages => inner.PublicMessages;
        public IQueryable<SupportConversationEvent> Events => inner.Events;
        public IQueryable<SupportContactGrant> Grants => backend.Set<SupportContactGrant>().AsNoTracking();
        public Task<Conversation?> LockConversationAsync(int id, CancellationToken token = default) => inner.LockConversationAsync(id, token);
        public void StageConversation(Conversation c) { Graphs.Add(c); inner.StageConversation(c); }
        public void StageMessage(Message m) => inner.StageMessage(m);
        public void StageGrant(SupportContactGrant g) => inner.StageGrant(g);
        public void StageGrantRemoval(SupportContactGrant g) => inner.StageGrantRemoval(g);
        public void StageEvent(SupportConversationEvent e)
        { if (!DropAssigned || e.EventType != "ASSIGNED") inner.StageEvent(e); AfterEvent?.Invoke(e); }
    }
    private sealed class Clock : TimeProvider
    { public override DateTimeOffset GetUtcNow() => new(new DateTime(2026, 11, 24, 1, 2, 3, DateTimeKind.Utc).AddTicks(123)); }
}
