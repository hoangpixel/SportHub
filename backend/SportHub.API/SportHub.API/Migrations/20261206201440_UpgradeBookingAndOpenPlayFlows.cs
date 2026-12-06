using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class UpgradeBookingAndOpenPlayFlows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_Users_UserId",
                table: "Bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_VoucherUsages_Users_UserId",
                table: "VoucherUsages");

            migrationBuilder.AlterColumn<int>(
                name: "UserId",
                table: "VoucherUsages",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "GuestPhone",
                table: "VoucherUsages",
                type: "varchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_VoucherUsages_VoucherId_GuestPhone",
                table: "VoucherUsages",
                columns: new[] { "VoucherId", "GuestPhone" });

            migrationBuilder.AlterColumn<int>(
                name: "UserId",
                table: "VoucherReservations",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "GuestPhone",
                table: "VoucherReservations",
                type: "varchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "UserId",
                table: "Bookings",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "CancelReasonText",
                table: "Bookings",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelledByRole",
                table: "Bookings",
                type: "varchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "CancelledByUserId",
                table: "Bookings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GuestName",
                table: "Bookings",
                type: "varchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GuestPhone",
                table: "Bookings",
                type: "varchar(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "InitialPlayersSnapshot",
                table: "Bookings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OpenPlayAutoCancelProcessedAt",
                table: "Bookings",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RefundAmount",
                table: "Bookings",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RefundDueAtUtc",
                table: "Bookings",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RefundMarkedByUserId",
                table: "Bookings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundNote",
                table: "Bookings",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RefundStatus",
                table: "Bookings",
                type: "varchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "NONE");

            migrationBuilder.AddColumn<DateTime>(
                name: "RefundedAtUtc",
                table: "Bookings",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "booking_audit_logs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: true),
                    ActorRole = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: true),
                    ReasonText = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    BeforeJson = table.Column<string>(type: "longtext", nullable: true),
                    AfterJson = table.Column<string>(type: "longtext", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_booking_audit_logs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_booking_audit_logs_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_booking_audit_logs_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "notification_outbox",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    Type = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    RecipientUserId = table.Column<int>(type: "int", nullable: false),
                    RecipientEmail = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false),
                    PayloadJson = table.Column<string>(type: "longtext", nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false, defaultValue: "PENDING"),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    LeaseExpiresAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    LastError = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_notification_outbox", x => x.Id);
                    table.CheckConstraint("CK_NotificationOutbox_Status", "`Status` IN ('PENDING','LEASED','SENT','FAILED','AMBIGUOUS')");
                    table.ForeignKey(
                        name: "FK_notification_outbox_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_notification_outbox_Users_RecipientUserId",
                        column: x => x.RecipientUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_VoucherReservations_VoucherId_GuestPhone_ExpiresAtUtc",
                table: "VoucherReservations",
                columns: new[] { "VoucherId", "GuestPhone", "ExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_UserProfiles_Phone",
                table: "UserProfiles",
                column: "Phone");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_booking_type_Status_BookingDate",
                table: "Bookings",
                columns: new[] { "booking_type", "Status", "BookingDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_BookingDate_Id",
                table: "Bookings",
                columns: new[] { "BookingDate", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_CancelledByUserId",
                table: "Bookings",
                column: "CancelledByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_ContactPhone",
                table: "Bookings",
                column: "ContactPhone");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_GuestPhone",
                table: "Bookings",
                column: "GuestPhone");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_RefundMarkedByUserId",
                table: "Bookings",
                column: "RefundMarkedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_Status_join_deadline",
                table: "Bookings",
                columns: new[] { "Status", "join_deadline" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bookings_CustomerIdentity",
                table: "Bookings",
                sql: "((`UserId` IS NOT NULL AND `GuestName` IS NULL) OR (`UserId` IS NULL AND `GuestName` IS NOT NULL AND `GuestPhone` IS NOT NULL AND `CreatedByUserId` IS NOT NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bookings_RefundStatus",
                table: "Bookings",
                sql: "`RefundStatus` IN ('NONE','REFUND_PENDING','REFUNDED','NOT_REQUIRED')");

            migrationBuilder.CreateIndex(
                name: "IX_BookingDetails_CourtId_Date",
                table: "BookingDetails",
                columns: new[] { "CourtId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_booking_audit_logs_ActorUserId",
                table: "booking_audit_logs",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_booking_audit_logs_BookingId_CreatedAtUtc",
                table: "booking_audit_logs",
                columns: new[] { "BookingId", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_notification_outbox_BookingId",
                table: "notification_outbox",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_notification_outbox_RecipientUserId",
                table: "notification_outbox",
                column: "RecipientUserId");

            migrationBuilder.CreateIndex(
                name: "IX_notification_outbox_Status_LeaseExpiresAtUtc",
                table: "notification_outbox",
                columns: new[] { "Status", "LeaseExpiresAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_notification_outbox_Status_NextAttemptAtUtc_Id",
                table: "notification_outbox",
                columns: new[] { "Status", "NextAttemptAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_notification_outbox_Type_BookingId_RecipientUserId",
                table: "notification_outbox",
                columns: new[] { "Type", "BookingId", "RecipientUserId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_Users_CancelledByUserId",
                table: "Bookings",
                column: "CancelledByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_Users_RefundMarkedByUserId",
                table: "Bookings",
                column: "RefundMarkedByUserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_Users_UserId",
                table: "Bookings",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_VoucherUsages_Users_UserId",
                table: "VoucherUsages",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql("""
                UPDATE `Bookings` b
                INNER JOIN `Payments` p ON p.`BookingId` = b.`Id`
                SET b.`RefundStatus` = 'REFUND_PENDING',
                    b.`RefundAmount` = COALESCE(b.`RefundAmount`, p.`Amount`)
                WHERE p.`ReconciliationReason` = 'OWNER_CANCELLED_REFUND_REQUIRED'
                  AND b.`RefundStatus` = 'NONE';
                """);

            migrationBuilder.Sql("""
                UPDATE `Bookings` b
                SET b.`InitialPlayersSnapshot` = COALESCE(b.`OpenPlayExistingGroupSize`, 1)
                WHERE b.`booking_type` = 'OPEN_PLAY'
                  AND b.`InitialPlayersSnapshot` IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_Users_CancelledByUserId",
                table: "Bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_Users_RefundMarkedByUserId",
                table: "Bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_Users_UserId",
                table: "Bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_VoucherUsages_Users_UserId",
                table: "VoucherUsages");

            migrationBuilder.DropTable(
                name: "booking_audit_logs");

            migrationBuilder.DropTable(
                name: "notification_outbox");

            migrationBuilder.DropIndex(
                name: "IX_VoucherUsages_VoucherId_GuestPhone",
                table: "VoucherUsages");

            migrationBuilder.DropIndex(
                name: "IX_VoucherReservations_VoucherId_GuestPhone_ExpiresAtUtc",
                table: "VoucherReservations");

            migrationBuilder.DropIndex(
                name: "IX_UserProfiles_Phone",
                table: "UserProfiles");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_booking_type_Status_BookingDate",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_BookingDate_Id",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_CancelledByUserId",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_ContactPhone",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_GuestPhone",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_RefundMarkedByUserId",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_Status_join_deadline",
                table: "Bookings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Bookings_CustomerIdentity",
                table: "Bookings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Bookings_RefundStatus",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_BookingDetails_CourtId_Date",
                table: "BookingDetails");

            migrationBuilder.DropColumn(
                name: "GuestPhone",
                table: "VoucherUsages");

            migrationBuilder.DropColumn(
                name: "GuestPhone",
                table: "VoucherReservations");

            migrationBuilder.DropColumn(
                name: "CancelReasonText",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CancelledByRole",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CancelledByUserId",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "GuestName",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "GuestPhone",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "InitialPlayersSnapshot",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OpenPlayAutoCancelProcessedAt",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "RefundAmount",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "RefundDueAtUtc",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "RefundMarkedByUserId",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "RefundNote",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "RefundStatus",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "RefundedAtUtc",
                table: "Bookings");

            migrationBuilder.AlterColumn<int>(
                name: "UserId",
                table: "VoucherUsages",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "UserId",
                table: "VoucherReservations",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "UserId",
                table: "Bookings",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_Users_UserId",
                table: "Bookings",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_VoucherUsages_Users_UserId",
                table: "VoucherUsages",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
