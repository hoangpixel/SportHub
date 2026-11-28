using System.ComponentModel.DataAnnotations;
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

// Recording transaction + real InMemory authorization/persistence seams only. The lock
// double attaches a fresh row per attempt. Not proof of SQL locking, isolation or rollback.
public sealed class SupportReplyTests : SupportPolicyFixture
{
    private readonly HttpContextAccessor http = new() { HttpContext = new DefaultHttpContext() };
    private static readonly DateTime Old = new(2026, 11, 20, 1, 2, 3, DateTimeKind.Utc);
    private void Login(int id) => http.HttpContext!.User = new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "offline"));
    private static SendSupportMessageRequest Reply(long? version = 7) => new() { Content = "  public text  ", ExpectedVersion = version };
    private static ReopenSupportConversationRequest Reopen(long? version = 7) => new() { ExpectedVersion = version };
    private Harness HarnessFor() => new(Db, Policy, http);
    private async Task Ticket(ConversationStatus status = ConversationStatus.Pending, int? assignee = null, int? venue = null, int? tournament = null, int customer = 100, long version = 7)
    {
        if (!await Db.Users.AnyAsync(u => u.Id == 2)) Db.Users.Add(new() { Id = 2, Username = "previous", Email = "previous@example.invalid", Status = UserStatus.Inactive });
        Db.Conversations.Add(new() { Id = 10, CustomerId = customer, InitiatedByUserId = customer, Subject = "Support subject", Status = status,
            AssignedStaffId = assignee, AssignedAt = assignee.HasValue ? Old : null, ResolvedAt = status == ConversationStatus.Resolved ? Old : null,
            ClosedAt = status == ConversationStatus.Closed ? Old : null, VenueId = venue, TournamentId = tournament,
            Version = version, CreatedAt = Old, UpdatedAt = Old, LastMessageAt = Old }); await Save();
    }
    [Theory]
    [InlineData(ConversationStatus.Pending, null)][InlineData(ConversationStatus.InProgress, 2)]
    [InlineData(ConversationStatus.Resolved, null)][InlineData(ConversationStatus.Resolved, 2)]
    public async Task CustomerReplyPreservesAssignmentAndOnlyReopensResolved(ConversationStatus status, int? assigned)
    {
        await Ticket(status, assigned); Login(100); using var h = HarnessFor(); var result = await h.Service.ReplyAsync(10, Reply());
        Assert.Equal(8, result.Conversation.Version); Assert.Equal("OPEN", result.Conversation.Status); Assert.Equal(assigned, result.Conversation.AssignedStaff?.Id);
        Assert.Equal(assigned.HasValue ? Old : null, result.Conversation.AssignedAt); Assert.Null(result.Conversation.ResolvedAt);
        Assert.Equal(100, result.Message.Sender.Id); Assert.Equal("public text", result.Message.Content); Assert.Equal("TEXT", result.Message.MessageType);
        Assert.True(result.Message.Id > 0); Assert.Equal(result.Message.SentAt, result.Conversation.LastMessageAt);
        var events = await Db.Set<SupportConversationEvent>().ToListAsync();
        if (status == ConversationStatus.Resolved) CheckEvent(Assert.Single(events), "REOPENED", "RESOLVED", "OPEN", assigned, assigned, 100);
        else Assert.Empty(events);
        Assert.Equal(assigned.HasValue ? ConversationStatus.InProgress : ConversationStatus.Pending, (await Db.Conversations.SingleAsync()).Status);
        Assert.Equal(1, h.Stage.Saves); Assert.Equal(1, h.PersistCalls); Assert.Single(h.Store.Locked); Assert.Empty(h.Connection.Commands);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "LOCK", "SAVE", "COMMIT", "DISPOSE" }, h.Connection.Log); Privacy(result);
    }
    [Theory][InlineData("ADMIN")][InlineData("STAFF")][InlineData("OWNER")]
    public async Task AdditionalOperatorRoleDoesNotReplaceOwnCustomerPath(string role)
    {
        await Actor([role]); await Ticket(ConversationStatus.Resolved, 2, customer: 1); Login(1); using var h = HarnessFor();
        var r = await h.Service.ReplyAsync(10, Reply()); Assert.Equal(2, r.Conversation.AssignedStaff!.Id);
        CheckEvent(await Db.Set<SupportConversationEvent>().SingleAsync(), "REOPENED", "RESOLVED", "OPEN", 2, 2, 1);
    }
    [Theory]
    [InlineData("ADMIN", "", false)][InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", false)]
    [InlineData("OWNER,STAFF", "MANAGE_GENERAL_SUPPORT", false)][InlineData("STAFF", "MANAGE_SUPPORT", true)]
    public async Task AuthorizedOperatorUsesActualFinalConversationScope(string roles, string permission, bool scoped)
    {
        await Actor(roles.Split(','), permission.Length == 0 ? [] : [permission]); await Ticket(venue: scoped ? 7 : null);
        if (scoped) await Grant(100, venue: 7); Login(1); using var h = HarnessFor(); var r = await h.Service.ReplyAsync(10, Reply());
        Assert.Equal(1, r.Conversation.AssignedStaff!.Id); Assert.Equal(8, r.Conversation.Version); Assert.Equal("OPEN", r.Conversation.Status);
        CheckEvent(await Db.Set<SupportConversationEvent>().SingleAsync(), "ASSIGNED", "OPEN", "OPEN", null, 1, 1);
    }
    [Theory]
    [InlineData("STAFF", "VIEW_GENERAL_SUPPORT", false, false)]
    [InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", true, true)]
    [InlineData("STAFF", "MANAGE_SUPPORT", true, false)]
    [InlineData("STAFF", "MANAGE_SUPPORT", false, true)]
    [InlineData("OWNER", "MANAGE_SUPPORT", false, true)]
    [InlineData("USER", "MANAGE_SUPPORT", true, true)]
    public async Task AssignmentAndWrongCapabilitiesNeverAuthorize(string roles, string permission, bool scoped, bool grant)
    {
        await Actor(roles.Split(','), [permission]); await Ticket(ConversationStatus.InProgress, 1, venue: scoped ? 7 : null);
        if (grant) await Grant(100, venue: 7); Login(1); using var h = HarnessFor();
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.ReplyAsync(10, Reply())); await Unchanged(); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory]
    [InlineData("VENUE", true)][InlineData("VENUE", false)]
    [InlineData("CREATOR", true)][InlineData("CREATOR", false)]
    [InlineData("ASSOCIATED", true)][InlineData("ASSOCIATED", false)]
    public async Task MixedOwnerStaffMustStillOwnScopedResource(string kind, bool owns)
    {
        await Actor(["OWNER", "STAFF"], [Permissions.ManageSupport, Permissions.ManageGeneralSupport]);
        await Ticket(venue: kind == "VENUE" ? 7 : null, tournament: kind == "VENUE" ? null : 9);
        await Grant(100, venue: kind == "VENUE" ? 7 : null, tournament: kind == "VENUE" ? null : 9);
        Ownership.Venues[7] = new(7, owns ? 1 : 99);
        Ownership.Tournaments[9] = new(9, kind == "CREATOR" && owns ? 1 : 99, 7, kind == "ASSOCIATED" && owns ? 1 : 99);
        Login(1); using var h = HarnessFor();
        if (owns) Assert.Equal(8, (await h.Service.ReplyAsync(10, Reply())).Conversation.Version);
        else { await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.ReplyAsync(10, Reply())); await Unchanged(); }
    }
    [Theory][InlineData("CUSTOMER")][InlineData("OPERATOR")]
    public async Task ClosedCannotReceiveReply(string caller)
    {
        if (caller == "OPERATOR") await Actor(["ADMIN"]); await Ticket(ConversationStatus.Closed); Login(caller == "CUSTOMER" ? 100 : 1); using var h = HarnessFor();
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.ReplyAsync(10, Reply())); await Unchanged();
    }
    [Fact]
    public async Task CustomerCannotReplyToAnotherCustomer()
    {
        await Ticket(customer: 101); Login(100); using var h = HarnessFor();
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.ReplyAsync(10, Reply())); await Unchanged();
    }
    [Theory][InlineData(ConversationStatus.Pending, null)][InlineData(ConversationStatus.InProgress, 1)][InlineData(ConversationStatus.InProgress, 2)]
    [InlineData(ConversationStatus.Resolved, null)][InlineData(ConversationStatus.Resolved, 1)][InlineData(ConversationStatus.Resolved, 2)]
    public async Task OperatorTakeoverKeepsResolvedAndDoesNotDoubleIncrement(ConversationStatus status, int? assigned)
    {
        await Actor(["ADMIN"]); await Ticket(status, assigned); Login(1); using var h = HarnessFor(); var r = await h.Service.ReplyAsync(10, Reply());
        Assert.Equal(8, r.Conversation.Version); Assert.Equal(status == ConversationStatus.Resolved ? "RESOLVED" : "OPEN", r.Conversation.Status);
        Assert.Equal(status == ConversationStatus.Resolved ? Old : null, r.Conversation.ResolvedAt);
        Assert.Equal(assigned == 1 ? Old : r.Message.SentAt, r.Conversation.AssignedAt);
        if (assigned == 1) Assert.Empty(await Db.Set<SupportConversationEvent>().ToListAsync());
        else CheckEvent(await Db.Set<SupportConversationEvent>().SingleAsync(), assigned.HasValue ? "REASSIGNED" : "ASSIGNED",
            status == ConversationStatus.Resolved ? "RESOLVED" : "OPEN", r.Conversation.Status, assigned, 1, 1);
    }
    [Fact]
    public async Task OperatorReplyDoesNotImportCreationTargetEligibilityRules()
    {
        await Actor(["ADMIN"]); await Ticket(); (await Db.Users.FindAsync(100))!.Status = UserStatus.Inactive;
        Db.UserRoles.RemoveRange(Db.UserRoles.Where(r => r.UserId == 100)); await Save(); Login(1); using var h = HarnessFor();
        Assert.Equal(100, (await h.Service.ReplyAsync(10, Reply())).Conversation.Customer.Id);
    }
    [Theory][InlineData(ConversationStatus.Pending, null)][InlineData(ConversationStatus.InProgress, 2)]
    [InlineData(ConversationStatus.Resolved, null)][InlineData(ConversationStatus.Resolved, 2)]
    public async Task ExplicitReopenIsMessageFreeAndOpenIsTrueNoOp(ConversationStatus status, int? assigned)
    {
        await Ticket(status, assigned); Login(100); using var h = HarnessFor(); var r = await h.Service.ReopenAsync(10, Reopen());
        Assert.Equal(status == ConversationStatus.Resolved ? 8 : 7, r.Version); Assert.Equal("OPEN", r.Status); Assert.Equal(assigned, r.AssignedStaff?.Id);
        Assert.Equal(assigned.HasValue ? Old : null, r.AssignedAt); Assert.Null(r.ResolvedAt); Assert.Empty(await Db.Messages.ToListAsync());
        if (status == ConversationStatus.Resolved)
        {
            var e = await Db.Set<SupportConversationEvent>().SingleAsync(); CheckEvent(e, "REOPENED", "RESOLVED", "OPEN", assigned, assigned, 100);
            Assert.Equal(e.CreatedAt, r.LastMessageAt); Assert.Equal(r.LastMessageAt, r.UpdatedAt);
        }
        else { Assert.Equal(Old, r.LastMessageAt); Assert.Equal(Old, r.UpdatedAt); Assert.Empty(await Db.Set<SupportConversationEvent>().ToListAsync()); }
        Assert.Equal(1, h.Stage.Saves);
    }
    [Theory][InlineData("CLOSED")][InlineData("OTHER_CUSTOMER")][InlineData("ADMIN_NOT_CUSTOMER")]
    public async Task ExplicitReopenCannotBecomeAdministrativeReopen(string kind)
    {
        if (kind == "ADMIN_NOT_CUSTOMER") await Actor(["ADMIN"]);
        await Ticket(kind == "CLOSED" ? ConversationStatus.Closed : ConversationStatus.Resolved, customer: kind == "OTHER_CUSTOMER" ? 101 : 100);
        Login(kind == "ADMIN_NOT_CUSTOMER" ? 1 : 100); using var h = HarnessFor();
        var ex = await Record.ExceptionAsync(() => h.Service.ReopenAsync(10, Reopen()));
        if (kind == "CLOSED") Assert.IsType<ConflictException>(ex); else Assert.IsType<SupportAccessDeniedException>(ex); await Unchanged();
    }
    [Theory][InlineData("MISSING")][InlineData("INVALID")][InlineData("DUPLICATE")][InlineData("UNAUTHENTICATED")]
    public async Task BothOperationsRejectInvalidIdentity(string kind)
    {
        await Ticket(); var claims = kind == "MISSING" ? [] : kind == "DUPLICATE" ? new[] { new Claim(ClaimTypes.NameIdentifier, "100"), new Claim(ClaimTypes.NameIdentifier, "101") } :
            new[] { new Claim(ClaimTypes.NameIdentifier, kind == "INVALID" ? "bad" : "100") };
        http.HttpContext!.User = new(new ClaimsIdentity(claims, kind == "UNAUTHENTICATED" ? null : "offline")); using var h = HarnessFor();
        await Assert.ThrowsAsync<SupportAuthenticationRequiredException>(() => h.Service.ReplyAsync(10, Reply()));
        await Assert.ThrowsAsync<SupportAuthenticationRequiredException>(() => h.Service.ReopenAsync(10, Reopen())); Assert.Empty(h.Store.Locked); await Unchanged();
    }
    [Theory][InlineData(UserStatus.Inactive)][InlineData(UserStatus.Banned)]
    public async Task InactiveActorCannotMutate(UserStatus status)
    {
        await Ticket(); (await Db.Users.FindAsync(100))!.Status = status; await Save(); Login(100); using var h = HarnessFor();
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.ReplyAsync(10, Reply()));
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.ReopenAsync(10, Reopen())); await Unchanged();
    }
    [Theory][InlineData(null)][InlineData(-1L)]
    public async Task MissingOrNegativeVersionRejectedWithoutTransaction(long? version)
    {
        Login(100); using var h = HarnessFor();
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.ReplyAsync(10, Reply(version)));
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.ReopenAsync(10, Reopen(version))); Assert.Empty(h.Connection.Transactions);
        var request = Reply(version); Assert.False(Validator.TryValidateObject(request, new(request), [], true));
        var reopen = Reopen(version); Assert.False(Validator.TryValidateObject(reopen, new(reopen), [], true));
    }
    [Theory][InlineData("\"bad\"")][InlineData("1.5")][InlineData("9223372036854775808")]
    public void MalformedJsonVersionCannotBecomeDefaultVersion(string value)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SendSupportMessageRequest>("{\"content\":\"ok\",\"expectedVersion\":" + value + "}", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ReopenSupportConversationRequest>("{\"expectedVersion\":" + value + "}", options));
    }
    [Theory][InlineData(0)][InlineData(10001)]
    public async Task ContentBoundsAreValidatedInService(int length)
    {
        Login(100); using var h = HarnessFor(); var request = Reply(); request.Content = length == 0 ? "   " : new string('x', length);
        await Assert.ThrowsAsync<ArgumentException>(() => h.Service.ReplyAsync(10, request)); Assert.Empty(h.Connection.Transactions);
    }
    [Fact]
    public async Task MaximumContentAndSpoofFieldsUseBackendValues()
    {
        await Ticket(); Login(100); using var h = HarnessFor();
        var request = JsonSerializer.Deserialize<SendSupportMessageRequest>("""{"content":"ok","expectedVersion":7,"senderId":1,"venueId":7,"messageType":"PRIVATE","isDeleted":true,"sentAt":"2000-01-01"}""", new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var r = await h.Service.ReplyAsync(10, request); Assert.Equal(100, r.Message.Sender.Id); Assert.Null(r.Conversation.VenueId); Assert.Equal("TEXT", r.Message.MessageType);
        request.Content = new string('x', 10000); request.ExpectedVersion = 8; Assert.Equal(9, (await h.Service.ReplyAsync(10, request)).Conversation.Version);
        Assert.All(await Db.Messages.ToListAsync(), m => Assert.False(m.IsDeleted));
    }
    [Theory][InlineData(false)][InlineData(true)]
    public async Task StaleVersionAndRequiredIncrementOverflowFailClosed(bool reopen)
    {
        await Ticket(reopen ? ConversationStatus.Resolved : ConversationStatus.Pending, version: long.MaxValue); Login(100); using var h = HarnessFor();
        await Assert.ThrowsAsync<ConflictException>(() => reopen ? h.Service.ReopenAsync(10, Reopen()) : (Task)h.Service.ReplyAsync(10, Reply()));
        await Assert.ThrowsAsync<ConflictException>(() => reopen ? h.Service.ReopenAsync(10, Reopen(long.MaxValue)) : (Task)h.Service.ReplyAsync(10, Reply(long.MaxValue)));
        Assert.Equal(long.MaxValue, (await Db.Conversations.SingleAsync()).Version); Assert.Empty(await Db.Messages.ToListAsync()); Assert.Empty(await Db.Set<SupportConversationEvent>().ToListAsync()); Assert.Equal(0, h.Stage.Saves);
    }
    [Fact]
    public async Task OpenNoOpStillChecksVersionAndCanRetainMaximumVersion()
    {
        await Ticket(version: long.MaxValue); Login(100); using var h = HarnessFor();
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.ReopenAsync(10, Reopen(7)));
        Assert.Equal(long.MaxValue, (await h.Service.ReopenAsync(10, Reopen(long.MaxValue))).Version);
    }
    [Fact]
    public async Task CompetingExpectedVersionsPermitOnlyOneOfflineLogicalOperation()
    {
        await Ticket(); Login(100); using var h = HarnessFor(); await h.Service.ReplyAsync(10, Reply());
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.ReplyAsync(10, Reply()));
        Assert.Single(await Db.Messages.ToListAsync()); Assert.Equal(1, h.Stage.Saves); // Sequential simulation, not MySQL concurrent scheduling.
    }
    [Theory][InlineData("GRANT")][InlineData("OWNERSHIP")][InlineData("PERMISSION")][InlineData("ACTOR")]
    public async Task FinalAuthorizationRejectsRevokedStagedReply(string change)
    {
        await OwnerTicket(); using var h = HarnessFor(); h.Store.AfterMessage = () => Revoke(change);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => h.Service.ReplyAsync(10, Reply())); await Unchanged(); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData(1213)][InlineData(1205)]
    public async Task RetryRebuildsLockedGraphAndRetainsOriginalExpectedVersion(int code)
    {
        await OwnerTicket(); using var h = HarnessFor(); h.Stage.SaveFailure = () => h.Stage.Saves == 1 ? SupportRecordingDb.Mysql(code) : null;
        Assert.Equal(8, (await h.Service.ReplyAsync(10, Reply())).Conversation.Version); Assert.Equal(2, h.Stage.Saves); Assert.Equal(1, h.PersistCalls);
        Assert.Equal(2, h.Store.Locked.Count); Assert.NotSame(h.Store.Locked[0], h.Store.Locked[1]); Assert.True(Ownership.Reads >= 4);
        Assert.Equal(new[] { "BEGIN:ReadCommitted", "LOCK", "SAVE", "ROLLBACK", "DISPOSE", "BEGIN:ReadCommitted", "LOCK", "SAVE", "COMMIT", "DISPOSE" }, h.Connection.Log);
        Assert.Single(await Db.Messages.ToListAsync()); Assert.Single(await Db.Set<SupportConversationEvent>().ToListAsync());
    }
    [Theory][InlineData("GRANT")][InlineData("OWNERSHIP")][InlineData("ACTOR")][InlineData("VERSION")]
    public async Task RetryCannotUseRevokedAuthorityOrRefreshExpectedVersion(string change)
    {
        await OwnerTicket(); using var h = HarnessFor(); h.Stage.SaveFailure = () =>
        {
            if (h.Stage.Saves != 1) return null;
            if (change == "VERSION") { Db.Conversations.Single().Version = 8; Db.SaveChanges(); Db.ChangeTracker.Clear(); } else Revoke(change);
            return SupportRecordingDb.Mysql(1213);
        };
        var ex = await Record.ExceptionAsync(() => h.Service.ReplyAsync(10, Reply()));
        if (change == "VERSION") Assert.IsType<ConflictException>(ex); else Assert.IsType<SupportAccessDeniedException>(ex);
        Assert.Equal(2, h.Connection.Transactions.Count); Assert.Equal(1, h.Stage.Saves); Assert.Equal(0, h.PersistCalls);
        Assert.Empty(await Db.Messages.ToListAsync()); Assert.Empty(await Db.Set<SupportConversationEvent>().ToListAsync());
    }
    [Theory][InlineData("DROP_EVENT")][InlineData("DUP_EVENT")][InlineData("DROP_MESSAGE")]
    public async Task IncompleteOperationNeverReachesSave(string fault)
    {
        await Ticket(ConversationStatus.Resolved, 2); Login(100); using var h = HarnessFor(); h.Store.Fault = fault;
        await Assert.ThrowsAsync<ConflictException>(() => h.Service.ReplyAsync(10, Reply())); await Unchanged(); Assert.Equal(0, h.Stage.Saves);
    }
    [Theory][InlineData(true)][InlineData(false)]
    public async Task UncertainCommitAndFailedCleanupNeverReplayOrReuseScope(bool commit)
    {
        await Ticket(); Login(100); using var h = HarnessFor();
        if (commit) h.Connection.CommitFailure = SupportRecordingDb.Mysql(1213);
        else { h.Stage.SaveFailure = () => SupportRecordingDb.Mysql(1205); h.Connection.RollbackFailure = new InvalidOperationException("offline cleanup failure"); }
        var ex = await Record.ExceptionAsync(() => h.Service.ReplyAsync(10, Reply()));
        if (commit) Assert.IsType<SupportCommitOutcomeUnknownException>(ex); else Assert.IsType<SupportTransactionUnavailableException>(ex);
        h.Connection.CommitFailure = null; h.Connection.RollbackFailure = null; h.Stage.SaveFailure = null;
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => h.Service.ReplyAsync(10, Reply()));
        Assert.Single(h.Store.Locked); Assert.Single(h.Connection.Transactions); Assert.Equal(commit ? 1 : 0, h.PersistCalls);
        // InMemory bridge can already persist before an uncertain commit; not rollback proof.
    }
    [Theory][InlineData(1213)][InlineData(1205)]
    public async Task MaximumThreeAttemptsOnRetryableFailure(int code)
    {
        await Ticket(); Login(100); using var h = HarnessFor(); h.Stage.SaveFailure = () => SupportRecordingDb.Mysql(code);
        await Assert.ThrowsAsync<SupportTransactionUnavailableException>(() => h.Service.ReplyAsync(10, Reply()));
        Assert.Equal(3, h.Store.Locked.Count); Assert.Equal(3, h.Stage.Saves); await Unchanged();
    }
    [Theory][InlineData(1062)][InlineData(1045)]
    public async Task OtherProviderErrorsAreNotRetriedOrMappedToSuccess(int code)
    {
        await Ticket(); Login(100); using var h = HarnessFor(); h.Stage.SaveFailure = () => SupportRecordingDb.Mysql(code);
        await Assert.ThrowsAsync<MySql.Data.MySqlClient.MySqlException>(() => h.Service.ReplyAsync(10, Reply())); Assert.Single(h.Store.Locked); await Unchanged();
    }
    [Fact]
    public async Task MissingConversationNeverSaves()
    {
        Login(100); using var h = HarnessFor(); await Assert.ThrowsAsync<KeyNotFoundException>(() => h.Service.ReplyAsync(10, Reply()));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => h.Service.ReopenAsync(10, Reopen())); Assert.Equal(0, h.Stage.Saves);
    }
    [Fact]
    public async Task CanonicalLegacyAndReopenActionsUseSharedSecureServiceAndSafeResponses()
    {
        await Ticket(); Login(100); using var h = HarnessFor(); var canonical = new SupportReplyController(h.Service);
        var result = Assert.IsType<ObjectResult>((await canonical.Reply(10, Reply(), CancellationToken.None)).Result); Assert.Equal(201, result.StatusCode);
        Privacy(Assert.IsType<SupportReplyResponse>(result.Value));
        var legacy = new SupportChatController(null!, null!, null!, h.Service) { ControllerContext = new() { HttpContext = http.HttpContext! } };
        var old = Assert.IsType<OkObjectResult>((await legacy.SendCustomerMessage(10, Reply(8))).Result);
        var dto = Assert.IsType<SupportLegacyReplyResponse>(old.Value); Assert.Equal(9, dto.Version); Assert.Equal(100, dto.SenderId); Assert.True(dto.Id > 0);
        Assert.IsType<OkObjectResult>((await legacy.SendStaffMessage(10, Reply(9))).Result); // Prefix cannot grant or restrict authority.
        var reopened = Assert.IsType<OkObjectResult>((await canonical.Reopen(10, Reopen(10), CancellationToken.None)).Result);
        Assert.Equal(10, Assert.IsType<SupportConversationResponse>(reopened.Value).Version);
        Assert.All(typeof(MessageDto).GetProperties(), p => Assert.NotNull(typeof(SupportLegacyReplyResponse).GetProperty(p.Name)));
        Assert.Null(typeof(MessageDto).GetProperty("Version"));
    }
    [Fact]
    public void RoutesContractsAndRegistrationHaveNoLegacyBypassOrCollision()
    {
        Assert.NotNull(typeof(SupportReplyController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.Equal(typeof(SupportExceptionFilter), typeof(SupportReplyController).GetCustomAttribute<ServiceFilterAttribute>()!.ServiceType);
        var methods = typeof(SupportReplyController).GetMethods(); Assert.Equal(2, methods.SelectMany(m => m.GetCustomAttributes<HttpPostAttribute>()).Count());
        Assert.Single(methods.SelectMany(m => m.GetCustomAttributes<HttpPutAttribute>()));
        foreach (var name in new[] { "SendCustomerMessage", "SendStaffMessage" })
        { var action = typeof(SupportChatController).GetMethod(name)!; Assert.Null(action.GetCustomAttribute<AuthorizeAttribute>()); Assert.NotNull(action.GetCustomAttribute<ServiceFilterAttribute>()); }
        var routes = new[] { typeof(SupportChatController), typeof(SupportReplyController), typeof(SupportCreationController), typeof(SupportReadController) }
            .SelectMany(t => t.GetMethods()).SelectMany(m => m.GetCustomAttributes<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>()).SelectMany(a => a.HttpMethods.Select(v => v + ":" + a.Template)).ToArray();
        Assert.Equal(routes.Length, routes.Distinct().Count()); Assert.Null(typeof(SupportChatController).Assembly.GetType("SportHub.API.Services.Interfaces.ISupportChatService"));
        Assert.All(typeof(ISupportReplyService).GetMethods().SelectMany(m => m.GetParameters()), p => Assert.DoesNotContain(p.Name!, new[] { "actorId", "permissions", "role" }));
        var services = new ServiceCollection(); services.AddLogging(); services.AddOptions(); services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddSupportInfrastructure(); services.AddSupportReplies(); using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope(); Assert.IsType<SupportReplyService>(scope.ServiceProvider.GetRequiredService<ISupportReplyService>());
    }
    private async Task OwnerTicket()
    { await Actor(["OWNER"], [Permissions.ManageSupport]); await Ticket(venue: 7); await Grant(100, venue: 7); Ownership.Venues[7] = new(7, 1); Login(1); }
    private void Revoke(string change)
    {
        if (change == "GRANT") Db.RemoveRange(Db.Set<SupportContactGrant>());
        if (change == "OWNERSHIP") Ownership.Venues[7] = new(7, 99);
        if (change == "PERMISSION") Db.RolePermissions.RemoveRange(Db.RolePermissions);
        if (change == "ACTOR") Db.Users.Single(u => u.Id == 1).Status = UserStatus.Inactive;
        Db.SaveChanges(); Db.ChangeTracker.Clear(); // Test-only simulation of another administrative commit.
    }
    private async Task Unchanged()
    { Assert.Equal(7, (await Db.Conversations.AsNoTracking().SingleAsync()).Version); Assert.Empty(await Db.Messages.ToListAsync()); Assert.Empty(await Db.Set<SupportConversationEvent>().ToListAsync()); }
    private static void CheckEvent(SupportConversationEvent e, string type, string old, string next, int? oldAssignee, int? nextAssignee, int actor)
    { Assert.Equal(type, e.EventType); Assert.Equal(old, e.OldStatus); Assert.Equal(next, e.NewStatus); Assert.Equal(oldAssignee, e.OldAssigneeId);
        Assert.Equal(nextAssignee, e.NewAssigneeId); Assert.Equal(actor, e.ActorUserId); Assert.Equal(10, e.ConversationId); Assert.Equal(DateTimeKind.Utc, e.CreatedAt.Kind); Assert.True(e.Note!.Length <= 500); }
    private static void Privacy(SupportReplyResponse result)
    { var text = JsonSerializer.Serialize(result); foreach (var word in new[] { "Email", "Phone", "PasswordHash", "AuthProviders", "GrantedByUserId", "RolePermissions", "@example.invalid" }) Assert.DoesNotContain(word, text); }
    private sealed class Harness : IDisposable
    {
        public readonly SupportRecordingConnection Connection = new(); public readonly SupportRecordingDb Stage; public readonly Store Store; public readonly SupportReplyService Service; public int PersistCalls;
        public Harness(AppDbContext backend, ISupportAccessPolicy policy, IHttpContextAccessor http)
        {
            Stage = new(Connection); Stage.Users = backend.Users; // Test-only query seam. Production uses one scoped context.
            Store = new(Stage, backend, Connection); var actor = new SupportActorContext(http, backend); var clock = new Clock();
            Service = new(Stage, actor, policy, Store, new SupportEventWriter(actor, Store, clock, Stage), new SupportTransaction(Stage), clock);
            Stage.SaveImplementation = async token =>
            {
                var source = Stage.ChangeTracker.Entries<Conversation>().Single();
                var messages = Stage.ChangeTracker.Entries<Message>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToArray();
                var events = Stage.ChangeTracker.Entries<SupportConversationEvent>().Where(e => e.State == EntityState.Added).Select(e => e.Entity).ToArray();
                Assert.All(messages, m => Assert.Equal(0, m.Id)); var state = source.State; var original = source.Property(c => c.Version).OriginalValue;
                backend.Attach(source.Entity); backend.Entry(source.Entity).State = state; backend.Entry(source.Entity).Property(c => c.Version).OriginalValue = original;
                backend.AddRange(messages); backend.AddRange(events); PersistCalls++;
                var count = await backend.SaveChangesAsync(token); backend.ChangeTracker.Clear(); return count;
            };
        }
        public void Dispose() { Stage.Dispose(); Connection.Dispose(); }
    }
    private sealed class Store(AppDbContext stage, AppDbContext backend, SupportRecordingConnection connection) : ISupportWorkflowStore
    {
        private readonly SupportWorkflowStore inner = new(stage); public readonly List<Conversation> Locked = []; public Action? AfterMessage; public string? Fault;
        public IQueryable<Conversation> Conversations => backend.Conversations.AsNoTracking(); public IQueryable<Message> PublicMessages => inner.PublicMessages;
        public IQueryable<SupportConversationEvent> Events => inner.Events; public IQueryable<SupportContactGrant> Grants => backend.Set<SupportContactGrant>().AsNoTracking();
        public async Task<Conversation?> LockConversationAsync(int id, CancellationToken token = default)
        {
            Assert.NotNull(stage.Database.CurrentTransaction); Assert.Empty(stage.ChangeTracker.Entries()); connection.Log.Add("LOCK");
            var c = await backend.Conversations.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, token);
            if (c != null) { stage.Attach(c); Locked.Add(c); } return c; // Fresh row tracking seam, not a real lock.
        }
        public void StageMessage(Message m) { if (Fault != "DROP_MESSAGE") inner.StageMessage(m); AfterMessage?.Invoke(); }
        public void StageEvent(SupportConversationEvent e)
        {
            if (Fault != "DROP_EVENT") inner.StageEvent(e);
            if (Fault == "DUP_EVENT") inner.StageEvent(new() { ConversationId = e.ConversationId, ActorUserId = e.ActorUserId, EventType = e.EventType, NewStatus = e.NewStatus });
        }
        public void StageConversation(Conversation c) => throw new InvalidOperationException("Persisted reply must never StageConversation.");
        public void StageGrant(SupportContactGrant g) => throw new NotSupportedException(); public void StageGrantRemoval(SupportContactGrant g) => throw new NotSupportedException();
    }
    private sealed class Clock : TimeProvider
    {
        private long reads;
        public override DateTimeOffset GetUtcNow() => new(new DateTime(2026, 11, 24, 10, 11, 12, DateTimeKind.Utc).AddTicks(10 * Interlocked.Increment(ref reads)));
    }
}
