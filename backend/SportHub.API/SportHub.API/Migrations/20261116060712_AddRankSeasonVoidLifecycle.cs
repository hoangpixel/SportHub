using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddRankSeasonVoidLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RankSeasons_Status",
                table: "RankSeasons");

            migrationBuilder.AddColumn<DateTime>(
                name: "VoidedAt",
                table: "RankSeasons",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RankSeasonVoidAudits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    SeasonId = table.Column<int>(type: "int", nullable: false),
                    SportId = table.Column<int>(type: "int", nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: false),
                    PreviousStatus = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    PreviousVersion = table.Column<int>(type: "int", nullable: false),
                    PolicyId = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    EmptyClassification = table.Column<string>(type: "varchar(1)", maxLength: 1, nullable: false),
                    Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    VoidedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    EvidenceFingerprint = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RankSeasonVoidAudits", x => x.Id);
                    table.CheckConstraint("CK_VoidAudit_Decision", "BINARY `PreviousStatus`='CLOSING' AND `PreviousVersion`>0 AND BINARY `PolicyId`='EMPTY_SEASON_VOID_V1' AND BINARY `EmptyClassification` IN ('A','B','C')");
                    table.CheckConstraint("CK_VoidAudit_Fingerprint", "CHAR_LENGTH(`EvidenceFingerprint`)=64 AND `EvidenceFingerprint` REGEXP '^[0-9A-Fa-f]{64}$'");
                    table.CheckConstraint("CK_VoidAudit_Reason", "CHAR_LENGTH(TRIM(`Reason`)) BETWEEN 1 AND 500");
                    table.CheckConstraint("CK_VoidAudit_Time", "`CreatedAt`=`VoidedAt`");
                    table.ForeignKey(
                        name: "FK_RankSeasonVoidAudits_RankSeasons_SeasonId_SportId",
                        columns: x => new { x.SeasonId, x.SportId },
                        principalTable: "RankSeasons",
                        principalColumns: new[] { "Id", "SportId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RankSeasonVoidAudits_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RankSeasons_Status",
                table: "RankSeasons",
                sql: "BINARY `Status` IN ('UPCOMING','ACTIVE','CLOSING','CLOSED','VOIDED')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RankSeasons_VoidedAt",
                table: "RankSeasons",
                sql: "(`Status` = 'VOIDED' AND `VoidedAt` IS NOT NULL AND `VoidedAt` >= `EndAt` AND `EnrollmentActivatedAt` IS NOT NULL) OR (`Status` <> 'VOIDED' AND `VoidedAt` IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasonVoidAudits_ActorUserId",
                table: "RankSeasonVoidAudits",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasonVoidAudits_SeasonId",
                table: "RankSeasonVoidAudits",
                column: "SeasonId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasonVoidAudits_SeasonId_SportId",
                table: "RankSeasonVoidAudits",
                columns: new[] { "SeasonId", "SportId" });
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_VoidAudit_Immutable BEFORE UPDATE ON RankSeasonVoidAudits FOR EACH ROW
                BEGIN
                  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='VOID decision is immutable';
                END
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_VoidAudit_Insert BEFORE INSERT ON RankSeasonVoidAudits FOR EACH ROW
                BEGIN
                  IF NOT EXISTS(SELECT 1 FROM RankSeasons s WHERE s.Id=NEW.SeasonId AND s.SportId=NEW.SportId
                    AND s.Status='CLOSING' AND s.Version=NEW.PreviousVersion AND s.EnrollmentActivatedAt IS NOT NULL
                    AND NEW.VoidedAt>=s.EndAt AND s.ResultSequence=0 AND s.ClosedAt IS NULL AND s.VoidedAt IS NULL)
                    OR EXISTS(SELECT 1 FROM UserSeasonRankResults r WHERE r.SeasonId=NEW.SeasonId)
                    OR EXISTS(SELECT 1 FROM matches m WHERE m.rank_season_id=NEW.SeasonId) THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='VOID audit requires an ended empty CLOSING parent';
                  END IF;
                END
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_RankSeasons_VoidDecision BEFORE UPDATE ON RankSeasons FOR EACH ROW
                BEGIN
                  IF OLD.Status='VOIDED' THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='VOIDED Season is terminal and immutable';
                  END IF;
                  IF NEW.Status='VOIDED' AND (OLD.Status<>'CLOSING' OR NEW.Version<>OLD.Version+1
                    OR NOT(OLD.Id <=> NEW.Id) OR NOT(OLD.SportId <=> NEW.SportId)
                    OR NOT(OLD.SeasonNumber <=> NEW.SeasonNumber) OR NOT(OLD.StartAt <=> NEW.StartAt) OR NOT(OLD.EndAt <=> NEW.EndAt)
                    OR NEW.ResultSequence<>0 OR NEW.ClosedAt IS NOT NULL
                    OR NOT EXISTS(SELECT 1 FROM RankSeasonVoidAudits a WHERE a.SeasonId=OLD.Id AND a.SportId=OLD.SportId
                      AND a.PreviousVersion=OLD.Version AND a.VoidedAt=NEW.VoidedAt AND a.PolicyId='EMPTY_SEASON_VOID_V1')) THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='VOID transition requires its matching immutable audit';
                  END IF;
                END
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_RankSeasons_NoInitialVoid BEFORE INSERT ON RankSeasons FOR EACH ROW
                BEGIN
                  IF NEW.Status='VOIDED' THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='VOID requires a CLOSING transition';
                  END IF;
                END
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_Snapshots_NoVoid BEFORE INSERT ON UserSeasonRankResults FOR EACH ROW
                BEGIN
                  IF EXISTS(SELECT 1 FROM RankSeasons s WHERE s.Id=NEW.SeasonId AND s.Status='VOIDED') THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='VOIDED Season has no achievement snapshots';
                  END IF;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("VOID audit history cannot be discarded by downgrade. Use a separately reviewed forward migration/recovery plan.");
        }
    }
}
