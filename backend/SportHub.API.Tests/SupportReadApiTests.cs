using System.Linq.Expressions;
using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;
using SportHub.API.Controllers;
using SportHub.API.Data;
using SportHub.API.Data.ReadModels;
using SportHub.API.DTOs.Support;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using SportHub.API.Services.Interfaces;
using Xunit;
using Xunit.Abstractions;

namespace SportHub.API.Tests;

public sealed class SupportReadApiTests(ITestOutputHelper output) : SupportPolicyFixture(queryOwnership: true)
{
    private readonly HttpContextAccessor http = new() { HttpContext = new DefaultHttpContext() };
    private void Login(int id) => http.HttpContext!.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id.ToString())], "offline"));
    private SupportReadService Service() => new(Db, new SupportActorContext(http, Db), Policy);
    private async Task Tickets()
    {
        await Conversation(10); await Conversation(11, customer: 101); await Conversation(12, venue: 7);
        await Conversation(13, customer: 101, venue: 8, assignee: 1);
        var time = new DateTime(2026, 11, 24, 0, 0, 0, DateTimeKind.Utc);
        foreach (var c in await Db.Conversations.ToListAsync()) c.LastMessageAt = time;
        await Save();
    }
    [Fact]
    public async Task CustomerOwnOnlyAndLegacyListKeepsArrayShape()
    {
        await Tickets(); Login(100);
        var page = await Service().MyAsync(0, 1);
        Assert.Equal(2, page.TotalElements); Assert.Equal(12, Assert.Single(page.Content).Id);
        Assert.Equal(new[] { 12, 10 }, (await Service().LegacyMyAsync()).Select(c => c.Id));
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().DetailAsync(11));
        Assert.Equal(10, (await Service().DetailAsync(10)).Id);
    }
    [Theory]
    [InlineData("ADMIN", "", 4)]
    [InlineData("STAFF", "VIEW_GENERAL_SUPPORT", 2)]
    [InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", 2)]
    [InlineData("OWNER", "VIEW_SUPPORT", 0)]
    [InlineData("OWNER,STAFF", "VIEW_GENERAL_SUPPORT", 2)]
    public async Task InboxFiltersBeforeCountAndPage(string roles, string permission, int total)
    {
        await Actor(roles.Split(','), permission.Length == 0 ? [] : [permission]); await Tickets(); Login(1);
        var page = await Service().InboxAsync(null, 0, 1);
        Assert.Equal(total, page.TotalElements);
        Assert.Equal(total == 0 ? [] : new[] { roles == "ADMIN" ? 13 : 11 }, page.Content.Select(c => c.Id));
        var tail = await Service().InboxAsync(null, 1, 1);
        Assert.Equal(total == 0 ? [] : new[] { roles == "ADMIN" ? 12 : 10 }, tail.Content.Select(c => c.Id));
    }
    [Theory]
    [InlineData("ADMIN")][InlineData("USER")]
    public async Task InactiveActorsDenied(string role)
    {
        await Actor([role], [], UserStatus.Inactive); Login(1);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().MyAsync(0, 10));
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().InboxAsync(null, 0, 10));
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().CustomersAsync(null, 0, 10));
    }
    [Theory]
    [InlineData("MISSING")][InlineData("INVALID")][InlineData("DUPLICATE")][InlineData("UNAUTHENTICATED")]
    public async Task InvalidPrincipalCannotRead(string kind)
    {
        var claims = kind == "MISSING" ? Array.Empty<Claim>() : kind == "DUPLICATE" ?
            new[] { new Claim(ClaimTypes.NameIdentifier, "100"), new Claim(ClaimTypes.NameIdentifier, "101") } :
            new[] { new Claim(ClaimTypes.NameIdentifier, kind == "INVALID" ? "bad" : "100") };
        http.HttpContext!.User = new(new ClaimsIdentity(claims, kind == "UNAUTHENTICATED" ? null : "offline"));
        await Assert.ThrowsAsync<SupportAuthenticationRequiredException>(() => Service().MyAsync(0, 10));
    }
    [Theory]
    [InlineData("STAFF")][InlineData("OWNER")]
    public async Task ExactGrantRequiredAndAssignmentNeverAuthorizes(string role)
    {
        await Actor([role], [Permissions.ViewSupport]); await Tickets(); Login(1);
        Db.Venues.Add(new Venue { Id = 7, OwnerId = 1, Name = "offline" }); await Save();
        await Grant(100, venue: 7); await Grant(101, venue: 7); // Does not match ticket 13's venue 8.
        var page = await Service().InboxAsync(null, 0, 10);
        Assert.Equal(12, Assert.Single(page.Content).Id); Assert.Equal(1, page.TotalElements);
        Assert.Equal(12, (await Service().DetailAsync(12)).Id);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().DetailAsync(13));
        Assert.Empty(await Service().LegacyInboxAsync(true));
        Db.Set<SupportContactGrant>().RemoveRange(Db.Set<SupportContactGrant>()); await Save();
        Assert.Empty((await Service().InboxAsync(null, 0, 10)).Content);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().DetailAsync(12));
    }
    [Fact]
    public async Task LegacyInboxesUseGeneralPolicyAndAssignmentIsOnlyAnAdditionalFilter()
    {
        await Actor(["STAFF"], [Permissions.ViewGeneralSupport]); await Tickets(); Login(1);
        Assert.Equal(new[] { 11, 10 }, (await Service().LegacyInboxAsync(false)).Select(c => c.Id));
        Assert.Empty(await Service().LegacyInboxAsync(true));
        var c = await Db.Conversations.FindAsync(10); c!.AssignedStaffId = 1; await Save();
        Assert.Equal(10, Assert.Single(await Service().LegacyInboxAsync(true)).Id);
    }
    [Fact]
    public async Task MissingResourceIs404AndPrivateEventsAreNotReturned()
    {
        await Tickets(); Login(100);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => Service().DetailAsync(999));
        Db.Set<SupportConversationEvent>().Add(new() { ConversationId = 10, ActorUserId = 100, EventType = "CREATED", NewStatus = "OPEN", Note = "internal audit reason" }); await Save();
        Assert.DoesNotContain("internal audit reason", JsonSerializer.Serialize(await Service().DetailAsync(10)));
    }
    [Fact]
    public async Task MessagesExcludeDeletedFromCountAndPageAndKeepPaginationContracts()
    {
        await Tickets(); Login(100);
        var time = DateTime.UtcNow;
        foreach (var id in new[] { 1, 2, 3 }) Db.Messages.Add(new() { Id = id, ConversationId = 10, SenderId = 100, Content = "message" + id, SentAt = time, IsDeleted = id == 3 });
        await Save();
        var first = await Service().MessagesAsync(10, 0, 1);
        Assert.Equal(2, first.TotalElements); Assert.Equal(2, Assert.Single(first.Content).Id); Assert.Equal(0, first.Number);
        var legacy = await Service().LegacyMessagesAsync(10, 1, 1);
        Assert.Equal(1, legacy.Page); Assert.Equal(2, legacy.TotalItems); Assert.Equal(2, Assert.Single(legacy.Items).Id);
        Assert.Equal(new[] { 1, 2 }, (await Service().LegacyMessagesAsync(10, 1, 20)).Items.Select(m => m.Id));
        Assert.Equal(new[] { 2, 1 }, (await Service().MessagesAsync(10, 0, 30)).Content.Select(m => m.Id));
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Service().MessagesAsync(11, 0, 30));
        Assert.Equal(100, (await Service().LegacyMessagesAsync(10, 1, 101)).Size);
    }
    [Theory]
    [InlineData("ADMIN", "", 2)]
    [InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", 2)]
    [InlineData("STAFF", "VIEW_GENERAL_SUPPORT", 1)]
    [InlineData("OWNER", "VIEW_SUPPORT", 1)]
    public async Task CustomerSearchUsesReviewedContactPolicyAndSafeSummary(string role, string permission, int total)
    {
        await Actor([role], permission.Length == 0 ? [] : [permission]); Login(1);
        await Grant(100, venue: 7); Db.Venues.Add(new() { Id = 7, OwnerId = 1, Name = "offline" });
        Db.UserProfiles.Add(new() { UserId = 100, FullName = "Offline Customer", Phone = "PRIVATE_PHONE" }); await Save();
        var result = await Service().CustomersAsync(null, 0, 10);
        Assert.Equal(total, result.TotalElements);
        var json = JsonSerializer.Serialize(result);
        foreach (var secret in new[] { "Email", "Phone", "Password", "PRIVATE_PHONE", "@example.invalid", "AuthProviders" }) Assert.DoesNotContain(secret, json);
        Assert.Contains("Offline Customer", json);
    }
    [Theory]
    [InlineData("name")][InlineData("email")][InlineData("fullName")]
    public async Task CustomerKeywordTrimsAndMatchesSupportedFields(string field)
    {
        await Actor(["ADMIN"]); Login(1);
        var user = await Db.Users.FindAsync(100);
        if (field == "name") user!.Username = "Needle";
        else if (field == "email") user!.Email = "Needle@example.invalid";
        else Db.UserProfiles.Add(new() { UserId = 100, FullName = "Needle" });
        await Save();
        Assert.Equal(100, Assert.Single((await Service().CustomersAsync("  NEEDLE  ", 0, 10)).Content).Id);
    }
    [Theory]
    [InlineData("%")][InlineData("_")]
    public async Task CustomerSearchTreatsWildcardsLiterally(string term)
    {
        await Actor(["ADMIN"]); Login(1);
        var u = await Db.Users.FindAsync(100); u!.Username = "prefix" + term + "suffix"; await Save();
        Assert.Equal(100, Assert.Single((await Service().CustomersAsync(term, 0, 10)).Content).Id);
    }
    [Theory]
    [InlineData("!", "%!!%")][InlineData("a!%_b", "%a!!!%!_b%")]
    public async Task EscapeCharacterHasCorrectMySqlPatternDespiteInMemoryFalseNegative(string term, string expectedPattern)
    {
        await Actor(["ADMIN"]); Login(1);
        (await Db.Users.FindAsync(100))!.Username = "prefix" + term + "suffix"; await Save();
        // Installed InMemory LIKE evaluator drops repeated escape characters. Record its
        // false negative explicitly; do not change production SQL to accommodate this fixture.
        Assert.Empty((await Service().CustomersAsync(term, 0, 10)).Content);
        using var mysql = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=translation_only;User ID=unused;Pooling=false").Options);
        var sql = SupportReadQueries.Users(SupportReadQueries.Keyword(mysql.Users.AsNoTracking(), term)
            .OrderBy(u => u.Username).ThenBy(u => u.Id).Take(10)).ToQueryString();
        Assert.Contains(expectedPattern, sql); Assert.Contains("ESCAPE '!'", sql);
        Assert.Equal(System.Data.ConnectionState.Closed, mysql.Database.GetDbConnection().State);
        output.WriteLine("InMemory false negative; MySQL translation only (runtime NOT RUN): {0}", sql);
    }
    [Fact]
    public async Task SearchEligibilityFilteringPrecedesPagination()
    {
        await Actor(["ADMIN"]); Login(1);
        (await Db.Users.FindAsync(100))!.Status = UserStatus.Inactive; await Save();
        var result = await Service().CustomersAsync(null, 0, 1);
        Assert.Equal(1, result.TotalElements); Assert.Equal(101, Assert.Single(result.Content).Id);
        Db.UserRoles.RemoveRange(Db.UserRoles.Where(r => r.UserId == 101)); await Save();
        Assert.Empty((await Service().CustomersAsync(null, 0, 1)).Content);
    }
    [Theory]
    [InlineData(-1, 10)][InlineData(0, 0)][InlineData(0, 101)][InlineData(int.MaxValue, 100)]
    public async Task CanonicalPaginationRejectsInvalidValues(int page, int size)
    {
        Login(100);
        await Assert.ThrowsAsync<ArgumentException>(() => Service().MyAsync(page, size));
        await Assert.ThrowsAsync<ArgumentException>(() => Service().CustomersAsync(null, page, size));
        await Assert.ThrowsAsync<ArgumentException>(() => Service().MessagesAsync(10, page, size));
    }
    [Theory]
    [InlineData(0, 20)][InlineData(1, 0)][InlineData(int.MaxValue, 100)]
    public async Task LegacyPaginationRejectsInvalidValues(int page, int size)
    { Login(100); await Assert.ThrowsAsync<ArgumentException>(() => Service().LegacyMessagesAsync(10, page, size)); }
    [Fact]
    public async Task InvalidSearchOrStatusRejectedAndEmptyPagesRemainWellFormed()
    {
        await Actor(["ADMIN"]); Login(1);
        await Assert.ThrowsAsync<ArgumentException>(() => Service().CustomersAsync(new string('x', 101), 0, 10));
        await Assert.ThrowsAsync<ArgumentException>(() => Service().InboxAsync("INVALID", 0, 10));
        var empty = await Service().InboxAsync(null, 0, 10);
        Assert.Equal(0, empty.TotalElements); Assert.Equal(0, empty.TotalPages); Assert.True(empty.Empty); Assert.True(empty.Last);
    }
    [Fact]
    public async Task StatusFilterUsesApprovedNumericCompatibility()
    {
        await Actor(["ADMIN"]); await Tickets(); Login(1);
        (await Db.Conversations.FindAsync(10))!.Status = ConversationStatus.InProgress;
        (await Db.Conversations.FindAsync(11))!.Status = ConversationStatus.Resolved;
        (await Db.Conversations.FindAsync(12))!.Status = ConversationStatus.Closed; await Save();
        Assert.Equal(2, (await Service().InboxAsync("OPEN", 0, 10)).TotalElements);
        Assert.Equal(11, Assert.Single((await Service().InboxAsync("RESOLVED", 0, 10)).Content).Id);
        Assert.Equal(12, Assert.Single((await Service().InboxAsync("CLOSED", 0, 10)).Content).Id);
    }
    [Theory]
    [InlineData(3)][InlineData(4)]
    public async Task ActorRecheckFailsClosedAndNewOperationRebuildsPolicy(int boundary)
    {
        await Actor(["ADMIN"]); await Tickets(); Login(1);
        Assert.Equal(4, (await Service().InboxAsync(null, 0, 10)).TotalElements);
        var actual = new SupportActorContext(http, Db);
        var hook = new RecheckingActor(actual, async () => await ChangeActor(u => u.Status = UserStatus.Inactive), boundary);
        var service = new SupportReadService(Db, hook, Policy);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => service.InboxAsync(null, 0, 10));
    }
    [Fact]
    public async Task RevokedGrantAtResponseBoundaryRejectsWholePage()
    {
        await Actor(["STAFF"], [Permissions.ViewSupport]); await Tickets(); await Grant(100, venue: 7); Login(1);
        var hook = new RecheckingActor(new SupportActorContext(http, Db), async () =>
        { Db.RemoveRange(Db.Set<SupportContactGrant>()); await Save(); }, 4);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => new SupportReadService(Db, hook, Policy).InboxAsync(null, 0, 10));
    }
    [Fact]
    public void AllGetRoutesUsePolicyServiceAndWriteRouteAttributesStayUnchanged()
    {
        Assert.NotNull(typeof(SupportChatController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.NotNull(typeof(SupportReadController).GetCustomAttribute<AuthorizeAttribute>());
        Assert.Equal(5, typeof(SupportReadController).GetMethods().Count(m => m.GetCustomAttribute<HttpGetAttribute>() != null));
        foreach (var m in typeof(SupportChatController).GetMethods().Where(m => m.GetCustomAttribute<HttpGetAttribute>() != null))
        { Assert.Null(m.GetCustomAttribute<AuthorizeAttribute>()); Assert.NotNull(m.GetCustomAttribute<ServiceFilterAttribute>()); }
        foreach (var m in typeof(SupportReadController).GetMethods().Where(m => m.GetCustomAttribute<HttpGetAttribute>() != null))
            Assert.Null(m.GetCustomAttribute<AuthorizeAttribute>());
        foreach (var name in new[] { "SendCustomerMessage", "SendStaffMessage" })
        {
            var m = typeof(SupportChatController).GetMethod(name)!;
            Assert.Null(m.GetCustomAttribute<AuthorizeAttribute>()); Assert.NotNull(m.GetCustomAttribute<ServiceFilterAttribute>());
        }
        foreach (var name in new[] { "AssignConversation", "UpdateConversationStatus" })
        {
            var m = typeof(SupportChatController).GetMethod(name)!;
            Assert.Null(m.GetCustomAttribute<AuthorizeAttribute>()); Assert.NotNull(m.GetCustomAttribute<ServiceFilterAttribute>());
        }
        Assert.All(typeof(ISupportReadService).GetMethods().SelectMany(m => m.GetParameters()), p => Assert.DoesNotContain(p.Name!, new[] { "actorId", "userId", "roles", "permissions" }));
    }
    [Fact]
    public async Task ActualLegacyGetActionsDelegateToAuthenticatedReadService()
    {
        await Actor(["STAFF"], [Permissions.ViewGeneralSupport]); await Tickets(); Login(1);
        var controller = new SupportChatController(null!, Service(), null!, null!)
        { ControllerContext = new ControllerContext { HttpContext = http.HttpContext! } };
        Assert.IsType<OkObjectResult>((await controller.GetCustomerConversations()).Result);
        var inbox = Assert.IsType<OkObjectResult>((await controller.GetUnassignedConversations()).Result);
        Assert.Equal(2, Assert.IsType<List<SportHub.API.DTOs.ConversationDto>>(inbox.Value).Count);
        Assert.IsType<OkObjectResult>((await controller.GetAssignedConversations()).Result);
        Assert.IsType<OkObjectResult>(await controller.GetMessages(10));
        Assert.IsType<OkObjectResult>((await controller.GetStaffMessages(10)).Result);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => controller.GetMessages(13));
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => controller.GetStaffMessages(13));
        http.HttpContext!.User = new ClaimsPrincipal(new ClaimsIdentity());
        await Assert.ThrowsAsync<SupportAuthenticationRequiredException>(() => controller.GetCustomerConversations());
        await Assert.ThrowsAsync<SupportAuthenticationRequiredException>(() => controller.GetUnassignedConversations());
        await Assert.ThrowsAsync<SupportAuthenticationRequiredException>(() => controller.GetAssignedConversations());
    }
    [Fact]
    public async Task CanonicalActionsUseSamePolicyServiceAndDeclaredDefaults()
    {
        await Actor(["ADMIN"]); await Tickets(); Login(1);
        var controller = new SupportReadController(Service());
        Assert.Equal(4, (await controller.Inbox()).TotalElements);
        Assert.Equal(2, (await controller.Customers()).TotalElements);
        Assert.Empty((await controller.My()).Content);
        Assert.Equal(10, (await controller.Detail(10, CancellationToken.None)).Id);
        var messages = await controller.Messages(10);
        Assert.Equal(0, messages.Number); Assert.Equal(30, messages.Size);
        Assert.Equal(10, (await controller.Inbox()).Size);
        var routes = typeof(SupportChatController).GetMethods().Select(m => m.GetCustomAttribute<HttpGetAttribute>()?.Template)
            .Concat(typeof(SupportReadController).GetMethods().Select(m => m.GetCustomAttribute<HttpGetAttribute>()?.Template)).Where(r => r != null).ToArray();
        Assert.Equal(10, routes.Length); Assert.Equal(10, routes.Distinct().Count());
        Assert.DoesNotContain(routes, r => r!.Contains("events", StringComparison.Ordinal));
    }
    [Fact]
    public void RealReadRegistrationResolvesWithoutHostOrDatabase()
    {
        var services = new ServiceCollection(); services.AddLogging(); services.AddOptions();
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddSupportInfrastructure(); services.AddSupportReads();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope(); Assert.IsType<SupportReadService>(scope.ServiceProvider.GetRequiredService<ISupportReadService>());
    }
    [Fact]
    public void MySqlTranslatesLikeEscapeAndFullPrivacySafeProjectionsWithoutConnecting()
    {
        using var mysql = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=translation_only;User ID=unused;Pooling=false").Options);
        var search = SupportReadQueries.Keyword(mysql.Users.AsNoTracking(), "  A!%_B  ");
        var sql = SupportReadQueries.Users(search.OrderBy(u => u.Username).ThenBy(u => u.Id).Skip(1).Take(10)).ToQueryString();
        Assert.Contains("ESCAPE '!'", sql); Assert.Contains("a!!!%!_b", sql);
        Assert.DoesNotContain("PasswordHash", sql); Assert.DoesNotContain("Phone", sql); Assert.DoesNotContain("AuthProviders", sql);
        Assert.Contains("LOWER", sql); Assert.Contains("FullName", sql);
        var convSql = SupportReadQueries.Conversations(SupportReadQueries.Ordered(mysql.Conversations).Skip(0).Take(10)).ToQueryString();
        var messageSql = SupportReadQueries.Messages(mysql.Messages.Where(m => !m.IsDeleted).OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id).Take(30)).ToQueryString();
        Assert.DoesNotContain("PasswordHash", convSql); Assert.DoesNotContain("PasswordHash", messageSql);
        Assert.Contains("IsDeleted", messageSql); Assert.Contains("LIMIT", convSql);
        Assert.Equal(System.Data.ConnectionState.Closed, mysql.Database.GetDbConnection().State);
        output.WriteLine("SEARCH:\n{0}\nCONVERSATIONS:\n{1}\nMESSAGES:\n{2}", sql, convSql, messageSql);
    }
    [Theory]
    [InlineData("Inbox")][InlineData("Visible")]
    public async Task ActualReadAuthorizationCompositionTranslatesBeforePagination(string method)
    {
        await Actor(["OWNER"], [Permissions.ViewSupport]); Login(1);
        var task = (Task<IQueryable<Conversation>>)typeof(SupportReadService).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(Service(), new object[] { 1, CancellationToken.None })!;
        var query = await task;
        using var mysql = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=translation_only;User ID=unused;Pooling=false").Options);
        var translated = mysql.Conversations.AsQueryable().Provider.CreateQuery<Conversation>(new MySqlSources(mysql).Visit(query.Expression));
        var sql = SupportReadQueries.Conversations(SupportReadQueries.Ordered(translated).Skip(1).Take(10)).ToQueryString();
        Assert.Contains("EXISTS", sql); Assert.Contains("SupportContactGrants", sql); Assert.Contains("tournaments", sql);
        Assert.Contains("OperatorId", sql); Assert.Contains("CustomerId", sql); Assert.Contains("created_by", sql);
        Assert.True(sql.IndexOf("WHERE", StringComparison.Ordinal) < sql.IndexOf("LIMIT", StringComparison.Ordinal));
        var parent = translated.Where(c => c.Id == 10);
        var messages = mysql.Messages.Where(m => m.ConversationId == 10 && !m.IsDeleted && parent.Any(c => c.Id == m.ConversationId));
        var messageSql = SupportReadQueries.Messages(messages.OrderByDescending(m => m.SentAt).ThenByDescending(m => m.Id).Take(30)).ToQueryString();
        Assert.Contains("SupportContactGrants", messageSql); Assert.Contains("IsDeleted", messageSql);
        Assert.Contains("COUNT(", messages.GroupBy(m => 1).Select(g => g.Count()).ToQueryString());
        Assert.Equal(System.Data.ConnectionState.Closed, mysql.Database.GetDbConnection().State);
        output.WriteLine("ACTUAL {0}:\n{1}\nMESSAGES:\n{2}", method, sql, messageSql);
    }
    private sealed class MySqlSources(AppDbContext mysql) : ExpressionVisitor
    {
        private Expression? Source(Type type) => type == typeof(Conversation) ? mysql.Conversations.AsQueryable().Expression :
            type == typeof(SupportContactGrant) ? mysql.Set<SupportContactGrant>().AsQueryable().Expression :
            type == typeof(Venue) ? mysql.Venues.AsQueryable().Expression :
            type == typeof(SupportTournamentOwnershipRow) ? mysql.Set<SupportTournamentOwnershipRow>().AsQueryable().Expression : null;
        protected override Expression VisitExtension(Expression node) => node is EntityQueryRootExpression root
            ? Source(root.EntityType.ClrType) ?? base.VisitExtension(node) : base.VisitExtension(node);
        protected override Expression VisitMember(MemberExpression node)
        {
            if (typeof(IQueryable).IsAssignableFrom(node.Type) && node.Expression is ConstantExpression closure &&
                node.Member is FieldInfo field && field.GetValue(closure.Value) is IQueryable query) return Visit(query.Expression);
            return base.VisitMember(node);
        }
    }
    private sealed class RecheckingActor(ISupportActorContext actual, Func<Task> revoke, int boundary = 3) : ISupportActorContext
    {
        private int calls;
        public int RequireActorId() => actual.RequireActorId();
        public async Task<int> RequireActiveActorIdAsync(CancellationToken token = default)
        { if (++calls == boundary) await revoke(); return await actual.RequireActiveActorIdAsync(token); }
    }
}
