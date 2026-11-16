using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddSeasonEnrollmentActivationProof : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EnrollmentActivatedAt",
                table: "RankSeasons",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_RankSeasons_EnrollmentActivation",
                table: "RankSeasons",
                sql: "`EnrollmentActivatedAt` IS NULL OR (`EnrollmentActivatedAt` >= `StartAt` AND `EnrollmentActivatedAt` < `EndAt` AND `Status` <> 'UPCOMING')");
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_RankSeasons_EnrollmentActivation BEFORE UPDATE ON RankSeasons FOR EACH ROW
                BEGIN
                  IF NOT(OLD.EnrollmentActivatedAt <=> NEW.EnrollmentActivatedAt) AND NOT(
                    OLD.Status='UPCOMING' AND NEW.Status='ACTIVE' AND OLD.EnrollmentActivatedAt IS NULL
                    AND NEW.EnrollmentActivatedAt IS NOT NULL AND NEW.Version=OLD.Version+1) THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Enrollment activation proof is immutable outside activation';
                  END IF;
                END
                """);
            migrationBuilder.Sql("""
                CREATE TRIGGER TR_UserSeasonEnrollments_ActivationProof BEFORE INSERT ON UserSeasonEnrollments FOR EACH ROW
                BEGIN
                  IF NEW.EnrollmentSource='NEW_RANK' AND NOT EXISTS(SELECT 1 FROM RankSeasons s WHERE s.Id=NEW.SeasonId
                    AND s.EnrollmentActivatedAt IS NOT NULL AND NEW.EnrolledAt>=s.EnrollmentActivatedAt) THEN
                    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='ACTIVE Season bootstrap has not completed';
                  END IF;
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS TR_UserSeasonEnrollments_ActivationProof");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS TR_RankSeasons_EnrollmentActivation");
            migrationBuilder.DropCheckConstraint(
                name: "CK_RankSeasons_EnrollmentActivation",
                table: "RankSeasons");

            migrationBuilder.DropColumn(
                name: "EnrollmentActivatedAt",
                table: "RankSeasons");
        }
    }
}
