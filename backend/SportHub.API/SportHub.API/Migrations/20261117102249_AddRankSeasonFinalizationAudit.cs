using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddRankSeasonFinalizationAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RankSeasonFinalizationAudits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    SeasonId = table.Column<int>(type: "int", nullable: false),
                    SportId = table.Column<int>(type: "int", nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: false),
                    PreviousVersion = table.Column<int>(type: "int", nullable: false),
                    NewVersion = table.Column<int>(type: "int", nullable: false),
                    PolicyId = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Outcome = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    EvidenceFingerprint = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    SnapshotFingerprint = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    SnapshotCount = table.Column<int>(type: "int", nullable: false),
                    FinalizedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RankSeasonFinalizationAudits", x => x.Id);
                    table.CheckConstraint("CK_FinalizeAudit_Decision", "BINARY `PolicyId`='RANK_SEASON_FINALIZATION_V1' AND BINARY `Outcome`='FINALIZED' AND `PreviousVersion`>0 AND `NewVersion`=CAST(`PreviousVersion` AS SIGNED)+1 AND `SnapshotCount`>0");
                    table.CheckConstraint("CK_FinalizeAudit_Fingerprints", "REGEXP_LIKE(`EvidenceFingerprint`,'^[0-9A-F]{64}$','c') AND REGEXP_LIKE(`SnapshotFingerprint`,'^[0-9A-F]{64}$','c')");
                    table.ForeignKey(
                        name: "FK_RankSeasonFinalizationAudits_RankSeasons_SeasonId_SportId",
                        columns: x => new { x.SeasonId, x.SportId },
                        principalTable: "RankSeasons",
                        principalColumns: new[] { "Id", "SportId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RankSeasonFinalizationAudits_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasonFinalizationAudits_ActorUserId",
                table: "RankSeasonFinalizationAudits",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasonFinalizationAudits_SeasonId",
                table: "RankSeasonFinalizationAudits",
                column: "SeasonId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasonFinalizationAudits_SeasonId_SportId",
                table: "RankSeasonFinalizationAudits",
                columns: new[] { "SeasonId", "SportId" });
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_FinalizeAudit_Immutable BEFORE UPDATE ON RankSeasonFinalizationAudits FOR EACH ROW
                BEGIN
                  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Finalization decisions are append-only';
                END
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_FinalizeAudit_Insert BEFORE INSERT ON RankSeasonFinalizationAudits FOR EACH ROW
                BEGIN
                  IF NOT EXISTS(SELECT 1 FROM RankSeasons s WHERE s.Id=NEW.SeasonId AND s.SportId=NEW.SportId
                      AND BINARY s.Status='CLOSED' AND s.Version=NEW.NewVersion AND s.ClosedAt=NEW.FinalizedAt)
                    OR (SELECT COUNT(*) FROM UserSeasonRankResults r WHERE r.SeasonId=NEW.SeasonId)<>NEW.SnapshotCount
                    OR EXISTS(SELECT 1 FROM UserSeasonRankResults s
                        LEFT JOIN UserSportRanks r ON r.UserId=s.UserId AND r.SportId=NEW.SportId
                        LEFT JOIN UserSeasonEnrollments e ON e.UserId=s.UserId AND e.SeasonId=NEW.SeasonId
                        WHERE s.SeasonId=NEW.SeasonId AND (r.Id IS NULL OR e.Id IS NULL OR s.ArchivedAt<>NEW.FinalizedAt
                          OR r.RatingPoints<>s.NextSeasonInitialRating
                          OR CAST(r.RankedMatches AS SIGNED)<>CAST(e.BaselineRankedMatches AS SIGNED)+s.RankedMatches
                          OR CAST(r.Wins AS SIGNED)<>CAST(e.BaselineWins AS SIGNED)+s.Wins
                          OR CAST(r.Losses AS SIGNED)<>CAST(e.BaselineLosses AS SIGNED)+s.Losses
                          OR CAST(r.Draws AS SIGNED)<>CAST(e.BaselineDraws AS SIGNED)+s.Draws)) THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Finalization audit must match committed unit-of-work state';
                  END IF;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Durable finalization audit requires reviewed forward recovery; schema downgrade is not supported.");
        }
    }
}
