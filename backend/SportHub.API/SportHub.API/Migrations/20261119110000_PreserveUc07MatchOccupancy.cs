using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;

namespace SportHub.API.Migrations;

// Deliberately ordered before ManageSupplementalRankedSchema: its immutable
// admission requires the tournament tables to be absent. Preserve the independent
// UC07 occupancy records instead of dropping them or inventing tournament data.
[DbContext(typeof(AppDbContext))]
[Migration("20261119110000_PreserveUc07MatchOccupancy")]
public sealed class PreserveUc07MatchOccupancy : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE PROCEDURE sporthub_preserve_uc07()
            BEGIN
            IF
              EXISTS(SELECT 1 FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='matches')
              AND NOT EXISTS(SELECT 1 FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='matches' AND COLUMN_NAME='tournament_id') THEN
              ALTER TABLE matches DROP FOREIGN KEY fk_matches_court_id, RENAME TO booking_match_occupancy;
            END IF;
            END
            """);
        migrationBuilder.Sql("CALL sporthub_preserve_uc07();");
        migrationBuilder.Sql("DROP PROCEDURE sporthub_preserve_uc07;");
        // On an already-integrated develop database there is nothing to rename.
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS booking_match_occupancy (
              id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
              court_id INT NULL,
              scheduled_start_at DATETIME NULL,
              scheduled_end_at DATETIME NULL,
              status VARCHAR(30) NOT NULL DEFAULT 'SCHEDULED',
              KEY ix_matches_1 (court_id, scheduled_start_at, scheduled_end_at)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
            ALTER TABLE booking_match_occupancy ADD CONSTRAINT fk_booking_match_occupancy_court
              FOREIGN KEY (court_id) REFERENCES courts (id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Preserved match occupancy must not be discarded by an automatic rollback.");
}
