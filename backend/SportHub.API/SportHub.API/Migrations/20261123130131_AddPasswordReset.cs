using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddPasswordReset : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // MySql.EntityFrameworkCore ignores column Collation metadata in generated DDL.
            // Explicit SQL types ensure binary collation at CREATE, before keys/check constraints.
            migrationBuilder.CreateTable(
                name: "PasswordResetChallenges",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    Nonce = table.Column<string>(type: "varchar(36) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 36, nullable: false, collation: "utf8mb4_bin"),
                    EmailMac = table.Column<string>(type: "varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 64, nullable: false, collation: "utf8mb4_bin"),
                    CredentialVersion = table.Column<string>(type: "varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 128, nullable: false, collation: "utf8mb4_bin"),
                    OtpMac = table.Column<string>(type: "varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 64, nullable: true, collation: "utf8mb4_bin"),
                    GrantHash = table.Column<string>(type: "varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 64, nullable: true, collation: "utf8mb4_bin"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    GrantExpiresAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ConsumedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    RevokedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<string>(type: "varchar(12) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 12, nullable: false, collation: "utf8mb4_bin")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PasswordResetChallenges", x => x.Id);
                    table.CheckConstraint("CK_PasswordResetChallenges_Values", "`Attempts` BETWEEN 0 AND 5 AND `ExpiresAt` > `CreatedAt` AND `State` IN ('PENDING','SENT','VERIFIED','CONSUMED','REVOKED') AND (`State` NOT IN ('PENDING','SENT') OR (`OtpMac` IS NOT NULL AND `GrantHash` IS NULL)) AND (`State` <> 'VERIFIED' OR (`OtpMac` IS NULL AND `GrantHash` IS NOT NULL AND `GrantExpiresAt` IS NOT NULL)) AND (`State` NOT IN ('CONSUMED','REVOKED') OR (`OtpMac` IS NULL AND `GrantHash` IS NULL))");
                    table.ForeignKey(
                        name: "FK_PasswordResetChallenges_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PasswordResetRateBuckets",
                columns: table => new
                {
                    BucketKey = table.Column<string>(type: "varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin", maxLength: 64, nullable: false, collation: "utf8mb4_bin"),
                    WindowStart = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    NextRequestAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    RequestCount = table.Column<int>(type: "int", nullable: false),
                    VerifyCount = table.Column<int>(type: "int", nullable: false),
                    ResetCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PasswordResetRateBuckets", x => x.BucketKey);
                    table.CheckConstraint("CK_PasswordResetRateBuckets_Values", "`RequestCount` >= 0 AND `VerifyCount` >= 0 AND `ResetCount` >= 0");
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_PasswordResetChallenges_ExpiresAt",
                table: "PasswordResetChallenges",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_PasswordResetChallenges_UserId",
                table: "PasswordResetChallenges",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PasswordResetRateBuckets_WindowStart",
                table: "PasswordResetRateBuckets",
                column: "WindowStart");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PasswordResetChallenges");

            migrationBuilder.DropTable(
                name: "PasswordResetRateBuckets");
        }
    }
}
