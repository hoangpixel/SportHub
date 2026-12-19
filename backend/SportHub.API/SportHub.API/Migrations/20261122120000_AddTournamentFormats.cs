using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;

namespace SportHub.API.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261122120000_AddTournamentFormats")]
public sealed class AddTournamentFormats : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE tournaments ADD COLUMN format_options JSON NULL");
        migrationBuilder.Sql("ALTER TABLE tournament_rounds ADD COLUMN group_name varchar(20) NULL");
        migrationBuilder.Sql("""
            ALTER TABLE matches ADD COLUMN competitive_score JSON NULL,
                ADD COLUMN loser_next_match_id int NULL,
                ADD COLUMN loser_next_match_slot varchar(20) NULL,
                ADD COLUMN is_third_place boolean NOT NULL DEFAULT false,
                ADD CONSTRAINT fk_matches_loser_target FOREIGN KEY (loser_next_match_id) REFERENCES matches(id)
            """);
        migrationBuilder.Sql("ALTER TABLE tournament_teams ADD COLUMN draw_lot int NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new NotSupportedException("Downgrading would discard tournament format and result data.");
    }
}
