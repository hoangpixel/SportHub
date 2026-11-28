using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using SportHub.API.Data;
using SportHub.API.Data.ReadModels;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;
using Xunit;
using Xunit.Abstractions;

namespace SportHub.API.Tests;

// Behavior uses existing InMemory fixtures. ToQueryString tests translate only; no MySQL access.
public sealed class SupportContactSearchPolicyTests(ITestOutputHelper output) : SupportPolicyFixture(queryOwnership: true)
{
    private Task<IQueryable<User>> Query(int actor = 1) => Policy.ApplyContactableCustomersAsync(Db.Users.AsNoTracking(), actor);
    private static Task<int[]> Ids(IQueryable<User> query) => query.OrderBy(u => u.Id).Select(u => u.Id).ToArrayAsync();

    [Theory]
    [InlineData("ADMIN", "")]
    [InlineData("STAFF", "MANAGE_GENERAL_SUPPORT")]
    [InlineData("OWNER,STAFF", "MANAGE_GENERAL_SUPPORT")]
    public async Task AdminOrGeneralReplySeesAllEligibleCustomers(string roles, string permission)
    {
        await Actor(roles.Split(','), permission.Length == 0 ? [] : [permission]);
        Assert.Equal(new[] { 100, 101 }, await Ids(await Query()));
        Assert.Equal(0, Ownership.Reads);
    }

    [Theory]
    [InlineData("ADMIN", UserStatus.Inactive, "")]
    [InlineData("ADMIN", UserStatus.Banned, "")]
    [InlineData("STAFF", UserStatus.Inactive, "MANAGE_GENERAL_SUPPORT")]
    [InlineData("OWNER", UserStatus.Inactive, "MANAGE_SUPPORT")]
    [InlineData("USER", UserStatus.Active, "MANAGE_GENERAL_SUPPORT")]
    [InlineData("STAFF", UserStatus.Active, "")]
    [InlineData("OWNER", UserStatus.Active, "MANAGE_GENERAL_SUPPORT")]
    [InlineData("OWNER", UserStatus.Active, "VIEW_GENERAL_SUPPORT")]
    public async Task RequireOperatorCapabilityIsNotBroadened(string role, UserStatus status, string permission)
    {
        await Actor([role], permission.Length == 0 ? [] : [permission], status);
        await Grant(100);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Query());
    }

    [Theory]
    [InlineData(0)][InlineData(-1)][InlineData(999)]
    public async Task InvalidOrMissingBackendActorIsDenied(int actor) =>
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Query(actor));

    [Theory]
    [InlineData("VIEW_GENERAL_SUPPORT", false)]
    [InlineData("VIEW_GENERAL_SUPPORT", true)]
    [InlineData("VIEW_SUPPORT", false)]
    [InlineData("VIEW_SUPPORT", true)]
    [InlineData("MANAGE_SUPPORT", false)]
    [InlineData("MANAGE_SUPPORT", true)]
    public async Task StaffRequiresGrantWithoutGeneralReply(string permission, bool grant)
    {
        await Actor(["STAFF"], [permission]);
        if (grant) await Grant(100); // Generic grant is contact capability, not GENERAL visibility.
        Assert.Equal(grant ? new[] { 100 } : [], await Ids(await Query()));
    }

    [Theory]
    [InlineData("VENUE", true)]
    [InlineData("CREATOR", true)]
    [InlineData("ASSOCIATED_VENUE", true)]
    [InlineData("FOREIGN", false)]
    [InlineData("GENERIC", false)]
    public async Task OwnerRequiresOwnershipOfTheSameGrant(string path, bool allowed)
    {
        await Actor(["OWNER"], [Permissions.ViewSupport]);
        await VenueRow(7, path is "VENUE" or "ASSOCIATED_VENUE" ? 1 : 99);
        await TournamentRow(9, path == "CREATOR" ? 1 : 99, 7);
        await Grant(100, venue: path == "VENUE" ? 7 : null,
            tournament: path is "CREATOR" or "ASSOCIATED_VENUE" or "FOREIGN" ? 9 : null);
        Assert.Equal(allowed ? new[] { 100 } : [], await Ids(await Query()));
        Assert.Equal(0, Ownership.Reads); // No per-customer ownership reader calls.
    }

    [Fact]
    public async Task GrantsCannotCrossMatchCustomerOperatorOrOwnership()
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]);
        await VenueRow(7, 99); await VenueRow(8, 1);
        await Grant(100, venue: 7); // Wrong ownership for customer 100.
        await Grant(101, venue: 8); // Owned resource only authorizes customer 101.
        await Grant(100, venue: 8, op: 2); // Another operator's grant must not help.
        Assert.Equal(new[] { 101 }, await Ids(await Query()));
    }

    [Theory]
    [InlineData("STAFF", "GRANT")]
    [InlineData("OWNER", "GRANT")]
    [InlineData("OWNER", "VENUE")]
    [InlineData("OWNER", "CREATOR")]
    [InlineData("OWNER", "ASSOCIATED_VENUE")]
    [InlineData("OWNER", "TOURNAMENT_LINK")]
    public async Task RevocationOrTransferBeforeFirstEnumerationIsObserved(string role, string change)
    {
        await Actor([role], [Permissions.ManageSupport]);
        var tournament = change is "CREATOR" or "ASSOCIATED_VENUE" or "TOURNAMENT_LINK";
        await VenueRow(7, 1); await VenueRow(8, 99);
        await TournamentRow(9, change == "CREATOR" ? 1 : 99, 7);
        await Grant(100, venue: tournament ? null : 7, tournament: tournament ? 9 : null);
        var prepared = await Query();
        // Separate InMemory writer models a fresh read, not relational snapshot isolation.
        using (var writer = new SupportVisibilityContext(Options))
        {
            if (change == "GRANT") writer.RemoveRange(writer.Set<SupportContactGrant>());
            else if (change is "VENUE" or "ASSOCIATED_VENUE") (await writer.Venues.SingleAsync(v => v.Id == 7)).OwnerId = 99;
            else
            {
                var row = await writer.Set<SupportTournamentFixtureRow>().SingleAsync(t => t.Id == 9);
                if (change == "CREATOR") { row.CreatedByUserId = 99; row.VenueId = 8; }
                else row.VenueId = 8;
            }
            await writer.SaveChangesAsync();
        }
        Assert.Empty(await Ids(prepared));
        Assert.Equal(0, Ownership.Reads);
    }

    [Fact]
    public async Task GrantAndOwnershipAddedAfterConstructionAreNotPreloaded()
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]);
        var prepared = await Query();
        await Grant(100, venue: 7); await VenueRow(7, 1);
        Assert.Equal(new[] { 100 }, await Ids(prepared));
    }

    [Theory]
    [InlineData("ADMIN", "")]
    [InlineData("STAFF", "MANAGE_GENERAL_SUPPORT")]
    [InlineData("STAFF", "VIEW_SUPPORT")]
    public async Task EligibilityIsSqlComposableEvenForBypassActors(string role, string permission)
    {
        await Actor([role], permission.Length == 0 ? [] : [permission]);
        await Grant(100); await Grant(101);
        var inactive = await Db.Users.FindAsync(100); inactive!.Status = UserStatus.Inactive;
        Db.UserRoles.RemoveRange(Db.UserRoles.Where(r => r.UserId == 101)); await Save();
        Assert.Empty(await Ids(await Query()));
    }

    [Fact]
    public async Task EligibilityChangesBeforeEnumerationAreObserved()
    {
        await Actor(["ADMIN"]);
        var query = await Query();
        using (var writer = new SupportVisibilityContext(Options))
        {
            (await writer.Users.FindAsync(100))!.Status = UserStatus.Banned;
            writer.UserRoles.RemoveRange(writer.UserRoles.Where(r => r.UserId == 101));
            await writer.SaveChangesAsync();
        }
        Assert.Empty(await Ids(query));
    }

    [Fact]
    public async Task AuthorizationPrecedesCountAndPaginationAndPreservesSourceRestriction()
    {
        await Actor(["STAFF"], [Permissions.ViewSupport]);
        await Grant(101); // First customer in source is unauthorized.
        var query = await Query();
        Assert.Equal(1, await query.CountAsync());
        Assert.Equal(new[] { 101 }, await Ids(query.OrderBy(u => u.Id).Take(1)));
        Assert.Empty(await query.OrderBy(u => u.Id).Skip(1).Take(1).ToListAsync());
        var restricted = await Policy.ApplyContactableCustomersAsync(Db.Users.Where(u => u.Id == 100), 1);
        Assert.Empty(await Ids(restricted));
    }

    [Theory]
    [InlineData("STAFF", "VIEW_SUPPORT", null)]
    [InlineData("STAFF", "VIEW_GENERAL_SUPPORT", 7)]
    [InlineData("OWNER", "VIEW_SUPPORT", 7)]
    public async Task ContactabilityDoesNotRequireConversationVisibility(string role, string permission, int? venue)
    {
        await Actor([role], [permission]); await Grant(100, venue: venue); await VenueRow(7, 1);
        await Conversation(10, venue: venue.HasValue ? 8 : null);
        Assert.Equal(new[] { 100 }, await Ids(await Query()));
        Assert.False(await Policy.CanViewConversationAsync(1, 10));
    }

    [Fact]
    public async Task FreshOperationReloadsActorButPreparedQueryHasCapabilitySnapshot()
    {
        await Actor(["ADMIN"]);
        var prepared = await Query();
        await ChangeActor(u => u.Status = UserStatus.Inactive);
        Assert.Equal(new[] { 100, 101 }, await Ids(prepared)); // Documented actor snapshot limit.
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => Query());
    }

    [Theory]
    [InlineData("STAFF")][InlineData("OWNER")][InlineData("OWNER,STAFF")]
    public async Task ConfiguredMySqlProviderTranslatesCorrelatedContactQueryWithoutExecution(string role)
    {
        await Actor(role.Split(','), [Permissions.ViewSupport]);
        var query = await Query();
        using var mysql = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=translation_only;User ID=unused;Pooling=false").Options);
        // Same source-rebinding approach as SupportVisibilityTests; retain all captured predicates.
        var translated = mysql.Users.AsQueryable().Provider.CreateQuery<User>(new MySqlSources(mysql).Visit(query.Expression));
        var pageSql = translated.OrderBy(u => u.Id).Skip(1).Take(2).Select(u => new { u.Id, u.Username }).ToQueryString();
        var countSql = translated.GroupBy(u => 1).Select(g => g.Count()).ToQueryString();
        foreach (var sql in new[] { pageSql, countSql })
        {
            Assert.Contains("EXISTS", sql); Assert.Contains("SupportContactGrants", sql);
            Assert.Contains("UserRoles", sql); Assert.Contains("USER", sql); Assert.Contains("Status", sql);
            Assert.Matches(@"`\w+`\.`OperatorId` = @actorId", sql);
            Assert.Matches(@"`\w+`\.`CustomerId` = `\w+`\.`Id`", sql);
            Assert.DoesNotContain("Conversations", sql); Assert.DoesNotContain(" IN (", sql);
            if (role.Contains("OWNER", StringComparison.Ordinal))
            {
                foreach (var column in new[] { "`venues`", "`tournaments`", "`owner_id`", "`created_by`", "`venue_id`" }) Assert.Contains(column, sql);
                Assert.True(sql.Split("EXISTS", StringSplitOptions.None).Length - 1 >= 5);
            }
        }
        Assert.Contains("COUNT(", countSql);
        Assert.True(pageSql.IndexOf("WHERE", StringComparison.Ordinal) < pageSql.IndexOf("LIMIT", StringComparison.Ordinal));
        Assert.Equal(System.Data.ConnectionState.Closed, mysql.Database.GetDbConnection().State);
        Assert.Equal(0, Ownership.Reads);
        output.WriteLine("PAGE ({0}):\n{1}\nCOUNT:\n{2}", role, pageSql, countSql);
    }

    private async Task VenueRow(int id, int owner)
    {
        using var writer = new SupportVisibilityContext(Options);
        writer.Venues.Add(new Venue { Id = id, OwnerId = owner, Name = "offline venue" }); await writer.SaveChangesAsync();
    }
    private async Task TournamentRow(int id, int creator, int? venue)
    {
        using var writer = new SupportVisibilityContext(Options);
        writer.Add(new SupportTournamentFixtureRow { Id = id, CreatedByUserId = creator, VenueId = venue }); await writer.SaveChangesAsync();
    }
    private sealed class MySqlSources(AppDbContext mysql) : ExpressionVisitor
    {
        private Expression? Source(Type type) => type == typeof(User) ? mysql.Users.AsQueryable().Expression :
            type == typeof(SupportContactGrant) ? mysql.Set<SupportContactGrant>().AsQueryable().Expression :
            type == typeof(Venue) ? mysql.Venues.AsQueryable().Expression :
            type == typeof(SupportTournamentOwnershipRow) ? mysql.Set<SupportTournamentOwnershipRow>().AsQueryable().Expression : null;
        protected override Expression VisitExtension(Expression node) => node is EntityQueryRootExpression root
            ? Source(root.EntityType.ClrType) ?? base.VisitExtension(node) : base.VisitExtension(node);
        protected override Expression VisitMember(MemberExpression node)
        {
            if (typeof(IQueryable).IsAssignableFrom(node.Type) && node.Expression is ConstantExpression closure &&
                node.Member is System.Reflection.FieldInfo field && field.GetValue(closure.Value) is IQueryable query)
                return Visit(query.Expression);
            return base.VisitMember(node);
        }
    }
}
