using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddSupportPolicyB : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "AssignedAt",
                table: "Conversations",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClosedAt",
                table: "Conversations",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InitiatedByUserId",
                table: "Conversations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastMessageAt",
                table: "Conversations",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ResolvedAt",
                table: "Conversations",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TournamentId",
                table: "Conversations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "VenueId",
                table: "Conversations",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "Conversations",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            // Initialize legacy rows to zero without leaving a permanent database default.
            // The model/application supplies Version for all subsequent inserts.
            migrationBuilder.Sql("ALTER TABLE `Conversations` ALTER COLUMN `Version` DROP DEFAULT;");

            migrationBuilder.CreateTable(
                name: "SupportContactGrants",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    OperatorId = table.Column<int>(type: "int", nullable: false),
                    CustomerId = table.Column<int>(type: "int", nullable: false),
                    GrantedByUserId = table.Column<int>(type: "int", nullable: false),
                    VenueId = table.Column<int>(type: "int", nullable: true),
                    TournamentId = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportContactGrants", x => x.Id);
                    table.CheckConstraint("CK_SupportContactGrants_Scope", "`VenueId` IS NULL OR `TournamentId` IS NULL");
                    table.ForeignKey(
                        name: "FK_SupportContactGrants_Users_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupportContactGrants_Users_GrantedByUserId",
                        column: x => x.GrantedByUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupportContactGrants_Users_OperatorId",
                        column: x => x.OperatorId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupportContactGrants_venues_VenueId",
                        column: x => x.VenueId,
                        principalTable: "venues",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "SupportConversationEvents",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    ConversationId = table.Column<int>(type: "int", nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: false),
                    // Provider 10.0.9 omits Collation metadata in DDL; use the N2 store-type workaround.
                    EventType = table.Column<string>(type: "varchar(30) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 30, nullable: false, collation: "utf8mb4_bin"),
                    OldStatus = table.Column<string>(type: "varchar(30) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 30, nullable: true, collation: "utf8mb4_bin"),
                    NewStatus = table.Column<string>(type: "varchar(30) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 30, nullable: false, collation: "utf8mb4_bin"),
                    OldAssigneeId = table.Column<int>(type: "int", nullable: true),
                    NewAssigneeId = table.Column<int>(type: "int", nullable: true),
                    Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportConversationEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SupportConversationEvents_Conversations_ConversationId",
                        column: x => x.ConversationId,
                        principalTable: "Conversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupportConversationEvents_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Messages_ConversationId_IsDeleted_SentAt_Id",
                table: "Messages",
                columns: new[] { "ConversationId", "IsDeleted", "SentAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_AssignedStaffId_LastMessageAt_Id",
                table: "Conversations",
                columns: new[] { "AssignedStaffId", "LastMessageAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_CustomerId_LastMessageAt_Id",
                table: "Conversations",
                columns: new[] { "CustomerId", "LastMessageAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_InitiatedByUserId",
                table: "Conversations",
                column: "InitiatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_Status_LastMessageAt_Id",
                table: "Conversations",
                columns: new[] { "Status", "LastMessageAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_TournamentId",
                table: "Conversations",
                column: "TournamentId");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_VenueId",
                table: "Conversations",
                column: "VenueId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Conversations_SupportScope",
                table: "Conversations",
                sql: "`VenueId` IS NULL OR `TournamentId` IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SupportContactGrants_CustomerId",
                table: "SupportContactGrants",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportContactGrants_GrantedByUserId",
                table: "SupportContactGrants",
                column: "GrantedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportContactGrants_OperatorId_CustomerId",
                table: "SupportContactGrants",
                columns: new[] { "OperatorId", "CustomerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportContactGrants_TournamentId",
                table: "SupportContactGrants",
                column: "TournamentId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportContactGrants_VenueId",
                table: "SupportContactGrants",
                column: "VenueId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportConversationEvents_ActorUserId",
                table: "SupportConversationEvents",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportConversationEvents_ConversationId_Id",
                table: "SupportConversationEvents",
                columns: new[] { "ConversationId", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_Conversations_Users_InitiatedByUserId",
                table: "Conversations",
                column: "InitiatedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Conversations_venues_VenueId",
                table: "Conversations",
                column: "VenueId",
                principalTable: "venues",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // Supplemental table: deliberately not an EF domain entity or Snapshot relationship.
            // Later database preflight must verify its identity, signed key and InnoDB engine.
            migrationBuilder.AddForeignKey(
                name: "FK_Conversations_tournaments_TournamentId",
                table: "Conversations",
                column: "TournamentId",
                principalTable: "tournaments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SupportContactGrants_tournaments_TournamentId",
                table: "SupportContactGrants",
                column: "TournamentId",
                principalTable: "tournaments",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Destructive reversal of N3 additions only. Never run automatically; MySQL DDL
            // is not an atomic rollback and N3 conversations/events may already hold evidence.
            migrationBuilder.DropForeignKey(
                name: "FK_Conversations_tournaments_TournamentId",
                table: "Conversations");

            migrationBuilder.DropForeignKey(
                name: "FK_SupportContactGrants_tournaments_TournamentId",
                table: "SupportContactGrants");

            migrationBuilder.DropForeignKey(
                name: "FK_Conversations_Users_InitiatedByUserId",
                table: "Conversations");

            migrationBuilder.DropForeignKey(
                name: "FK_Conversations_venues_VenueId",
                table: "Conversations");

            migrationBuilder.DropTable(
                name: "SupportContactGrants");

            migrationBuilder.DropTable(
                name: "SupportConversationEvents");

            migrationBuilder.DropIndex(
                name: "IX_Messages_ConversationId_IsDeleted_SentAt_Id",
                table: "Messages");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_AssignedStaffId_LastMessageAt_Id",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_CustomerId_LastMessageAt_Id",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_InitiatedByUserId",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_Status_LastMessageAt_Id",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_TournamentId",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_VenueId",
                table: "Conversations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Conversations_SupportScope",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "AssignedAt",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "InitiatedByUserId",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "LastMessageAt",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "ResolvedAt",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "TournamentId",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "VenueId",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Conversations");
        }
    }
}
