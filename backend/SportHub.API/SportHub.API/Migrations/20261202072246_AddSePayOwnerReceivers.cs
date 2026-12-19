using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddSePayOwnerReceivers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccountName",
                table: "SePayAttempts",
                type: "varchar(150)",
                maxLength: 150,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Bank",
                table: "SePayAttempts",
                type: "varchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "MBBank");

            migrationBuilder.AddColumn<int>(
                name: "ReceiverAccountId",
                table: "SePayAttempts",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "SePayReceiverAccounts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    OwnerId = table.Column<int>(type: "int", nullable: false),
                    TestMode = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Bank = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    AccountNumber = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    AccountName = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    VerifiedByAdminId = table.Column<int>(type: "int", nullable: true),
                    VerifiedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    VerificationReference = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SePayReceiverAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SePayReceiverAccounts_Users_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "SePayReceiverRoutes",
                columns: table => new
                {
                    OwnerId = table.Column<int>(type: "int", nullable: false),
                    TestMode = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    AccountId = table.Column<int>(type: "int", nullable: false),
                    Bank = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                    AccountNumber = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SePayReceiverRoutes", x => new { x.OwnerId, x.TestMode });
                    table.ForeignKey(
                        name: "FK_SePayReceiverRoutes_SePayReceiverAccounts_AccountId",
                        column: x => x.AccountId,
                        principalTable: "SePayReceiverAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_SePayReceiverAccounts_OwnerId_TestMode_Status",
                table: "SePayReceiverAccounts",
                columns: new[] { "OwnerId", "TestMode", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_SePayReceiverRoutes_AccountId",
                table: "SePayReceiverRoutes",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_SePayReceiverRoutes_Bank_AccountNumber_TestMode",
                table: "SePayReceiverRoutes",
                columns: new[] { "Bank", "AccountNumber", "TestMode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "SePayReceiverRoutes");

            migrationBuilder.DropTable(
                name: "SePayReceiverAccounts");

            migrationBuilder.DropColumn(
                name: "AccountName",
                table: "SePayAttempts");

            migrationBuilder.DropColumn(
                name: "Bank",
                table: "SePayAttempts");

            migrationBuilder.DropColumn(
                name: "ReceiverAccountId",
                table: "SePayAttempts");
        }
    }
}
