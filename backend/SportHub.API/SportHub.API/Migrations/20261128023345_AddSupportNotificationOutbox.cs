using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddSupportNotificationOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "SupportNotificationOutbox",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    // Provider 10.0.9 omits Collation metadata in DDL; preserve the CP7 store-type workaround.
                    EventId = table.Column<string>(type: "varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 32, nullable: false, collation: "utf8mb4_bin"),
                    MessageId = table.Column<int>(type: "int", nullable: false),
                    ConversationId = table.Column<int>(type: "int", nullable: false),
                    EventType = table.Column<string>(type: "varchar(40) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 40, nullable: false, collation: "utf8mb4_bin"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    State = table.Column<string>(type: "varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 16, nullable: false, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportNotificationOutbox", x => x.Id);
                    table.UniqueConstraint("AK_SupportNotificationOutbox_Id_MessageId", x => new { x.Id, x.MessageId });
                    table.CheckConstraint("CK_SupportOutbox_State", "`State` IN ('PENDING','EXPANDED')");
                    table.ForeignKey(
                        name: "FK_SupportNotificationOutbox_Conversations_ConversationId",
                        column: x => x.ConversationId,
                        principalTable: "Conversations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupportNotificationOutbox_Messages_MessageId",
                        column: x => x.MessageId,
                        principalTable: "Messages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "SupportNotificationDeliveries",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    OutboxId = table.Column<long>(type: "bigint", nullable: false),
                    MessageId = table.Column<int>(type: "int", nullable: false),
                    RecipientUserId = table.Column<int>(type: "int", nullable: false),
                    Channel = table.Column<string>(type: "varchar(8) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 8, nullable: false, collation: "utf8mb4_bin"),
                    Status = table.Column<string>(type: "varchar(16) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 16, nullable: false, collation: "utf8mb4_bin"),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    LeaseOwner = table.Column<string>(type: "varchar(32) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 32, nullable: true, collation: "utf8mb4_bin"),
                    LeaseExpiresAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    LastError = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SupportNotificationDeliveries", x => x.Id);
                    table.CheckConstraint("CK_SupportDelivery_Channel", "`Channel` IN ('REALTIME','EMAIL')");
                    table.CheckConstraint("CK_SupportDelivery_State", "`Attempts` >= 0 AND `Status` IN ('PENDING','LEASED','SENDING','AWAITING_ACK','SENT','SUPPRESSED','FAILED','AMBIGUOUS')");
                    table.ForeignKey(
                        name: "FK_SupportNotificationDeliveries_SupportNotificationOutbox_Outb~",
                        columns: x => new { x.OutboxId, x.MessageId },
                        principalTable: "SupportNotificationOutbox",
                        principalColumns: new[] { "Id", "MessageId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_SupportNotificationDeliveries_Users_RecipientUserId",
                        column: x => x.RecipientUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_SupportNotificationDeliveries_MessageId_RecipientUserId_Chan~",
                table: "SupportNotificationDeliveries",
                columns: new[] { "MessageId", "RecipientUserId", "Channel" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportNotificationDeliveries_OutboxId_MessageId",
                table: "SupportNotificationDeliveries",
                columns: new[] { "OutboxId", "MessageId" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportNotificationDeliveries_RecipientUserId",
                table: "SupportNotificationDeliveries",
                column: "RecipientUserId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportNotificationDeliveries_Status_LeaseExpiresAt",
                table: "SupportNotificationDeliveries",
                columns: new[] { "Status", "LeaseExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportNotificationDeliveries_Status_NextAttemptAt_Id",
                table: "SupportNotificationDeliveries",
                columns: new[] { "Status", "NextAttemptAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_SupportNotificationOutbox_ConversationId",
                table: "SupportNotificationOutbox",
                column: "ConversationId");

            migrationBuilder.CreateIndex(
                name: "IX_SupportNotificationOutbox_EventId",
                table: "SupportNotificationOutbox",
                column: "EventId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportNotificationOutbox_MessageId",
                table: "SupportNotificationOutbox",
                column: "MessageId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SupportNotificationOutbox_State_Id",
                table: "SupportNotificationOutbox",
                columns: new[] { "State", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SupportNotificationDeliveries");

            migrationBuilder.DropTable(
                name: "SupportNotificationOutbox");
        }
    }
}
