using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class CompleteBankHubOwnerOnboarding : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccountXid",
                table: "BankHubEvents",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OwnerId",
                table: "BankHubEvents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewNote",
                table: "BankHubEvents",
                type: "varchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReviewedAtUtc",
                table: "BankHubEvents",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReviewedByAdminId",
                table: "BankHubEvents",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransactionId",
                table: "BankHubEvents",
                type: "varchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "OwnerId",
                table: "BankHubConnections",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int")
                .OldAnnotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn);

            migrationBuilder.AddColumn<string>(
                name: "AccountHolderName",
                table: "BankHubConnections",
                type: "varchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpectedHolderName",
                table: "BankHubConnections",
                type: "varchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HostedLinkUrl",
                table: "BankHubConnections",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LinkExpiresAtUtc",
                table: "BankHubConnections",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LinkPurpose",
                table: "BankHubConnections",
                type: "varchar(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewReason",
                table: "BankHubConnections",
                type: "varchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "BankHubConnections",
                type: "varchar(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "Suspended",
                table: "BankHubConnections",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SuspensionReason",
                table: "BankHubConnections",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "VerifiedAtUtc",
                table: "BankHubConnections",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AccountHolderName",
                table: "BankHubAttempts",
                type: "varchar(150)",
                maxLength: 150,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CompanyXid",
                table: "BankHubAttempts",
                type: "varchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BankHubEvents_OwnerId_ReceivedAtUtc",
                table: "BankHubEvents",
                columns: new[] { "OwnerId", "ReceivedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_BankHubConnections_BankBin_AccountNumber",
                table: "BankHubConnections",
                columns: new[] { "BankBin", "AccountNumber" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_BankHubConnections_Users_OwnerId",
                table: "BankHubConnections",
                column: "OwnerId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
            // Preserve historic receiver snapshots and audit ownership. Old connections have
            // no provider holder identity evidence yet: require a new verified linking session.
            migrationBuilder.Sql("UPDATE BankHubAttempts a JOIN BankHubConnections c ON c.OwnerId=a.OwnerId SET a.CompanyXid=c.CompanyXid WHERE a.CompanyXid IS NULL");
            migrationBuilder.Sql("UPDATE BankHubEvents e JOIN BankHubAttempts a ON a.PaymentId=e.PaymentId SET e.OwnerId=a.OwnerId, e.AccountXid=a.AccountXid WHERE e.OwnerId IS NULL");
            migrationBuilder.Sql("UPDATE BankHubConnections SET State=CASE WHEN Verified=1 THEN 'REVIEW_REQUIRED' ELSE 'NOT_LINKED' END, ReviewReason=CASE WHEN Verified=1 THEN 'LEGACY_IDENTITY_REVERIFICATION_REQUIRED' ELSE NULL END, Verified=0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_BankHubConnections_Users_OwnerId",
                table: "BankHubConnections");

            migrationBuilder.DropIndex(
                name: "IX_BankHubEvents_OwnerId_ReceivedAtUtc",
                table: "BankHubEvents");

            migrationBuilder.DropIndex(
                name: "IX_BankHubConnections_BankBin_AccountNumber",
                table: "BankHubConnections");

            migrationBuilder.DropColumn(
                name: "AccountXid",
                table: "BankHubEvents");

            migrationBuilder.DropColumn(
                name: "OwnerId",
                table: "BankHubEvents");

            migrationBuilder.DropColumn(
                name: "ReviewNote",
                table: "BankHubEvents");

            migrationBuilder.DropColumn(
                name: "ReviewedAtUtc",
                table: "BankHubEvents");

            migrationBuilder.DropColumn(
                name: "ReviewedByAdminId",
                table: "BankHubEvents");

            migrationBuilder.DropColumn(
                name: "TransactionId",
                table: "BankHubEvents");

            migrationBuilder.DropColumn(
                name: "AccountHolderName",
                table: "BankHubConnections");

            migrationBuilder.DropColumn(
                name: "ExpectedHolderName",
                table: "BankHubConnections");

            migrationBuilder.DropColumn(
                name: "HostedLinkUrl",
                table: "BankHubConnections");

            migrationBuilder.DropColumn(
                name: "LinkExpiresAtUtc",
                table: "BankHubConnections");

            migrationBuilder.DropColumn(
                name: "LinkPurpose",
                table: "BankHubConnections");

            migrationBuilder.DropColumn(
                name: "ReviewReason",
                table: "BankHubConnections");

            migrationBuilder.DropColumn(
                name: "State",
                table: "BankHubConnections");

            migrationBuilder.DropColumn(
                name: "Suspended",
                table: "BankHubConnections");

            migrationBuilder.DropColumn(
                name: "SuspensionReason",
                table: "BankHubConnections");

            migrationBuilder.DropColumn(
                name: "VerifiedAtUtc",
                table: "BankHubConnections");

            migrationBuilder.DropColumn(
                name: "AccountHolderName",
                table: "BankHubAttempts");

            migrationBuilder.DropColumn(
                name: "CompanyXid",
                table: "BankHubAttempts");

            migrationBuilder.AlterColumn<int>(
                name: "OwnerId",
                table: "BankHubConnections",
                type: "int",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "int")
                .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn);
        }
    }
}
