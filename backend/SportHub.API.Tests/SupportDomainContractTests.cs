using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SportHub.API.Data;
using SportHub.API.Domain.Support;
using SportHub.API.DTOs.Support;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services.Interfaces;
using Xunit;

namespace SportHub.API.Tests;

public sealed class SupportDomainContractTests
{
    [Fact]
    public void PersistedStatusValuesAndLegacyAssignmentDistinctionArePreserved()
    {
        Assert.Equal(0, (int)ConversationStatus.Pending); Assert.Equal(1, (int)ConversationStatus.InProgress);
        Assert.Equal(2, (int)ConversationStatus.Closed); Assert.Equal(3, (int)ConversationStatus.Resolved);
        Assert.Equal("OPEN", SupportStatusContract.ToApi(ConversationStatus.Pending));
        Assert.Equal("OPEN", SupportStatusContract.ToApi(ConversationStatus.InProgress));
        Assert.Equal(ConversationStatus.Pending, SupportStatusContract.ToStored("OPEN", null));
        Assert.Equal(ConversationStatus.InProgress, SupportStatusContract.ToStored("OPEN", 8));
        Assert.Equal(ConversationStatus.Resolved, SupportStatusContract.ToStored("RESOLVED", 8));
        Assert.Equal("CLOSED", SupportStatusContract.ToApi(ConversationStatus.Closed));
        Assert.Throws<ArgumentOutOfRangeException>(() => SupportStatusContract.ToApi((ConversationStatus)99));
        Assert.Throws<ArgumentException>(() => SupportStatusContract.ToStored("open", null));
        Assert.Throws<ArgumentOutOfRangeException>(() => SupportStatusContract.ToStored("OPEN", 0));
    }
    [Theory]
    [InlineData(null, null, true)][InlineData(2, null, false)][InlineData(null, 3, false)]
    public void ScopeHasExactValueEquality(int? venue, int? tournament, bool general)
    { var s = new SupportScope(venue, tournament); Assert.Equal(general, s.IsGeneral); Assert.Equal(s, new SupportScope(venue, tournament)); }
    [Theory]
    [InlineData(1, 2)][InlineData(0, null)][InlineData(null, -1)]
    public void InvalidScopeIsRejected(int? venue, int? tournament) => Assert.Throws<ArgumentException>(() => new SupportScope(venue, tournament));
    [Fact]
    public void TournamentOwnershipUsesCreatorOrAssociatedVenueOwnerOnly()
    {
        var tournament = new SupportTournamentOwnership(4, 10, 6, 11);
        Assert.True(tournament.IsOwnedBy(10)); Assert.True(tournament.IsOwnedBy(11)); Assert.False(tournament.IsOwnedBy(12));
        Assert.False(tournament.IsOwnedBy(0));
        Assert.False(new SupportTournamentOwnership(4, 10, null, null).IsOwnedBy(11));
    }
    [Fact]
    public void CustomerCannotSupplyScopeAndValidationEnforcesTextBounds()
    {
        var properties = typeof(CreateSupportConversationRequest).GetProperties().Select(p => p.Name).Order().ToArray();
        Assert.Equal(new[] { "InitialMessage", "Subject" }, properties);
        Assert.False(Valid(new CreateSupportConversationRequest { Subject = " ", InitialMessage = "hello" }));
        Assert.False(Valid(new CreateSupportConversationRequest { Subject = new('x', 201), InitialMessage = "hello" }));
        Assert.False(Valid(new SendSupportMessageRequest { Content = new('x', 10001) }));
        Assert.True(Valid(new CreateSupportConversationRequest { Subject = "Help", InitialMessage = new('x', 10000) }));
        Assert.False(Valid(new SupportPageRequest { Page = 0 })); Assert.False(Valid(new SupportPageRequest { PageSize = 101 }));
        Assert.True(Valid(new SupportPageRequest()));
        Assert.False(Valid(new AssignSupportConversationRequest { StaffId = 2 }));
        Assert.True(Valid(new AssignSupportConversationRequest { StaffId = 2, ExpectedVersion = 0 }));
        Assert.False(Valid(new UpdateSupportConversationStatusRequest { Status = "Pending", ExpectedVersion = 0 }));
        Assert.False(Valid(new SupportContactGrantRequest { OperatorId = 2, CustomerUserId = 3, VenueId = 4, TournamentId = 5, Reason = "fixture" }));
        Assert.True(Valid(new SupportContactGrantRequest { OperatorId = 2, CustomerUserId = 3, Reason = "fixture" }));
    }
    private static bool Valid(object request) => Validator.TryValidateObject(request, new(request), [], true);
    [Fact]
    public void ModelAddsOnlySupportDeltaAndDoesNotAdoptTournamentOrRewriteLegacyTypes()
    {
        // Provider metadata only; no factory/configuration/secrets, no connection opening.
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=model_only;User ID=unused;Pooling=false").Options);
        var model = db.GetService<IDesignTimeModel>().Model;
        var c = model.FindEntityType(typeof(Conversation))!;
        Assert.True(c.FindProperty(nameof(Conversation.Version))!.IsConcurrencyToken);
        Assert.Equal("longtext", c.FindProperty(nameof(Conversation.Subject))!.GetColumnType());
        Assert.True(c.FindProperty(nameof(Conversation.LastMessageAt))!.IsNullable);
        Assert.Equal(typeof(int), c.FindProperty(nameof(Conversation.CustomerId))!.ClrType);
        Assert.Equal(DeleteBehavior.SetNull, c.GetForeignKeys().Single(f => f.Properties.Single().Name == "AssignedStaffId").DeleteBehavior);
        var g = model.FindEntityType(typeof(SupportContactGrant))!;
        Assert.Contains(g.GetIndexes(), i => i.IsUnique && i.Properties.Select(p => p.Name).SequenceEqual(new[] { "OperatorId", "CustomerId" }));
        Assert.All(g.GetForeignKeys(), f => Assert.Equal(DeleteBehavior.Restrict, f.DeleteBehavior));
        var e = model.FindEntityType(typeof(SupportConversationEvent))!;
        Assert.DoesNotContain(e.GetForeignKeys(), f => f.Properties.Any(p => p.Name is "OldAssigneeId" or "NewAssigneeId"));
        Assert.All(e.GetForeignKeys(), f => Assert.Equal(DeleteBehavior.Restrict, f.DeleteBehavior));
        Assert.DoesNotContain(model.GetEntityTypes(), t => t.GetTableName() == "tournaments");
        var ownership = model.FindEntityType(typeof(SportHub.API.Data.ReadModels.SupportTournamentOwnershipRow))!;
        Assert.Null(ownership.FindPrimaryKey()); Assert.Null(ownership.GetTableName());
        Assert.Equal("tournaments", ownership.GetViewName());
        Assert.Empty(ownership.GetForeignKeys()); Assert.Empty(ownership.GetNavigations());
        Assert.Equal(new[] { "CreatedByUserId", "Id", "VenueId" }, ownership.GetProperties().Select(p => p.Name).Order().ToArray());
        var view = StoreObjectIdentifier.View("tournaments", null);
        Assert.Equal("id", ownership.FindProperty("Id")!.GetColumnName(view));
        Assert.Equal("created_by", ownership.FindProperty("CreatedByUserId")!.GetColumnName(view));
        Assert.Equal("venue_id", ownership.FindProperty("VenueId")!.GetColumnName(view));
        Assert.False(ownership.FindProperty("CreatedByUserId")!.IsNullable);
        Assert.True(ownership.FindProperty("VenueId")!.IsNullable);
        Assert.Contains(model.FindEntityType(typeof(Message))!.GetIndexes(), i => i.Properties.Select(p => p.Name)
            .SequenceEqual(new[] { "ConversationId", "IsDeleted", "SentAt", "Id" }));
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
        // D1 now supplies the Snapshot: compare production design-time relational metadata.
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot!;
        var snapshotModel = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot.Model, designTime: true);
        Assert.Empty(db.GetService<IMigrationsModelDiffer>().GetDifferences(snapshotModel.GetRelationalModel(), model.GetRelationalModel()));
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }
    [Fact]
    public void ProposedModelDifferenceIsRestrictedToSupportWithoutGeneratingMigrationOrSql()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=offline.invalid;Database=model_only;User ID=unused;Pooling=false").Options);
        // Pin the actual N2 TargetModel, never the moving current Snapshot, for the N3 delta.
        var assembly = db.GetService<IMigrationsAssembly>();
        var n2 = assembly.CreateMigration(assembly.Migrations["20261123130131_AddPasswordReset"], db.Database.ProviderName!);
        var baseline = db.GetService<IModelRuntimeInitializer>().Initialize(n2.TargetModel, designTime: true);
        // Keep this historical N2 -> CP7 contract bounded; notification delta is checked separately.
        var cp7 = assembly.CreateMigration(assembly.Migrations["20261126085235_AddSupportPolicyB"], db.Database.ProviderName!);
        var current = db.GetService<IModelRuntimeInitializer>().Initialize(cp7.TargetModel, designTime: true);
        var differences = db.GetService<IMigrationsModelDiffer>().GetDifferences(baseline.GetRelationalModel(), current.GetRelationalModel());
        Assert.NotEmpty(differences);
        var allowed = new[] { "Conversations", "Messages", "SupportContactGrants", "SupportConversationEvents" };
        foreach (var operation in differences)
        {
            var table = operation switch
            {
                CreateTableOperation o => o.Name,
                AddColumnOperation o => o.Table,
                AddForeignKeyOperation o => o.Table,
                AddCheckConstraintOperation o => o.Table,
                CreateIndexOperation o => o.Table,
                _ => throw new InvalidOperationException("Unexpected model operation: " + operation.GetType().Name)
            };
            Assert.Contains(table, allowed);
        }
        Assert.Equal(2, differences.OfType<CreateTableOperation>().Count());
        Assert.DoesNotContain(differences, o => o is SqlOperation or InsertDataOperation or UpdateDataOperation or DeleteDataOperation);
        Assert.Equal(new[] { "SupportContactGrants", "SupportConversationEvents" },
            differences.OfType<CreateTableOperation>().Select(o => o.Name).Order(StringComparer.Ordinal));
        var columns = differences.OfType<AddColumnOperation>().ToArray();
        Assert.All(columns, o => Assert.Equal("Conversations", o.Table));
        Assert.Equal(new[] { "AssignedAt", "ClosedAt", "InitiatedByUserId", "LastMessageAt", "ResolvedAt", "TournamentId", "VenueId", "Version" },
            columns.Select(o => o.Name).Order(StringComparer.Ordinal));
        string[] indexes = [
            "Conversations:AssignedStaffId,LastMessageAt,Id", "Conversations:CustomerId,LastMessageAt,Id", "Conversations:InitiatedByUserId",
            "Conversations:Status,LastMessageAt,Id", "Conversations:TournamentId", "Conversations:VenueId",
            "Messages:ConversationId,IsDeleted,SentAt,Id", "SupportContactGrants:CustomerId", "SupportContactGrants:GrantedByUserId",
            "SupportContactGrants:OperatorId,CustomerId", "SupportContactGrants:TournamentId", "SupportContactGrants:VenueId",
            "SupportConversationEvents:ActorUserId", "SupportConversationEvents:ConversationId,Id"];
        Assert.Equal(indexes.Order(StringComparer.Ordinal), differences.OfType<CreateIndexOperation>()
            .Select(o => o.Table + ":" + string.Join(',', o.Columns)).Order(StringComparer.Ordinal));
        var relationships = differences.OfType<AddForeignKeyOperation>().ToArray();
        Assert.All(relationships, o => { Assert.Equal("Conversations", o.Table); Assert.Equal(ReferentialAction.Restrict, o.OnDelete); });
        Assert.Equal(new[] { "InitiatedByUserId->Users:Id", "VenueId->venues:id" }, relationships
            .Select(o => string.Join(',', o.Columns) + "->" + o.PrincipalTable + ":" + string.Join(',', o.PrincipalColumns!)).Order(StringComparer.Ordinal));
        var check = Assert.Single(differences.OfType<AddCheckConstraintOperation>());
        Assert.Equal("Conversations", check.Table); Assert.Equal("CK_Conversations_SupportScope", check.Name);
        Assert.Equal("`VenueId` IS NULL OR `TournamentId` IS NULL", check.Sql);

        // The two external FKs are migration-owned; the keyless projection cannot model them.
        // Inspect the actual D1 operations as in SupportSchemaMigrationTests, not fictitious Snapshot FKs.
        var d1 = assembly.CreateMigration(assembly.Migrations["20261126085235_AddSupportPolicyB"], db.Database.ProviderName!);
        var external = d1.UpOperations.OfType<AddForeignKeyOperation>().Where(o => o.PrincipalTable == "tournaments").ToArray();
        Assert.Equal(new[] { "Conversations", "SupportContactGrants" }, external.Select(o => o.Table).Order(StringComparer.Ordinal));
        Assert.All(external, o =>
        {
            Assert.Equal(new[] { "TournamentId" }, o.Columns); Assert.Equal(new[] { "id" }, o.PrincipalColumns);
            Assert.Null(o.PrincipalSchema); Assert.Equal(ReferentialAction.Restrict, o.OnDelete);
        });
        Assert.DoesNotContain(relationships, o => o.PrincipalTable == "tournaments");
        Assert.Equal(ConnectionState.Closed, db.Database.GetDbConnection().State);
    }
}
