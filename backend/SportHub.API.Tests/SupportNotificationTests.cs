using System.Reflection;
using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Migrations;
using SportHub.API.Repositories;
using SportHub.API.Services;
using Xunit;

namespace SportHub.API.Tests;

// InMemory policy decisions / recording transaction / model+SQL generation only. No host or SMTP.
public sealed class SupportNotificationTests : SupportPolicyFixture
{
    private SupportNotificationRecipients Recipients => new(Db, Policy);
    private async Task Message(int sender = 100, bool scoped = false)
    {
        await Conversation(10, venue: scoped ? 7 : null);
        Db.Messages.Add(new() { Id = 20, ConversationId = 10, SenderId = sender, Content = "PRIVATE_MUST_NOT_EMAIL" }); await Save();
    }
    [Theory]
    [InlineData("ADMIN", "", true)]
    [InlineData("STAFF", "VIEW_GENERAL_SUPPORT", true)]
    [InlineData("STAFF", "MANAGE_GENERAL_SUPPORT", true)]
    [InlineData("STAFF", "VIEW_SUPPORT", false)]
    [InlineData("STAFF", "", false)]
    [InlineData("OWNER", "MANAGE_GENERAL_SUPPORT", false)]
    [InlineData("USER", "VIEW_GENERAL_SUPPORT", false)]
    public async Task GeneralCustomerMessageUsesCurrentPolicy(string role, string permission, bool expected)
    {
        await Actor([role], permission.Length == 0 ? [] : [permission]); await Message();
        Assert.Equal(expected, await Recipients.EligibleAsync(20, 1, default));
        Assert.Equal(expected ? new[] { 1 } : [], await Recipients.ResolveAsync(20, default));
        Assert.False(await Recipients.EligibleAsync(20, 100, default));
        Assert.False(await Recipients.EligibleAsync(20, 101, default));
    }
    [Fact]
    public async Task ScopedGrantRevocationIsRecheckedAndAssignmentNeverAuthorizes()
    {
        await Actor(["STAFF"], [Permissions.ManageSupport]); await Message(scoped: true);
        var c = await Db.Conversations.FindAsync(10); c!.AssignedStaffId = 1; await Save();
        Assert.Empty(await Recipients.ResolveAsync(20, default));
        await Grant(100, venue: 7); Assert.Equal(new[] { 1 }, await Recipients.ResolveAsync(20, default));
        Db.RemoveRange(Db.Set<SupportContactGrant>()); await Save();
        Assert.False(await Recipients.EligibleAsync(20, 1, default));
    }
    [Fact]
    public async Task OwnerGrantRequiresCurrentResourceOwnership()
    {
        await Actor(["OWNER"], [Permissions.ViewSupport]); await Message(scoped: true); await Grant(100, venue: 7);
        Assert.Empty(await Recipients.ResolveAsync(20, default));
        Ownership.Venues[7] = new(7, 1); Assert.Equal(new[] { 1 }, await Recipients.ResolveAsync(20, default));
        Ownership.Venues[7] = new(7, 2); Assert.Empty(await Recipients.ResolveAsync(20, default));
    }
    [Fact]
    public async Task OperatorReplyRoutesOnlyToOwnerAndInactiveOwnerIsExcluded()
    {
        await Actor(["ADMIN"]); await Message(sender: 1);
        Assert.Equal(new[] { 100 }, await Recipients.ResolveAsync(20, default));
        Assert.False(await Recipients.EligibleAsync(20, 101, default));
        Assert.False(await Recipients.EligibleAsync(20, 1, default));
        (await Db.Users.FindAsync(100))!.Status = UserStatus.Inactive; await Save();
        Assert.Empty(await Recipients.ResolveAsync(20, default));
    }
    [Fact]
    public async Task RevokedRoleAndInactiveOperatorDoNotReceiveSubsequentEvents()
    {
        await Actor(["ADMIN"]); await Message(); Assert.True(await Recipients.EligibleAsync(20, 1, default));
        await ChangeActor(u => u.Status = UserStatus.Banned); Assert.Empty(await Recipients.ResolveAsync(20, default));
        await ChangeActor(u => { u.Status = UserStatus.Active; });
        Db.RemoveRange(Db.UserRoles.Where(r => r.UserId == 1)); await Save();
        Assert.Empty(await Recipients.ResolveAsync(20, default));
    }
    [Fact]
    public async Task DeletedOrMissingMessageProducesNoRecipients()
    {
        await Actor(["ADMIN"]); await Message();
        (await Db.Messages.FindAsync(20))!.IsDeleted = true; await Save();
        Assert.Empty(await Recipients.ResolveAsync(20, default)); Assert.Empty(await Recipients.ResolveAsync(999, default));
    }
    [Fact]
    public async Task OutboxIsStagedWithTemporaryMessageGraphWithoutSaveOrBroadcast()
    {
        using var connection = new SupportRecordingConnection(); using var stage = new SupportRecordingDb(connection);
        var store = new SupportWorkflowStore(stage); var c = new Conversation { CustomerId = 100 };
        await using var tx = await stage.Database.BeginTransactionAsync();
        store.StageConversation(c); var m = new Entities.Message { Conversation = c, SenderId = 100 }; store.StageMessage(m);
        var entry = Assert.Single(stage.ChangeTracker.Entries<SupportNotificationOutbox>());
        Assert.Same(m, entry.Entity.Message); Assert.Same(c, entry.Entity.Conversation);
        Assert.Equal(32, entry.Entity.EventId.Length); Assert.Equal("PENDING", entry.Entity.State);
        Assert.Equal(0, stage.Saves); Assert.Empty(connection.Commands);
        await tx.RollbackAsync(); stage.ChangeTracker.Clear();
        Assert.Empty(stage.ChangeTracker.Entries()); // Recording rollback orchestration, not MySQL atomicity proof.
    }
    [Fact]
    public void OutboxCannotBeStagedOutsideTransaction()
    {
        using var connection = new SupportRecordingConnection(); using var stage = new SupportRecordingDb(connection);
        Assert.Throws<InvalidOperationException>(() => new SupportWorkflowStore(stage).StageMessage(new() { Conversation = new() }));
        Assert.Empty(stage.ChangeTracker.Entries());
    }
    [Fact]
    public async Task GeneratedMessageAndOutboxForeignKeysAreSavedAtTheSingleRunnerSaveBoundary()
    {
        using var connection = new SupportRecordingConnection(); using var stage = new SupportRecordingDb(connection);
        var store = new SupportWorkflowStore(stage);
        using var persistence = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        stage.SaveImplementation = async token => {
            var o = Assert.Single(stage.ChangeTracker.Entries<SupportNotificationOutbox>()).Entity;
            Assert.Equal(0, o.Message.Id); Assert.Equal(0, o.Conversation.Id);
            persistence.Add(o); return await persistence.SaveChangesAsync(token);
        };
        var saved = await new SupportTransaction(stage).RunAsync(_ => {
            var c = new Conversation { CustomerId = 100 }; store.StageConversation(c);
            store.StageMessage(new() { Conversation = c, SenderId = 100 }); return Task.FromResult(c);
        });
        var o = Assert.Single(await persistence.Set<SupportNotificationOutbox>().AsNoTracking().ToArrayAsync());
        Assert.True(saved.Id > 0); Assert.True(o.MessageId > 0); Assert.Equal(saved.Id, o.ConversationId);
        Assert.Equal(1, stage.Saves); Assert.Contains("COMMIT", connection.Log);
        // InMemory key fixup + recording orchestration, NOT a relational FK or rollback acceptance test.
    }
    [Fact]
    public async Task FailureBeforeSaveClearsStagedOutboxAndNeverReachesSaveOrDelivery()
    {
        using var connection = new SupportRecordingConnection(); using var stage = new SupportRecordingDb(connection);
        var store = new SupportWorkflowStore(stage);
        await Assert.ThrowsAsync<SupportAccessDeniedException>(() => new SupportTransaction(stage).RunAsync<int>(_ => {
            var c = new Conversation(); store.StageConversation(c); store.StageMessage(new() { Conversation = c });
            throw new SupportAccessDeniedException();
        }));
        Assert.Empty(stage.ChangeTracker.Entries()); Assert.Equal(0, stage.Saves); Assert.DoesNotContain("COMMIT", connection.Log);
    }
    [Theory]
    [InlineData(SupportMailOutcome.Confirmed, "SENT")]
    [InlineData(SupportMailOutcome.SafeToRetry, "PENDING")]
    [InlineData(SupportMailOutcome.Failed, "FAILED")]
    [InlineData(SupportMailOutcome.Ambiguous, "AMBIGUOUS")]
    public async Task FakeTransportOutcomesAreNotConfusedWithConfirmedDelivery(SupportMailOutcome outcome, string status)
    {
        var sends = 0;
        Assert.Equal(status, await SupportMailAttempt.RunAsync(() => Task.FromResult(true), () => { sends++; return Task.FromResult(outcome); }));
        Assert.Equal(1, sends);
    }
    [Fact]
    public async Task RevocationBeforeSmtpSkipsTransportAndExceptionsStayAmbiguous()
    {
        var sends = 0;
        Assert.Equal("SUPPRESSED", await SupportMailAttempt.RunAsync(() => Task.FromResult(false), () => { sends++; throw new Exception("secret"); }));
        Assert.Equal(0, sends);
        Assert.Equal("AMBIGUOUS", await SupportMailAttempt.RunAsync(() => Task.FromResult(true), () => throw new Exception("RAW_PROVIDER_PASSWORD")));
        Assert.False(Db.ChangeTracker.HasChanges()); // Mail path does not save/rollback a message context.
    }
    [Fact]
    public async Task FakeSmtpFailureCannotUndoPreviouslyPersistedMessageOrChangeItsVersion()
    {
        await Message(); var transport = new FailingMail();
        var result = await SupportMailAttempt.RunAsync(() => Task.FromResult(true),
            () => transport.SendAsync("fixture@example.invalid", 10, default));
        Assert.Equal("AMBIGUOUS", result); Assert.Equal(1, transport.Calls);
        var message = Assert.Single(await Db.Messages.AsNoTracking().ToArrayAsync());
        Assert.Equal("PRIVATE_MUST_NOT_EMAIL", message.Content);
        Assert.Equal(0, (await Db.Conversations.AsNoTracking().SingleAsync()).Version);
        Assert.False(Db.ChangeTracker.HasChanges());
    }
    private sealed class FailingMail : ISupportMailTransport
    {
        public int Calls;
        public Task<SupportMailOutcome> SendAsync(string recipient, int conversationId, CancellationToken token)
        { Calls++; throw new InvalidOperationException("Synthetic SMTP failure"); }
    }
    [Fact]
    public async Task DisabledAndInvalidConfigurationAreKnownUnsentWithoutNetwork()
    {
        Assert.Equal(SupportMailOutcome.SafeToRetry, await new SupportSmtpTransport(new ConfigurationBuilder().Build()).SendAsync("unused", 10, default));
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["SupportEmail:Enabled"] = "true", ["SupportEmail:FrontendBaseUrl"] = "http://unsafe.invalid" }).Build();
        Assert.Equal(SupportMailOutcome.SafeToRetry, await new SupportSmtpTransport(config).SendAsync("unused", 10, default));
    }
    [Fact]
    public void TemplateContainsNoPrivateBodyOrRecipientSnapshot()
    {
        var html = SupportSmtpTransport.Template(10, new Uri("https://sporthub.example/support?a=1&b=2"));
        Assert.Contains("SportHub", html); Assert.Contains("#10", html); Assert.Contains("&amp;", html);
        Assert.DoesNotContain("PRIVATE_MUST_NOT_EMAIL", html); Assert.DoesNotContain("example.invalid", html);
    }
    [Fact]
    public void AuthenticatedHubHasNoSubscriptionOrMessageMutationMethods()
    {
        Assert.NotNull(typeof(SupportHub).GetCustomAttribute<AuthorizeAttribute>());
        var methods = typeof(SupportHub).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        Assert.Equal(new[] { "Acknowledge", "OnConnectedAsync", "OnDisconnectedAsync" }, methods.Select(m => m.Name).Order().ToArray());
    }
    [Fact]
    public async Task ExistingConnectionsRejectExpiredOrChangedCredentials()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> { ["Jwt:Key"] = new string('x', 64) }).Build();
        var jwt = new JwtHelper(config); (await Db.Users.FindAsync(100))!.PasswordHash = "fixture"; await Save();
        var user = await Db.Users.FindAsync(100); var version = jwt.CredentialVersion(user!);
        Assert.True(await SupportHub.CurrentAsync(new("a", 100, version, long.MaxValue), Db, jwt, default));
        Assert.False(await SupportHub.CurrentAsync(new("a", 100, version, 0), Db, jwt, default));
        Assert.False(await SupportHub.CurrentAsync(new("a", 100, "old", long.MaxValue), Db, jwt, default));
    }
    [Fact]
    public void ConnectionRegistryDoesNotRouteAcrossUsers()
    {
        var registry = new SupportConnections(); registry.Add(new("a", 1, "v", 9)); registry.Add(new("b", 2, "v", 9));
        Assert.Equal("a", Assert.Single(registry.ForUser(1)).Id); Assert.Empty(registry.ForUser(3));
        registry.Remove("a"); Assert.Empty(registry.ForUser(1)); Assert.Single(registry.ForUser(2));
    }
    [Fact]
    public void MigrationIsTwoTableOnlyAndEnforcesPersistentDedupAndLeases()
    {
        var migration = new AddSupportNotificationOutbox();
        var tables = migration.UpOperations.OfType<CreateTableOperation>().ToArray(); Assert.Equal(2, tables.Length);
        Assert.Equal(18, tables.Sum(t => t.Columns.Count));
        Assert.Equal(9, migration.UpOperations.OfType<CreateIndexOperation>().Count());
        Assert.Equal(4, tables.Sum(t => t.ForeignKeys.Count));
        Assert.Equal(3, tables.Sum(t => t.CheckConstraints.Count));
        Assert.All(tables, t => Assert.Equal(new[] { "Id" }, t.PrimaryKey!.Columns));
        var alternate = Assert.Single(tables.Single(t => t.Name == "SupportNotificationOutbox").UniqueConstraints);
        Assert.Equal(new[] { "Id", "MessageId" }, alternate.Columns);
        Assert.All(migration.UpOperations, op => Assert.True(op is CreateTableOperation or CreateIndexOperation));
        Assert.All(tables.SelectMany(t => t.ForeignKeys), fk => Assert.Equal(ReferentialAction.Restrict, fk.OnDelete));
        Assert.Contains(migration.UpOperations.OfType<CreateIndexOperation>(), i => i.IsUnique && i.Columns.SequenceEqual(new[] { "MessageId", "RecipientUserId", "Channel" }));
        Assert.DoesNotContain(tables.SelectMany(t => t.Columns), c => new[] { "Email", "Content", "Password", "Token" }.Contains(c.Name));
        Assert.Contains(tables.Single(t => t.Name == "SupportNotificationDeliveries").Columns, c => c.Name == "LeaseExpiresAt");
        using var db = new AppDbContextFactory().CreateDbContext(["--offline-schema"]);
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.GetService<IMigrator>().GenerateScript("20261127093647_AddReviewEditTimestamp", "20261128023345_AddSupportNotificationOutbox");
        Assert.DoesNotContain("ALTER TABLE", sql); Assert.DoesNotContain("DROP TABLE", sql);
        Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }
    [Theory]
    [InlineData("SupportNotificationOutbox", "EventId", 32, false)]
    [InlineData("SupportNotificationOutbox", "EventType", 40, false)]
    [InlineData("SupportNotificationOutbox", "State", 16, false)]
    [InlineData("SupportNotificationDeliveries", "Channel", 8, false)]
    [InlineData("SupportNotificationDeliveries", "Status", 16, false)]
    [InlineData("SupportNotificationDeliveries", "LeaseOwner", 32, true)]
    public void OutboxSqlDeclaresEachBinaryCollationAndPreservesCanonicalModel(string table, string column, int length, bool nullable)
    {
        var guard = new NoMigrationConnections();
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=offline_collation_only;User ID=unused;Pooling=false")
            .AddInterceptors(guard).Options);
        var sql = db.GetService<IMigrator>().GenerateScript("20261127093647_AddReviewEditTimestamp", "20261128023345_AddSupportNotificationOutbox");
        var create = Regex.Match(sql, @"CREATE TABLE `" + Regex.Escape(table) + @"` \((?<body>[\s\S]*?)\r?\n\);");
        Assert.True(create.Success);
        Assert.Contains($"`{column}` varchar({length}) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin {(nullable ? "NULL" : "NOT NULL")}", create.Groups["body"].Value);
        Assert.Equal(6, Regex.Matches(sql, @"\bCOLLATE utf8mb4_bin\b").Count);
        Assert.Equal(2, Regex.Matches(sql, @"\bCREATE TABLE\b").Count);
        Assert.Equal(9, Regex.Matches(sql, @"\bCREATE (?:UNIQUE )?INDEX\b").Count);
        Assert.Equal(4, Regex.Matches(sql, @"\bFOREIGN KEY\b").Count);
        Assert.Equal(3, Regex.Matches(sql, @"\bCHECK \(").Count);
        Assert.DoesNotMatch(@"\b(?:ALTER|DROP|UPDATE|DELETE|TRUNCATE|REPLACE)\b", sql.Replace("ON DELETE RESTRICT", ""));
        Assert.Single(Regex.Matches(sql, @"INSERT INTO `__EFMigrationsHistory`"));
        Assert.Single(Regex.Matches(sql, "20261128023345_AddSupportNotificationOutbox"));
        var model = db.GetService<Microsoft.EntityFrameworkCore.Metadata.IDesignTimeModel>().Model;
        var entity = model.GetEntityTypes().Single(t => t.GetTableName() == table);
        Assert.Equal($"varchar({length})", entity.FindProperty(column)!.GetColumnType());
        Assert.Equal("utf8mb4_bin", entity.FindProperty(column)!.GetCollation());
        Assert.Equal(nullable, entity.FindProperty(column)!.IsNullable);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(0, guard.Attempts); Assert.Equal(System.Data.ConnectionState.Closed, db.Database.GetDbConnection().State);
    }
    private sealed class NoMigrationConnections : DbConnectionInterceptor
    {
        public int Attempts;
        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData data, InterceptionResult result)
        { Attempts++; throw new InvalidOperationException("Offline SQL generation must not connect."); }
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData data,
            InterceptionResult result, CancellationToken token = default)
        { Attempts++; throw new InvalidOperationException("Offline SQL generation must not connect."); }
    }
    [Theory]
    [InlineData(1, 20)] [InlineData(2, 40)] [InlineData(5, 320)] [InlineData(10, 640)]
    public void BackoffIsBounded(int attempt, int seconds) => Assert.Equal(seconds, SupportNotificationDispatcher.Backoff(attempt).TotalSeconds);
}
