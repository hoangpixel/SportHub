using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddRankSeasonsAndSeasonResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RankSeasons",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    SportId = table.Column<int>(type: "int", nullable: false),
                    SeasonNumber = table.Column<int>(type: "int", nullable: false),
                    Name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    StartAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EndAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Status = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false, defaultValue: "UPCOMING"),
                    ResetRatio = table.Column<decimal>(type: "decimal(3,2)", precision: 3, scale: 2, nullable: false, defaultValue: 0.50m),
                    ClosedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    OccupiedSportId = table.Column<int>(type: "int", nullable: true, computedColumnSql: "CASE WHEN `Status` IN ('ACTIVE','CLOSING') THEN `SportId` ELSE NULL END", stored: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RankSeasons", x => x.Id);
                    table.CheckConstraint("CK_RankSeasons_ClosedAt", "(`Status` = 'CLOSED' AND `ClosedAt` IS NOT NULL) OR (`Status` <> 'CLOSED' AND `ClosedAt` IS NULL)");
                    table.CheckConstraint("CK_RankSeasons_Number", "`SeasonNumber` > 0");
                    table.CheckConstraint("CK_RankSeasons_Period", "`StartAt` < `EndAt`");
                    table.CheckConstraint("CK_RankSeasons_ResetRatio", "`ResetRatio` = 0.50");
                    table.CheckConstraint("CK_RankSeasons_Status", "BINARY `Status` IN ('UPCOMING','ACTIVE','CLOSING','CLOSED')");
                    table.ForeignKey(
                        name: "FK_RankSeasons_Sports_SportId",
                        column: x => x.SportId,
                        principalTable: "Sports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "UserSeasonRankResults",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    SeasonId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    FinalRating = table.Column<int>(type: "int", nullable: false),
                    FinalTier = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    FinalPosition = table.Column<int>(type: "int", nullable: false),
                    RankedMatches = table.Column<int>(type: "int", nullable: false),
                    Wins = table.Column<int>(type: "int", nullable: false),
                    Losses = table.Column<int>(type: "int", nullable: false),
                    Draws = table.Column<int>(type: "int", nullable: false),
                    NextSeasonInitialRating = table.Column<int>(type: "int", nullable: false),
                    ArchivedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserSeasonRankResults", x => x.Id);
                    table.CheckConstraint("CK_UserSeasonRankResults_Counters", "`RankedMatches` >= 0 AND `Wins` >= 0 AND `Losses` >= 0 AND `Draws` >= 0");
                    table.CheckConstraint("CK_UserSeasonRankResults_Position", "`FinalPosition` > 0");
                    table.CheckConstraint("CK_UserSeasonRankResults_Reset", "`NextSeasonInitialRating` = FLOOR(`FinalRating` * 0.50)");
                    table.CheckConstraint("CK_UserSeasonRankResults_Tier", "BINARY `FinalTier` IN ('IRON','BRONZE','SILVER','GOLD','PLATINUM','EMERALD','DIAMOND','MASTER','GRANDMASTER','CHALLENGER')");
                    table.ForeignKey(
                        name: "FK_UserSeasonRankResults_RankSeasons_SeasonId",
                        column: x => x.SeasonId,
                        principalTable: "RankSeasons",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserSeasonRankResults_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasons_OccupiedSportId",
                table: "RankSeasons",
                column: "OccupiedSportId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasons_SportId_SeasonNumber",
                table: "RankSeasons",
                columns: new[] { "SportId", "SeasonNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasons_SportId_StartAt_EndAt",
                table: "RankSeasons",
                columns: new[] { "SportId", "StartAt", "EndAt" });

            migrationBuilder.CreateIndex(
                name: "IX_UserSeasonRankResults_SeasonId_FinalPosition",
                table: "UserSeasonRankResults",
                columns: new[] { "SeasonId", "FinalPosition" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserSeasonRankResults_SeasonId_UserId",
                table: "UserSeasonRankResults",
                columns: new[] { "SeasonId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserSeasonRankResults_UserId",
                table: "UserSeasonRankResults",
                column: "UserId");

            // Prevent an upsert/repeated finalize from replacing the original snapshot.
            migrationBuilder.Sql("""
                CREATE TRIGGER `TR_UserSeasonRankResults_Immutable`
                BEFORE UPDATE ON `UserSeasonRankResults`
                FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Season snapshots are immutable';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS `TR_UserSeasonRankResults_Immutable`;");
            migrationBuilder.DropTable(
                name: "UserSeasonRankResults");

            migrationBuilder.DropTable(
                name: "RankSeasons");

        }
    }
}
