using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddRecurringBookingAndGroupPayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "BookingId",
                table: "Payments",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<int>(
                name: "BookingGroupId",
                table: "Payments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RecurringDiscountOne",
                table: "courts",
                type: "int",
                nullable: false,
                defaultValue: 5);

            migrationBuilder.AddColumn<int>(
                name: "RecurringDiscountThree",
                table: "courts",
                type: "int",
                nullable: false,
                defaultValue: 15);

            migrationBuilder.AddColumn<int>(
                name: "RecurringDiscountTwo",
                table: "courts",
                type: "int",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<bool>(
                name: "RecurringEnabled",
                table: "courts",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "RecurringMinSessions",
                table: "courts",
                type: "int",
                nullable: false,
                defaultValue: 4);

            migrationBuilder.AddColumn<int>(
                name: "BookingGroupId",
                table: "Bookings",
                type: "int",
                nullable: true);








            migrationBuilder.CreateTable(
                name: "BookingGroups",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    CourtId = table.Column<int>(type: "int", nullable: false),
                    RequestId = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    RequestFingerprint = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    StartDate = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EndDate = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Months = table.Column<int>(type: "int", nullable: false),
                    Weekdays = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    FixedSlotIds = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Subtotal = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    DiscountPercent = table.Column<int>(type: "int", nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TotalAmount = table.Column<decimal>(type: "decimal(18,2)", nullable: false),
                    TotalMinutes = table.Column<int>(type: "int", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookingGroups", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BookingGroups_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BookingGroups_courts_CourtId",
                        column: x => x.CourtId,
                        principalTable: "courts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "RecurringBookingRequests",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    CourtId = table.Column<int>(type: "int", nullable: false),
                    BookingGroupId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    OfferVersion = table.Column<int>(type: "int", nullable: false),
                    Contact = table.Column<string>(type: "varchar(60)", maxLength: 60, nullable: false),
                    CustomerNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    OfferNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    RejectionReason = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    RequestedSelection = table.Column<string>(type: "longtext", nullable: false),
                    RequestedQuote = table.Column<string>(type: "longtext", nullable: false),
                    OfferedSelection = table.Column<string>(type: "longtext", nullable: true),
                    OfferedQuote = table.Column<string>(type: "longtext", nullable: true),
                    ExpiresAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecurringBookingRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecurringBookingRequests_BookingGroups_BookingGroupId",
                        column: x => x.BookingGroupId,
                        principalTable: "BookingGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RecurringBookingRequests_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RecurringBookingRequests_courts_CourtId",
                        column: x => x.CourtId,
                        principalTable: "courts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Payments_BookingGroupId",
                table: "Payments",
                column: "BookingGroupId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_BookingGroupId",
                table: "Bookings",
                column: "BookingGroupId");






            migrationBuilder.CreateIndex(
                name: "IX_BookingGroups_CourtId",
                table: "BookingGroups",
                column: "CourtId");

            migrationBuilder.CreateIndex(
                name: "IX_BookingGroups_Status_ExpiresAt",
                table: "BookingGroups",
                columns: new[] { "Status", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_BookingGroups_UserId_RequestId",
                table: "BookingGroups",
                columns: new[] { "UserId", "RequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecurringBookingRequests_BookingGroupId",
                table: "RecurringBookingRequests",
                column: "BookingGroupId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecurringBookingRequests_CourtId",
                table: "RecurringBookingRequests",
                column: "CourtId");

            migrationBuilder.CreateIndex(
                name: "IX_RecurringBookingRequests_UserId",
                table: "RecurringBookingRequests",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_BookingGroups_BookingGroupId",
                table: "Bookings",
                column: "BookingGroupId",
                principalTable: "BookingGroups",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_BookingGroups_BookingGroupId",
                table: "Payments",
                column: "BookingGroupId",
                principalTable: "BookingGroups",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_BookingGroups_BookingGroupId",
                table: "Bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_Payments_BookingGroups_BookingGroupId",
                table: "Payments");


            migrationBuilder.DropTable(
                name: "RecurringBookingRequests");

            migrationBuilder.DropTable(
                name: "BookingGroups");

            migrationBuilder.DropIndex(
                name: "IX_Payments_BookingGroupId",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_BookingGroupId",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "BookingGroupId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "RecurringDiscountOne",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "RecurringDiscountThree",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "RecurringDiscountTwo",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "RecurringEnabled",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "RecurringMinSessions",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "BookingGroupId",
                table: "Bookings");







            migrationBuilder.AlterColumn<int>(
                name: "BookingId",
                table: "Payments",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);
        }
    }
}
