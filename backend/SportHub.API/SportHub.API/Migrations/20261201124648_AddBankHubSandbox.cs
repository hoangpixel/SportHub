using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddBankHubSandbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BankHubAttempts",
                columns: table => new
                {
                    PaymentId = table.Column<int>(type: "int", nullable: false),
                    OwnerId = table.Column<int>(type: "int", nullable: false),
                    AccountXid = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    AccountNumber = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    BankBin = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: false),
                    Code = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankHubAttempts", x => x.PaymentId);
                    table.ForeignKey(
                        name: "FK_BankHubAttempts_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "BankHubConnections",
                columns: table => new
                {
                    OwnerId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    CompanyXid = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    LinkTokenXid = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true),
                    AccountXid = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true),
                    AccountNumber = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: true),
                    BankBin = table.Column<string>(type: "varchar(10)", maxLength: 10, nullable: true),
                    Verified = table.Column<bool>(type: "tinyint(1)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankHubConnections", x => x.OwnerId);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "BankHubEvents",
                columns: table => new
                {
                    Key = table.Column<string>(type: "varchar(160)", maxLength: 160, nullable: false),
                    PaymentId = table.Column<int>(type: "int", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Outcome = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ReceivedAtUtc = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BankHubEvents", x => x.Key);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_BankHubAttempts_Code",
                table: "BankHubAttempts",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankHubConnections_AccountXid",
                table: "BankHubConnections",
                column: "AccountXid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankHubConnections_CompanyXid",
                table: "BankHubConnections",
                column: "CompanyXid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankHubConnections_LinkTokenXid",
                table: "BankHubConnections",
                column: "LinkTokenXid",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BankHubAttempts");

            migrationBuilder.DropTable(
                name: "BankHubConnections");

            migrationBuilder.DropTable(
                name: "BankHubEvents");
        }
    }
}
