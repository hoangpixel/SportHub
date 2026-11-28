using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using SportHub.API.Data;
using SportHub.API.Data.ReadModels;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace SportHub.API.Tests;

public sealed class SupportVisibilityTests(ITestOutputHelper output) : SupportPolicyFixture(queryOwnership: true)
{
    [Theory]
    [InlineData("ADMIN", UserStatus.Active, 4)] [InlineData("ADMIN", UserStatus.Inactive, 0)]
    [InlineData("USER", UserStatus.Active, 0)] [InlineData("STAFF", UserStatus.Inactive, 0)]
    public async Task GlobalAdminOrEmptyOperatorInbox(string role, UserStatus status, int count)
    {
        await Actor([role], [Permissions.ManageSupport, Permissions.ManageGeneralSupport], status); await Tickets();
        var source = Db.Conversations.AsNoTracking();
        var query = await Policy.ApplyVisibleToAsync(source, 1);
        Assert.Equal(count, await query.CountAsync());
        if (count == 4) Assert.Same(source, query);
    }
    [Theory]
    [InlineData("VIEW_GENERAL_SUPPORT", true)] [InlineData("MANAGE_GENERAL_SUPPORT", true)]
    [InlineData("VIEW_SUPPORT", false)] [InlineData("MANAGE_SUPPORT", false)]
    [InlineData("", false)]
    public async Task GenericGrantDoesNotAuthorizeAnyTicket(string permission, bool general)
    {
        await Actor(["STAFF"], permission.Length == 0 ? [] : [permission]); await Tickets(); await Grant(100);
        var query = await Policy.ApplyVisibleToAsync(Db.Conversations, 1);
        Assert.Equal(general ? new[] { 10 } : [], await query.Select(c => c.Id).ToArrayAsync());
    }
    [Theory]
    [InlineData("STAFF")][InlineData("OWNER")][InlineData("OWNER,STAFF")]
    public async Task ExactTuplesDoNotCrossMatchAndFilterPrecedesCountAndPage(string roles)
    {
        await Actor(roles.Split(','), [Permissions.ManageSupport]);
        await Conversation(1); await Conversation(2, customer: 101, venue: 7);
        await Conversation(3, venue: 8); await Conversation(4, customer: 101, venue: 8);
        await Conversation(5, venue: 7); await Conversation(6, customer: 101, tournament: 9);
        await Grant(100, venue: 7); await Grant(101, venue: 8);
        await VenueRow(7, 1); await VenueRow(8, 1);
        var query = await Policy.ApplyVisibleToAsync(Db.Conversations, 1);
        Assert.Equal(0, Ownership.Reads);
        Assert.Equal(2, await query.CountAsync());
        Assert.Equal(new[] { 4 }, await query.OrderBy(c => c.Id).Take(1).Select(c => c.Id).ToArrayAsync());
        Assert.Equal(new[] { 5 }, await query.OrderBy(c => c.Id).Skip(1).Take(1).Select(c => c.Id).ToArrayAsync());
        foreach (var c in await Db.Conversations.AsNoTracking().ToListAsync())
            Assert.Equal(await query.AnyAsync(v => v.Id == c.Id), await Policy.CanViewConversationAsync(1, c.Id));
    }
    [Fact]
    public async Task OwnerQueryReevaluatesVenueAndTournamentOwnershipOnEveryExecution()
    {
        await Actor(["OWNER", "STAFF"], [Permissions.ManageSupport, Permissions.ViewGeneralSupport]); await Tickets();
        await Conversation(14, customer: 101, venue: 7); await Conversation(15, venue: 8);
        await Grant(100, venue: 7); await Grant(101, tournament: 9);
        await VenueRow(7, 1); await TournamentRow(9, 1);
        var query = await Policy.ApplyVisibleToAsync(Db.Conversations, 1);
        Assert.Equal(new[] { 10, 11, 13 }, await query.OrderBy(c => c.Id).Select(c => c.Id).ToArrayAsync());
        await VenueRow(7, 99); await TournamentRow(9, 99);
        Assert.Equal(new[] { 10 }, await query.Select(c => c.Id).ToArrayAsync());
        Assert.Equal(0, Ownership.Reads);
    }
    [Theory]
    [InlineData("STAFF")][InlineData("OWNER")]
    public async Task RevokedGrantDeniesNextEvaluationAndAlreadyBuiltQuery(string role)
    {
        await Actor([role], [Permissions.ManageSupport]); await Conversation(10, venue: 7); await Grant(100, venue: 7);
        await VenueRow(7, 1);
        var prepared = await Policy.ApplyVisibleToAsync(Db.Conversations, 1);
        Assert.Single(await prepared.ToListAsync());
        using (var writer = new SupportVisibilityContext(Options)) { writer.Set<SupportContactGrant>().RemoveRange(writer.Set<SupportContactGrant>()); await writer.SaveChangesAsync(); }
        Assert.Empty(await prepared.ToListAsync());
        Assert.False(await Policy.CanViewConversationAsync(1, 10));
        Assert.False(await Policy.CanReplyConversationAsync(1, 10));
        Assert.False(await Policy.CanContactCustomerAsync(1, 100));
        Assert.Empty(await (await Policy.ApplyVisibleToAsync(Db.Conversations, 1)).ToListAsync());
    }
    [Theory]
    [InlineData("STAFF")][InlineData("OWNER")][InlineData("OWNER,STAFF")]
    public async Task RealMySqlProviderTranslatesExactPredicatesExistsCountAndPaginationWithoutConnection(string role)
    {
        await Actor(role.Split(','), [Permissions.ManageSupport, Permissions.ViewGeneralSupport]);
        await Grant(100, venue: 7); await Grant(101, tournament: 9);
        // No ownership rows: constructing the query must not materialize ownership evidence.
        var query = await Policy.ApplyVisibleToAsync(Db.Conversations, 1);
        Assert.Equal(0, Ownership.Reads);
        using var mysql = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=translation_only;User ID=unused;Pooling=false").Options);
        // Rebind only the data sources from offline fixtures to provider metadata. Preserve the
        // exact policy expression, including its correlated EXISTS and complete tuple predicates.
        var translated = mysql.Conversations.AsQueryable().Provider.CreateQuery<Conversation>(new MySqlSources(mysql).Visit(query.Expression));
        var pageSql = translated.OrderBy(c => c.Id).Skip(1).Take(2).ToQueryString();
        Assert.Contains("EXISTS", pageSql); Assert.Contains("SupportContactGrants", pageSql);
        Assert.True(pageSql.IndexOf("WHERE", StringComparison.Ordinal) < pageSql.IndexOf("LIMIT", StringComparison.Ordinal));
        Assert.Contains("CustomerId", pageSql); Assert.Contains("VenueId", pageSql); Assert.Contains("TournamentId", pageSql);
        var countSql = translated.GroupBy(c => 1).Select(g => g.Count()).ToQueryString();
        Assert.Contains("COUNT(", countSql); Assert.Contains("WHERE", countSql); Assert.Contains("EXISTS", countSql);
        foreach (var sql in new[] { pageSql, countSql })
        {
            Assert.Contains("`s`.`OperatorId` = @actorId", sql);
            Assert.Contains("`s`.`CustomerId` = `c`.`CustomerId`", sql);
            Assert.Contains("`s`.`VenueId` = `c`.`VenueId`", sql);
            Assert.Contains("`s`.`TournamentId` = `c`.`TournamentId`", sql);
        }
        if (role.Contains("OWNER", StringComparison.Ordinal))
            foreach (var sql in new[] { pageSql, countSql })
            {
                Assert.Contains("`venues`", sql); Assert.Contains("`tournaments`", sql);
                Assert.Contains("`created_by`", sql); Assert.Contains("`owner_id`", sql); Assert.Contains("`venue_id`", sql);
                Assert.True(sql.Split("EXISTS", StringSplitOptions.None).Length - 1 >= 4);
                Assert.DoesNotContain(" IN (", sql);
            }
        Assert.DoesNotContain("Invoke", query.Expression.ToString());
        Assert.Equal(System.Data.ConnectionState.Closed, mysql.Database.GetDbConnection().State);
        output.WriteLine("PAGE SQL ({0}):\n{1}\nCOUNT SQL:\n{2}", role, pageSql, countSql);
    }
    [Theory]
    [InlineData("VENUE")][InlineData("CREATOR")][InlineData("ASSOCIATED_VENUE")][InlineData("TOURNAMENT_VENUE_LINK")]
    public async Task OwnershipTransferBeforeFirstEnumerationDeniesOldOwner(string path)
    {
        await Actor(["OWNER", "STAFF"], [Permissions.ManageSupport]);
        var venue = path == "VENUE" ? 7 : (int?)null;
        var tournament = venue.HasValue ? null : (int?)9;
        await Conversation(10, venue: venue, tournament: tournament);
        await Grant(100, venue: venue, tournament: tournament);
        await VenueRow(7, 1); await VenueRow(8, 99);
        if (tournament.HasValue) await TournamentRow(9, path == "CREATOR" ? 1 : 99, path == "CREATOR" ? null : 7);
        var prepared = await Policy.ApplyVisibleToAsync(Db.Conversations, 1);
        Assert.Equal(0, Ownership.Reads);
        // Persist the transfer before the query's FIRST enumeration, using a separate context.
        if (path == "VENUE" || path == "ASSOCIATED_VENUE") await VenueRow(7, 99);
        else if (path == "CREATOR") await TournamentRow(9, 99);
        else await TournamentRow(9, 99, 8);
        Assert.Empty(await prepared.ToListAsync());
    }
    [Theory]
    [InlineData(false)][InlineData(true)]
    public async Task NewOwnerRequiresBothExactGrantAndScopedPermission(bool permission)
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]); await VenueRow(7, 1);
        await Conversation(10, venue: 7); await Grant(100, venue: 7);
        var prepared = await Policy.ApplyVisibleToAsync(Db.Conversations, 1);
        var links = await Db.UserRoles.Where(r => r.UserId == 1)
            .Where(r => permission || r.Role.Name != "CAPABILITY_FIXTURE").Select(r => r.RoleId).ToArrayAsync();
        Db.Users.Add(new User { Id = 2, Username = "newowner", Email = "newowner@example.invalid",
            UserRoles = links.Select(id => new UserRole { RoleId = id }).ToList() }); await Save();
        await VenueRow(7, 2);
        Assert.Empty(await prepared.ToListAsync());
        Assert.Empty(await (await Policy.ApplyVisibleToAsync(Db.Conversations, 2)).ToListAsync());
        await Grant(101, venue: 7, op: 2); // Wrong customer, even though the resource is owned.
        Assert.Empty(await (await Policy.ApplyVisibleToAsync(Db.Conversations, 2)).ToListAsync());
        await Grant(100, venue: 7, op: 2);
        Assert.Equal(permission ? 1 : 0, await (await Policy.ApplyVisibleToAsync(Db.Conversations, 2)).CountAsync());
    }
    [Theory]
    [InlineData(101, 7, null, 7, null)]
    [InlineData(100, 8, null, 7, null)]
    [InlineData(100, null, 8, null, 9)]
    [InlineData(100, 7, null, null, 9)]
    [InlineData(100, null, 9, 7, null)]
    [InlineData(100, null, null, 7, null)]
    [InlineData(100, null, null, null, 9)]
    public async Task OwnerQueryRejectsWrongTupleOrGenericGrantEvenWhenResourcesAreOwned(
        int customer, int? grantVenue, int? grantTournament, int? venue, int? tournament)
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]);
        await VenueRow(7, 1); await VenueRow(8, 1); await TournamentRow(8, 1); await TournamentRow(9, 1);
        await Conversation(10, venue: venue, tournament: tournament);
        await Grant(customer, venue: grantVenue, tournament: grantTournament);
        Assert.Empty(await (await Policy.ApplyVisibleToAsync(Db.Conversations, 1)).ToListAsync());
    }
    [Theory]
    [InlineData(1, null, null, true)] [InlineData(99, 7, 1, true)]
    [InlineData(99, 7, 99, false)] [InlineData(99, null, null, false)]
    [InlineData(1, 7, 99, true)]
    public async Task TournamentCreatorOrAssociatedVenueOwnerIsCheckedByQuery(int creator, int? venue, int? venueOwner, bool allowed)
    {
        await Actor(["OWNER"], [Permissions.ViewSupport]); await Conversation(10, tournament: 9); await Grant(100, tournament: 9);
        if (venue.HasValue) await VenueRow(venue.Value, venueOwner!.Value);
        await TournamentRow(9, creator, venue);
        Assert.Equal(allowed ? 1 : 0, await (await Policy.ApplyVisibleToAsync(Db.Conversations, 1)).CountAsync());
        Assert.Equal(0, Ownership.Reads);
    }
    [Theory]
    [InlineData("STAFF")][InlineData("OWNER")]
    public async Task QueryRejectsAnotherOperatorsExactCustomerAndScopeGrant(string role)
    {
        await Actor([role], [Permissions.ManageSupport]); await VenueRow(7, 1);
        await Conversation(10, venue: 7); await Grant(100, venue: 7, op: 2);
        Assert.Empty(await (await Policy.ApplyVisibleToAsync(Db.Conversations, 1)).ToListAsync());
    }
    [Fact]
    public async Task GrantRevokedBeforeFirstEnumerationIsDenied()
    {
        await Actor(["OWNER"], [Permissions.ManageSupport]); await VenueRow(7, 1);
        await Conversation(10, venue: 7); await Grant(100, venue: 7);
        var prepared = await Policy.ApplyVisibleToAsync(Db.Conversations, 1);
        using (var writer = new SupportVisibilityContext(Options))
        { writer.Set<SupportContactGrant>().RemoveRange(writer.Set<SupportContactGrant>()); await writer.SaveChangesAsync(); }
        Assert.Empty(await prepared.ToListAsync());
    }
    private async Task VenueRow(int id, int owner)
    {
        using var writer = new SupportVisibilityContext(Options);
        var row = await writer.Venues.FindAsync(id);
        if (row is null) writer.Venues.Add(new Venue { Id = id, OwnerId = owner, Name = "offline venue" });
        else row.OwnerId = owner;
        await writer.SaveChangesAsync();
        Ownership.Venues[id] = new(id, owner);
    }
    private async Task TournamentRow(int id, int creator, int? venue = null)
    {
        using var writer = new SupportVisibilityContext(Options);
        var row = await writer.Set<SupportTournamentFixtureRow>().FindAsync(id);
        if (row is null) writer.Add(new SupportTournamentFixtureRow { Id = id, CreatedByUserId = creator, VenueId = venue });
        else { row.CreatedByUserId = creator; row.VenueId = venue; }
        await writer.SaveChangesAsync();
        Ownership.Tournaments[id] = new(id, creator, venue, venue.HasValue ? Ownership.Venues.GetValueOrDefault(venue.Value)?.OwnerUserId : null);
    }
    private async Task Tickets()
    { await Conversation(10); await Conversation(11, venue: 7); await Conversation(12, venue: 8); await Conversation(13, customer: 101, tournament: 9); }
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
            // Preserve the captured query's ENTIRE expression (including OperatorId Where).
            // Replacing it with a bare DbSet would silently drop the operator predicate.
            if (typeof(IQueryable).IsAssignableFrom(node.Type) && node.Expression is ConstantExpression closure &&
                node.Member is System.Reflection.FieldInfo field && field.GetValue(closure.Value) is IQueryable query)
                return Visit(query.Expression);
            return base.VisitMember(node);
        }
    }
}

// Test-only keyed storage feeds the production keyless query shape. InMemory execution only;
// neither this context nor this storage entity is registered in the production relational model.
public sealed class SupportTournamentFixtureRow
{
    public int Id { get; set; }
    public int CreatedByUserId { get; set; }
    public int? VenueId { get; set; }
}
public sealed class SupportVisibilityContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<SupportTournamentFixtureRow>().HasKey(x => x.Id);
        model.Entity<SupportTournamentOwnershipRow>().ToInMemoryQuery(() => Set<SupportTournamentFixtureRow>()
            .Select(x => new SupportTournamentOwnershipRow { Id = x.Id, CreatedByUserId = x.CreatedByUserId, VenueId = x.VenueId }));
    }
}
