using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddSeasonEnrollmentsAndResultSequence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ResultSequence",
                table: "RankSeasons",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_UserSportRanks_Id_UserId_SportId",
                table: "UserSportRanks",
                columns: new[] { "Id", "UserId", "SportId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_RankSeasons_Id_SportId",
                table: "RankSeasons",
                columns: new[] { "Id", "SportId" });

            migrationBuilder.CreateTable(
                name: "UserSeasonEnrollments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    SeasonId = table.Column<int>(type: "int", nullable: false),
                    SportId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    UserSportRankId = table.Column<int>(type: "int", nullable: false),
                    ActivationVersion = table.Column<int>(type: "int", nullable: false),
                    InitialRating = table.Column<int>(type: "int", nullable: false),
                    InitialRankTier = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    BaselineRankedMatches = table.Column<int>(type: "int", nullable: false),
                    BaselineWins = table.Column<int>(type: "int", nullable: false),
                    BaselineLosses = table.Column<int>(type: "int", nullable: false),
                    BaselineDraws = table.Column<int>(type: "int", nullable: false),
                    EnrollmentSource = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    EnrolledAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserSeasonEnrollments", x => x.Id);
                    table.CheckConstraint("CK_Enrollments_Counters", "`BaselineRankedMatches` >= 0 AND `BaselineWins` >= 0 AND `BaselineLosses` >= 0 AND `BaselineDraws` >= 0 AND CAST(`BaselineRankedMatches` AS SIGNED) = CAST(`BaselineWins` AS SIGNED) + CAST(`BaselineLosses` AS SIGNED) + CAST(`BaselineDraws` AS SIGNED)");
                    table.CheckConstraint("CK_Enrollments_Source", "(BINARY `EnrollmentSource` IN ('FRESH_START','NEW_RANK') AND `BaselineRankedMatches`=0) OR (BINARY `EnrollmentSource`='LEGACY_CARRY_FORWARD' AND `BaselineRankedMatches`>0)");
                    table.CheckConstraint("CK_Enrollments_Tier", "BINARY `InitialRankTier` = CASE WHEN `InitialRating`<100 THEN 'IRON' WHEN `InitialRating`<200 THEN 'BRONZE' WHEN `InitialRating`<300 THEN 'SILVER' WHEN `InitialRating`<400 THEN 'GOLD' WHEN `InitialRating`<500 THEN 'PLATINUM' WHEN `InitialRating`<600 THEN 'EMERALD' WHEN `InitialRating`<700 THEN 'DIAMOND' WHEN `InitialRating`<800 THEN 'MASTER' WHEN `InitialRating`<900 THEN 'GRANDMASTER' ELSE 'CHALLENGER' END");
                    table.CheckConstraint("CK_Enrollments_Time", "`CreatedAt` = `EnrolledAt`");
                    table.CheckConstraint("CK_Enrollments_Version", "`ActivationVersion` > 0");
                    table.ForeignKey(
                        name: "FK_UserSeasonEnrollments_RankSeasons_SeasonId_SportId",
                        columns: x => new { x.SeasonId, x.SportId },
                        principalTable: "RankSeasons",
                        principalColumns: new[] { "Id", "SportId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserSeasonEnrollments_UserSportRanks_UserSportRankId_UserId_~",
                        columns: x => new { x.UserSportRankId, x.UserId, x.SportId },
                        principalTable: "UserSportRanks",
                        principalColumns: new[] { "Id", "UserId", "SportId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_UserSeasonEnrollments_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RankSeasons_ResultSequence",
                table: "RankSeasons",
                sql: "`ResultSequence` >= 0");

            migrationBuilder.CreateIndex(
                name: "IX_UserSeasonEnrollments_SeasonId_SportId",
                table: "UserSeasonEnrollments",
                columns: new[] { "SeasonId", "SportId" });

            migrationBuilder.CreateIndex(
                name: "IX_UserSeasonEnrollments_SeasonId_UserId",
                table: "UserSeasonEnrollments",
                columns: new[] { "SeasonId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserSeasonEnrollments_UserId",
                table: "UserSeasonEnrollments",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserSeasonEnrollments_UserSportRankId_UserId_SportId",
                table: "UserSeasonEnrollments",
                columns: new[] { "UserSportRankId", "UserId", "SportId" });

            migrationBuilder.Sql("""
                CREATE TRIGGER TR_UserSeasonEnrollments_Immutable BEFORE UPDATE ON UserSeasonEnrollments FOR EACH ROW
                BEGIN
                  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Season enrollment baseline is immutable';
                END
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_UserSeasonEnrollments_Insert BEFORE INSERT ON UserSeasonEnrollments FOR EACH ROW
                BEGIN
                  IF NOT EXISTS(SELECT 1 FROM RankSeasons s WHERE s.Id=NEW.SeasonId AND s.SportId=NEW.SportId
                    AND NEW.EnrolledAt>=s.StartAt AND NEW.EnrolledAt<s.EndAt
                    AND ((s.Status='UPCOMING' AND NEW.EnrollmentSource IN ('FRESH_START','LEGACY_CARRY_FORWARD') AND NEW.ActivationVersion=s.Version+1)
                      OR (s.Status='ACTIVE' AND NEW.EnrollmentSource='NEW_RANK' AND NEW.ActivationVersion=s.Version))) THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Enrollment requires activation or an ACTIVE new rank';
                  END IF;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "UserSeasonEnrollments");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_UserSportRanks_Id_UserId_SportId",
                table: "UserSportRanks");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_RankSeasons_Id_SportId",
                table: "RankSeasons");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RankSeasons_ResultSequence",
                table: "RankSeasons");

            migrationBuilder.DropColumn(
                name: "ResultSequence",
                table: "RankSeasons");
        }
    }
}
