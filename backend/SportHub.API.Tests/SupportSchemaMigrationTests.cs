using System.Data;
using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SportHub.API.Data;
using SportHub.API.Migrations;
using Xunit;

namespace SportHub.API.Tests;

// Only model/operation inspection and GenerateScript. A connection interceptor forbids opening
// even the synthetic factory connection. No host, Program, seeder or SQL execution is involved.
public sealed class SupportSchemaMigrationTests : IDisposable
{
    private const string N2 = "20261123130131_AddPasswordReset", Previous = "20261124123000_AddTournamentCancellationReason", Current = "20261126085235_AddSupportPolicyB";
    private const string Scope = "`VenueId` IS NULL OR `TournamentId` IS NULL";
    private readonly NoConnections guard = new();
    private readonly AppDbContext db;
    private readonly AddSupportPolicyB migration = new() { ActiveProvider = "MySql.EntityFrameworkCore" };
    private static readonly string[] Added = ["AssignedAt", "ClosedAt", "InitiatedByUserId", "LastMessageAt", "ResolvedAt", "TournamentId", "VenueId", "Version"];

    public SupportSchemaMigrationTests()
    {
        using var factory = new AppDbContextFactory().CreateDbContext(["--offline-schema"]);
        var options = new DbContextOptionsBuilder<AppDbContext>((DbContextOptions<AppDbContext>)factory.GetService<IDbContextOptions>())
            .AddInterceptors(guard).Options;
        db = new AppDbContext(options);
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }
    public void Dispose()
    { Assert.Equal(0, guard.Attempts); Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State); db.Dispose(); }
    private string Script() => db.GetService<IMigrator>().GenerateScript(Previous, Current).Replace("\r\n", "\n");
    private CreateTableOperation Table(string name) => Assert.Single(migration.UpOperations.OfType<CreateTableOperation>(), t => t.Name == name);
    private static string Entity(string name) => "SportHub.API.Entities." + name;

    [Fact]
    public void IdentifierHasExactlyTheApprovedImmediatePredecessorInActualAssemblyMetadata()
    {
        var assembly = db.GetService<IMigrationsAssembly>(); var ids = assembly.Migrations.Keys.Order(StringComparer.Ordinal).ToArray();
        var position = Array.IndexOf(ids, Current);
        Assert.True(position > 0); Assert.Equal(Previous, ids[position - 1]);
        Assert.Equal(new[] { "20261127064707_AddPayOSPayments", "20261127093647_AddReviewEditTimestamp", "20261128023345_AddSupportNotificationOutbox", "20261128030000_AddOwnerContracts", "20261129150000_AddContractReceivingAccounts", "20261129160000_AddPlatformInvoiceQrRecipients", "20261130010000_AddBookingContactPhone", "20261201124648_AddBankHubSandbox", "20261202055020_AddSePayWebhooks", "20261202072246_AddSePayOwnerReceivers", "20261202124137_CompleteBankHubOwnerOnboarding", "20261202151304_AddPaymentRevenueAttribution",
            "20261202155841_AddOpenPlayGuestParticipants", "20261204084643_RepairOpenPlayBookingColumns", "20261205013815_AddRecurringBookingAndGroupPayment", "20261205014756_AddRecurringVoucherPolicies", "20261205023633_AddVoucherReservations", "20261205093814_AddBookingAttendance", "20261205164447_AddMatchSportsmanship", "20261206120000_ConsolidateBookingDetails", "20261206153804_AddRankSeasonFinalizationAuditSource",
            "20261206162858_PublishOpenPlayFromBooking",
            "20261206201440_UpgradeBookingAndOpenPlayFlows", "20261207000000_AddTournamentImageUrl" }, ids.Skip(position + 1));
        Assert.IsType<AddSupportPolicyB>(assembly.CreateMigration(assembly.Migrations[Current], db.Database.ProviderName!));
    }

    [Fact]
    public void ExactlyEightConversationAdditionsUseSignedTypesNullableLegacyFieldsAndZeroVersion()
    {
        var columns = migration.UpOperations.OfType<AddColumnOperation>().ToArray();
        Assert.Equal(Added, columns.Select(c => c.Name).Order(StringComparer.Ordinal));
        Assert.All(columns, c => Assert.Equal("Conversations", c.Table));
        foreach (var c in columns)
        {
            var expected = c.Name == "Version" ? "bigint" : c.Name.EndsWith("Id", StringComparison.Ordinal) ? "int" : "datetime(6)";
            Assert.Equal(expected, c.ColumnType); Assert.Equal(c.Name != "Version", c.IsNullable);
            if (c.Name != "Version") { Assert.Null(c.DefaultValue); Assert.Null(c.DefaultValueSql); }
        }
        var version = Assert.Single(columns, c => c.Name == "Version");
        Assert.Equal(0L, Assert.IsType<long>(version.DefaultValue)); Assert.Equal(typeof(long), version.ClrType);
    }

    [Fact]
    public void LegacyInitializationDefaultIsRemovedAfterAddAndNotRetainedInTheSnapshot()
    {
        var sql = Script(); var add = sql.IndexOf("ADD `Version` bigint NOT NULL DEFAULT 0;", StringComparison.Ordinal);
        var drop = sql.IndexOf("ALTER TABLE `Conversations` ALTER COLUMN `Version` DROP DEFAULT;", StringComparison.Ordinal);
        Assert.True(add >= 0 && drop > add);
        var operation = Assert.Single(migration.UpOperations.OfType<SqlOperation>());
        Assert.Equal("ALTER TABLE `Conversations` ALTER COLUMN `Version` DROP DEFAULT;", operation.Sql);
        var property = db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model.FindEntityType(Entity("Conversation"))!.FindProperty("Version")!;
        Assert.True(property.IsConcurrencyToken); Assert.Equal(ValueGenerated.Never, property.ValueGenerated);
        Assert.Null(property.FindAnnotation(RelationalAnnotationNames.DefaultValue)); Assert.Null(property.GetDefaultValueSql());
    }

    [Fact]
    public void LegacyConversationColumnsAndDeleteActionsArePreservedWithoutSubjectOrStatusRewrite()
    {
        var assembly = db.GetService<IMigrationsAssembly>();
        var old = assembly.CreateMigration(assembly.Migrations[N2], db.Database.ProviderName!).TargetModel.FindEntityType(Entity("Conversation"))!;
        var target = migration.TargetModel.FindEntityType(Entity("Conversation"))!;
        Assert.Equal(new[] { "AssignedStaffId", "CreatedAt", "CustomerId", "Id", "Status", "Subject", "UpdatedAt" }, old.GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal));
        foreach (var p in old.GetProperties())
        {
            var next = target.FindProperty(p.Name)!; Assert.NotNull(next);
            Assert.Equal(p.ClrType, next.ClrType); Assert.Equal(p.IsNullable, next.IsNullable); Assert.Equal(p.GetColumnType(), next.GetColumnType());
        }
        Assert.Equal("longtext", target.FindProperty("Subject")!.GetColumnType());
        Assert.Equal(DeleteBehavior.SetNull, target.GetForeignKeys().Single(f => f.Properties.Single().Name == "AssignedStaffId").DeleteBehavior);
        Assert.Equal(DeleteBehavior.Restrict, target.GetForeignKeys().Single(f => f.Properties.Single().Name == "CustomerId").DeleteBehavior);
        var message = migration.TargetModel.FindEntityType(Entity("Message"))!;
        Assert.Equal(DeleteBehavior.Cascade, message.GetForeignKeys().Single(f => f.Properties.Single().Name == "ConversationId").DeleteBehavior);
        Assert.Empty(migration.UpOperations.OfType<AlterColumnOperation>());
    }

    [Fact]
    public void NewTablesHaveExactColumnsAndGeneratedSignedPrimaryKeys()
    {
        Assert.Equal(new[] { "SupportContactGrants", "SupportConversationEvents" }, migration.UpOperations.OfType<CreateTableOperation>().Select(t => t.Name).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "CreatedAt", "CustomerId", "GrantedByUserId", "Id", "OperatorId", "Reason", "TournamentId", "VenueId" }, Table("SupportContactGrants").Columns.Select(c => c.Name).Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "ActorUserId", "ConversationId", "CreatedAt", "EventType", "Id", "NewAssigneeId", "NewStatus", "Note", "OldAssigneeId", "OldStatus" }, Table("SupportConversationEvents").Columns.Select(c => c.Name).Order(StringComparer.Ordinal));
        foreach (var table in migration.UpOperations.OfType<CreateTableOperation>())
        {
            Assert.Equal(new[] { "Id" }, table.PrimaryKey!.Columns);
            var id = table.Columns.Single(c => c.Name == "Id"); Assert.Equal("int", id.ColumnType); Assert.False(id.IsNullable);
            Assert.NotNull(id.FindAnnotation("MySQL:ValueGenerationStrategy"));
            foreach (var c in table.Columns.Where(c => c.Name.EndsWith("Id", StringComparison.Ordinal))) Assert.Equal("int", c.ColumnType);
        }
    }

    [Theory]
    [InlineData("SupportContactGrants", "VenueId,TournamentId")]
    [InlineData("SupportConversationEvents", "OldStatus,OldAssigneeId,NewAssigneeId,Note")]
    public void NewTableNullabilityAndTextLimitsAreExact(string name, string nullable)
    {
        var table = Table(name); var expected = nullable.Split(',').ToHashSet(StringComparer.Ordinal);
        Assert.All(table.Columns, c => Assert.Equal(expected.Contains(c.Name), c.IsNullable));
        Assert.Equal("datetime(6)", table.Columns.Single(c => c.Name == "CreatedAt").ColumnType);
        var text = table.Columns.Single(c => c.Name == (name == "SupportContactGrants" ? "Reason" : "Note"));
        Assert.Equal(500, text.MaxLength); Assert.Equal("varchar(500)", text.ColumnType);
    }

    [Fact]
    public void BothScopeChecksAllowGeneralButRejectSimultaneousVenueAndTournament()
    {
        var conversation = Assert.Single(migration.UpOperations.OfType<AddCheckConstraintOperation>());
        Assert.Equal("Conversations", conversation.Table); Assert.Equal("CK_Conversations_SupportScope", conversation.Name); Assert.Equal(Scope, conversation.Sql);
        var grant = Assert.Single(Table("SupportContactGrants").CheckConstraints);
        Assert.Equal("CK_SupportContactGrants_Scope", grant.Name); Assert.Equal(Scope, grant.Sql);
        Assert.Equal(2, Regex.Matches(Script(), @"\bCHECK\s*\(").Count);
    }

    [Fact]
    public void ExactFourteenIndexesPreservePairUniquenessAndOnlyAddTheApprovedMessageIndex()
    {
        string[] expected = [
            "Conversations:AssignedStaffId,LastMessageAt,Id", "Conversations:CustomerId,LastMessageAt,Id", "Conversations:InitiatedByUserId",
            "Conversations:Status,LastMessageAt,Id", "Conversations:TournamentId", "Conversations:VenueId",
            "Messages:ConversationId,IsDeleted,SentAt,Id", "SupportContactGrants:CustomerId", "SupportContactGrants:GrantedByUserId",
            "SupportContactGrants:OperatorId,CustomerId", "SupportContactGrants:TournamentId", "SupportContactGrants:VenueId",
            "SupportConversationEvents:ActorUserId", "SupportConversationEvents:ConversationId,Id"];
        var indexes = migration.UpOperations.OfType<CreateIndexOperation>().ToArray();
        Assert.Equal(expected.Order(StringComparer.Ordinal), indexes.Select(i => i.Table + ":" + string.Join(',', i.Columns)).Order(StringComparer.Ordinal));
        var unique = Assert.Single(indexes, i => i.IsUnique); Assert.Equal("SupportContactGrants", unique.Table);
        Assert.Equal("IX_SupportContactGrants_OperatorId_CustomerId", unique.Name); Assert.Equal(new[] { "OperatorId", "CustomerId" }, unique.Columns);
        Assert.Single(indexes, i => i.Table == "Messages");
        var target = migration.TargetModel.FindEntityType(Entity("Conversation"))!;
        foreach (var column in new[] { "CustomerId", "AssignedStaffId" }) Assert.Contains(target.GetIndexes(), i => i.Properties.Select(p => p.Name).SequenceEqual([column]));
    }

    [Fact]
    public void ExactTenNewForeignKeysUseRestrictAndNeverReferenceHistoricalAssignees()
    {
        var keys = migration.UpOperations.OfType<AddForeignKeyOperation>().Concat(migration.UpOperations.OfType<CreateTableOperation>().SelectMany(t => t.ForeignKeys)).ToArray();
        string[] expected = ["Conversations:InitiatedByUserId->Users:Id", "Conversations:VenueId->venues:id", "Conversations:TournamentId->tournaments:id",
            "SupportContactGrants:OperatorId->Users:Id", "SupportContactGrants:CustomerId->Users:Id", "SupportContactGrants:GrantedByUserId->Users:Id",
            "SupportContactGrants:VenueId->venues:id", "SupportContactGrants:TournamentId->tournaments:id",
            "SupportConversationEvents:ConversationId->Conversations:Id", "SupportConversationEvents:ActorUserId->Users:Id"];
        Assert.Equal(expected.Order(StringComparer.Ordinal), keys.Select(k => k.Table + ":" + string.Join(',', k.Columns) + "->" + k.PrincipalTable + ":" + string.Join(',', k.PrincipalColumns!)).Order(StringComparer.Ordinal));
        Assert.All(keys, k => { Assert.Equal(ReferentialAction.Restrict, k.OnDelete); Assert.Null(k.PrincipalSchema); });
        Assert.DoesNotContain(keys, k => k.Columns.Any(c => c is "OldAssigneeId" or "NewAssigneeId"));
    }

    [Fact]
    public void ExternalTournamentOperationsAndSqlAreExplicitExactlyTwice()
    {
        var keys = migration.UpOperations.OfType<AddForeignKeyOperation>().Where(k => k.PrincipalTable == "tournaments").ToArray();
        Assert.Equal(new[] { "Conversations", "SupportContactGrants" }, keys.Select(k => k.Table).Order(StringComparer.Ordinal));
        foreach (var k in keys)
        {
            Assert.Equal(new[] { "TournamentId" }, k.Columns); Assert.Equal(new[] { "id" }, k.PrincipalColumns);
            Assert.Contains($"ALTER TABLE `{k.Table}` ADD CONSTRAINT `{k.Name}` FOREIGN KEY (`TournamentId`) REFERENCES `tournaments` (`id`) ON DELETE RESTRICT;", Script());
        }
        Assert.Equal(2, Regex.Matches(Script(), @"REFERENCES `tournaments` \(`id`\) ON DELETE RESTRICT").Count);
    }

    [Theory]
    [InlineData("EventType", false)][InlineData("NewStatus", false)][InlineData("OldStatus", true)]
    public void ActualEmittedEventColumnsHaveUtf8mb4BinaryCollation(string name, bool nullable)
    {
        var column = Table("SupportConversationEvents").Columns.Single(c => c.Name == name);
        Assert.Equal("utf8mb4_bin", column.Collation); Assert.Equal(30, column.MaxLength); Assert.Equal(nullable, column.IsNullable);
        Assert.Contains($"`{name}` varchar(30) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin {(nullable ? "NULL" : "NOT NULL")}", Script());
    }

    [Fact]
    public void SnapshotDesignerAndCurrentModelAgreeWithoutManagingTheSupplementalTable()
    {
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model;
        var initializer = db.GetService<IModelRuntimeInitializer>(); var differ = db.GetService<IMigrationsModelDiffer>();
        var current = db.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        foreach (var model in new[] { snapshot, migration.TargetModel })
        {
            var delta = differ.GetDifferences(initializer.Initialize(model, designTime: true).GetRelationalModel(), current);
            if (!ReferenceEquals(model, snapshot))
            {
                // Compare the frozen support model while accounting for separately migrated modules.
                const string auditTable = "RankSeasonFinalizationAudits";
                var source = Assert.Single(delta.OfType<AddColumnOperation>(), op => op.Table == auditTable && op.Name == "Source");
                Assert.Equal("MANUAL", source.DefaultValue);
                Assert.False(source.IsNullable);
                var actor = Assert.Single(delta.OfType<AlterColumnOperation>(), op => op.Table == auditTable && op.Name == "ActorUserId");
                Assert.True(actor.IsNullable);
                var auditCheck = Assert.Single(delta.OfType<AddCheckConstraintOperation>(), op => op.Table == auditTable && op.Name == "CK_FinalizeAudit_SourceActor");
                var approvedCheck = Assert.Single(new AddRankSeasonFinalizationAuditSource().UpOperations.OfType<AddCheckConstraintOperation>());
                Assert.Equal(approvedCheck.Sql, auditCheck.Sql);
                delta = delta.Where(op => op != source && op != actor && op != auditCheck).ToArray();
                var approvedCourtColumns = new AddRecurringBookingAndGroupPayment().UpOperations
                    .Concat(new PublishOpenPlayFromBooking().UpOperations)
                    .OfType<AddColumnOperation>().Where(column => column.Table == "courts")
                    .ToDictionary(column => column.Name);
                foreach (var column in delta.OfType<AddColumnOperation>().Where(column => column.Table == "courts"))
                {
                    Assert.True(approvedCourtColumns.TryGetValue(column.Name, out var approved), column.Name);
                    Assert.Equal(approved.ColumnType, column.ColumnType);
                    Assert.Equal(approved.IsNullable, column.IsNullable);
                }
                string[] bookingTables = ["booking_attendance", "booking_participants", "BookingGroups", "RecurringBookingRequests", "VoucherReservations", "match_sportsmanship", "PaymentAllocations", "PaymentReviewNotes", "SePayReceiverAccounts", "SePayReceiverRoutes", "SePayAttempts", "SePayEvents", "BankHubAttempts", "BankHubConnections", "BankHubEvents", "Bookings", "BookingDetails", "BookingRefunds", "Payments", "PayOSWebhookEvents", "Reviews", "Vouchers", "VoucherUsages"];
                delta = delta.Where(op => !bookingTables.Contains(op switch {
                    CreateTableOperation t => t.Name, CreateIndexOperation i => i.Table,
                    AddForeignKeyOperation f => f.Table, AddColumnOperation c => c.Table,
                    AlterColumnOperation c => c.Table, DropForeignKeyOperation f => f.Table, DropIndexOperation i => i.Table,
                    DropColumnOperation c => c.Table, AddCheckConstraintOperation c => c.Table, DropCheckConstraintOperation c => c.Table, _ => ""
                }, StringComparer.Ordinal) && op is not AddColumnOperation { Table: "courts" }).ToArray();
            }
            if (ReferenceEquals(model, snapshot)) Assert.Empty(delta);
            else
            {
                // The frozen CP7 Designer retains old Rank CHECKs. Develop explicitly migrates those two CHECKs.
                // The later support and booking migrations add these four independently owned tables.
                string[] laterTables = ["SupportNotificationDeliveries", "SupportNotificationOutbox", "booking_audit_logs", "notification_outbox"];
                Assert.Equal(laterTables,
                    delta.OfType<CreateTableOperation>().Select(t => t.Name).Order(StringComparer.Ordinal));
                var rankChecks = new[] { "RankSeasons:CK_RankSeasons_VoidedAt", "RankSeasonVoidAudits:CK_VoidAudit_Decision" };
                Assert.Equal(rankChecks.Order(), delta.OfType<DropCheckConstraintOperation>().Select(c => c.Table + ":" + c.Name).Order());
                Assert.Equal(rankChecks.Order(), delta.OfType<AddCheckConstraintOperation>().Select(c => c.Table + ":" + c.Name).Order());
                var approvedRankSql = string.Join("\n", new AllowVoidExpiredUpcomingRankSeason().UpOperations.OfType<SqlOperation>().Select(o => o.Sql));
                foreach (var check in delta.OfType<AddCheckConstraintOperation>())
                    Assert.Contains("ADD CONSTRAINT " + check.Name + " CHECK (" + check.Sql + ")", approvedRankSql);
                var profilePhoneIndex = Assert.Single(delta.OfType<CreateIndexOperation>(), index => index.Table == "UserProfiles");
                var approvedPhoneIndex = Assert.Single(new UpgradeBookingAndOpenPlayFlows().UpOperations
                    .OfType<CreateIndexOperation>(), index => index.Table == "UserProfiles");
                Assert.Equal(approvedPhoneIndex.Name, profilePhoneIndex.Name);
                Assert.Equal(approvedPhoneIndex.Columns, profilePhoneIndex.Columns);
                Assert.Equal(approvedPhoneIndex.IsUnique, profilePhoneIndex.IsUnique);
                Assert.All(delta.Where(op => op != profilePhoneIndex &&
                    op is not (DropCheckConstraintOperation or AddCheckConstraintOperation)), op => {
                    Assert.True(op is CreateTableOperation or CreateIndexOperation);
                    var table = op is CreateTableOperation t ? t.Name : ((CreateIndexOperation)op).Table;
                    Assert.Contains(table, laterTables);
                });
            }
            var external = model.FindEntityType("SportHub.API.Data.ReadModels.SupportTournamentOwnershipRow")!;
            Assert.Null(external.FindPrimaryKey()); Assert.Null(external.GetTableName()); Assert.Equal("tournaments", external.GetViewName());
            Assert.Equal(new[] { "CreatedByUserId", "Id", "VenueId" }, external.GetProperties().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.DoesNotContain(model.GetEntityTypes(), t => t.GetTableName() == "tournaments");
            // External FKs are migration-owned operations, not fabricated Snapshot relationships.
            Assert.DoesNotContain(model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()), k => k.Properties.Any(p => p.Name == "TournamentId") && k.DeclaringEntityType.Name.StartsWith("SportHub.API.Entities.Support", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void UpAndSqlContainOnlyApprovedAdditionsAndOneN3HistoryInsert()
    {
        Assert.All(migration.UpOperations, op => Assert.True(op is AddColumnOperation or CreateTableOperation or CreateIndexOperation or AddCheckConstraintOperation or AddForeignKeyOperation or SqlOperation, op.GetType().Name));
        var sql = Script(); Assert.DoesNotContain("UNSIGNED", sql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(@"(?i)\b(UPDATE|DELETE|TRUNCATE|RENAME)\b(?!\s+RESTRICT)", sql.Replace("ON DELETE RESTRICT", ""));
        Assert.DoesNotMatch(@"(?i)DROP\s+(TABLE|COLUMN|INDEX|FOREIGN|CONSTRAINT)", sql);
        Assert.Single(Regex.Matches(sql, @"INSERT INTO `__EFMigrationsHistory`").Cast<Match>());
        Assert.Single(Regex.Matches(sql, Regex.Escape(Current)).Cast<Match>()); Assert.DoesNotContain(Previous, sql);
        Assert.Contains($"VALUES ('{Current}', '10.0.11');", sql);
        foreach (var statement in sql.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            Assert.Matches(@"^(START TRANSACTION|COMMIT|INSERT INTO `__EFMigrationsHistory`|ALTER TABLE `(Conversations|SupportContactGrants)`|CREATE TABLE `(SupportContactGrants|SupportConversationEvents)`|CREATE (UNIQUE )?INDEX `[^`]+` ON `(Conversations|Messages|SupportContactGrants|SupportConversationEvents)`)", statement);
    }

    [Fact]
    public void ExportedSqlIsExactlyTheProductionIncrementalScriptApartFromTerminalWhitespace()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        const string path = "docs/operations/n3-support-policy-b/20261123130131-to-20261126085235.sql";
        while (root != null && !File.Exists(Path.Combine(root.FullName, path))) root = root.Parent;
        Assert.NotNull(root);
        Assert.Equal(Script().TrimEnd(), File.ReadAllText(Path.Combine(root!.FullName, path)).Replace("\r\n", "\n").TrimEnd());
    }

    [Fact]
    public void DownOnlyReversesN3AdditionsAndNeverTouchesTheSupplementalTable()
    {
        var down = migration.DownOperations;
        Assert.All(down, op => Assert.True(op is DropTableOperation or DropColumnOperation or DropIndexOperation or DropForeignKeyOperation or DropCheckConstraintOperation));
        Assert.Equal(new[] { "SupportContactGrants", "SupportConversationEvents" }, down.OfType<DropTableOperation>().Select(t => t.Name).Order(StringComparer.Ordinal));
        Assert.Equal(Added, down.OfType<DropColumnOperation>().Select(c => c.Name).Order(StringComparer.Ordinal));
        Assert.All(down.OfType<DropColumnOperation>(), c => Assert.Equal("Conversations", c.Table));
        Assert.Equal(4, down.OfType<DropForeignKeyOperation>().Count());
        Assert.Equal(7, down.OfType<DropIndexOperation>().Count()); Assert.Single(down.OfType<DropCheckConstraintOperation>());
    }

    private sealed class NoConnections : DbConnectionInterceptor
    {
        public int Attempts;
        public override InterceptionResult ConnectionOpening(DbConnection connection, ConnectionEventData eventData, InterceptionResult result)
        { Attempts++; throw new InvalidOperationException("D1 forbids database connections."); }
        public override ValueTask<InterceptionResult> ConnectionOpeningAsync(DbConnection connection, ConnectionEventData eventData,
            InterceptionResult result, CancellationToken token = default)
        { Attempts++; throw new InvalidOperationException("D1 forbids database connections."); }
    }
}
