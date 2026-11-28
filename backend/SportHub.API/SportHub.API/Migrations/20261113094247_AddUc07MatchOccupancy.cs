using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddUc07MatchOccupancy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE matches (
                    id INT NOT NULL AUTO_INCREMENT,
                    court_id INT NULL,
                    scheduled_start_at DATETIME NULL,
                    scheduled_end_at DATETIME NULL,
                    status VARCHAR(30) NOT NULL DEFAULT 'SCHEDULED',
                    PRIMARY KEY (id),
                    KEY ix_matches_1 (court_id, scheduled_start_at, scheduled_end_at),
                    CONSTRAINT fk_matches_court_id FOREIGN KEY (court_id) REFERENCES courts (id)
                ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "matches");
        }
    }
}
