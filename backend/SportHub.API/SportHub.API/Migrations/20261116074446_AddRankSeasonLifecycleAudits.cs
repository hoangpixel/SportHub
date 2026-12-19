using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddRankSeasonLifecycleAudits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RankSeasonLifecycleAudits",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    SeasonId = table.Column<int>(type: "int", nullable: false),
                    SportId = table.Column<int>(type: "int", nullable: false),
                    PreviousStatus = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: true),
                    NewStatus = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    PreviousVersion = table.Column<int>(type: "int", nullable: false),
                    NewVersion = table.Column<int>(type: "int", nullable: false),
                    Source = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    ActorUserId = table.Column<int>(type: "int", nullable: true),
                    OccurredAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RankSeasonLifecycleAudits", x => x.Id);
                    table.CheckConstraint("CK_LifecycleAudit_Source", "(BINARY `Source`='MANUAL' AND `ActorUserId` IS NOT NULL) OR (BINARY `Source`='SCHEDULER' AND `ActorUserId` IS NULL AND `PreviousStatus` IS NOT NULL)");
                    table.CheckConstraint("CK_LifecycleAudit_Transition", "(`PreviousStatus` IS NULL AND BINARY `NewStatus`='UPCOMING' AND `PreviousVersion`=0 AND `NewVersion`=1) OR (`PreviousStatus` IS NOT NULL AND `PreviousVersion`>0 AND `NewVersion`=CAST(`PreviousVersion` AS SIGNED)+1 AND ((BINARY `PreviousStatus`='UPCOMING' AND BINARY `NewStatus`='ACTIVE') OR (BINARY `PreviousStatus`='ACTIVE' AND BINARY `NewStatus`='CLOSING')))");
                    table.ForeignKey(
                        name: "FK_RankSeasonLifecycleAudits_RankSeasons_SeasonId_SportId",
                        columns: x => new { x.SeasonId, x.SportId },
                        principalTable: "RankSeasons",
                        principalColumns: new[] { "Id", "SportId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RankSeasonLifecycleAudits_Users_ActorUserId",
                        column: x => x.ActorUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasonLifecycleAudits_ActorUserId",
                table: "RankSeasonLifecycleAudits",
                column: "ActorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasonLifecycleAudits_SeasonId_NewStatus",
                table: "RankSeasonLifecycleAudits",
                columns: new[] { "SeasonId", "NewStatus" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RankSeasonLifecycleAudits_SeasonId_SportId",
                table: "RankSeasonLifecycleAudits",
                columns: new[] { "SeasonId", "SportId" });
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_LifecycleAudit_Immutable BEFORE UPDATE ON RankSeasonLifecycleAudits FOR EACH ROW
                BEGIN
                  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Lifecycle audit is append-only';
                END
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_LifecycleAudit_Insert BEFORE INSERT ON RankSeasonLifecycleAudits FOR EACH ROW
                BEGIN
                  IF NOT EXISTS(SELECT 1 FROM RankSeasons s WHERE s.Id=NEW.SeasonId AND s.SportId=NEW.SportId
                    AND s.Status=NEW.NewStatus AND s.Version=NEW.NewVersion AND (
                      (NEW.NewStatus='UPCOMING' AND s.CreatedAt=NEW.OccurredAt)
                      OR (NEW.NewStatus='ACTIVE' AND s.EnrollmentActivatedAt=NEW.OccurredAt AND s.UpdatedAt=NEW.OccurredAt)
                      OR (NEW.NewStatus='CLOSING' AND s.EnrollmentActivatedAt IS NOT NULL AND s.UpdatedAt=NEW.OccurredAt AND NEW.OccurredAt>=s.EndAt))) THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Lifecycle audit must match its committed transition parent';
                  END IF;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            throw new NotSupportedException("Lifecycle audit history cannot be discarded by an automatic downgrade; use a reviewed forward recovery plan.");
        }
    }
}
