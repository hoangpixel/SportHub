using System;
using Microsoft.EntityFrameworkCore.Migrations;
using MySql.EntityFrameworkCore.Metadata;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddTournamentRegistration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.CreateTable(
                name: "tournaments",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    sport_id = table.Column<int>(type: "int", nullable: false),
                    venue_id = table.Column<int>(type: "int", nullable: true),
                    created_by = table.Column<int>(type: "int", nullable: false),
                    name = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    start_date = table.Column<DateTime>(type: "date", nullable: false),
                    end_date = table.Column<DateTime>(type: "date", nullable: false),
                    registration_start = table.Column<DateTime>(type: "date", nullable: true),
                    registration_end = table.Column<DateTime>(type: "date", nullable: true),
                    max_teams = table.Column<int>(type: "int", nullable: false),
                    entry_fee = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    bracket_type = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    auto_generate_bracket = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    match_duration_minutes = table.Column<int>(type: "int", nullable: true),
                    break_duration_minutes = table.Column<int>(type: "int", nullable: false),
                    is_ranked = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    min_rating_points = table.Column<int>(type: "int", nullable: true),
                    max_rating_points = table.Column<int>(type: "int", nullable: true),
                    rank_eligibility_rule = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    status = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    created_at = table.Column<DateTime>(type: "datetime", nullable: false),
                    updated_at = table.Column<DateTime>(type: "datetime", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tournaments", x => x.id);
                    table.ForeignKey(
                        name: "FK_tournaments_Sports_sport_id",
                        column: x => x.sport_id,
                        principalTable: "Sports",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tournaments_Users_created_by",
                        column: x => x.created_by,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tournaments_venues_venue_id",
                        column: x => x.venue_id,
                        principalTable: "venues",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "tournament_teams",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySQL:ValueGenerationStrategy", MySQLValueGenerationStrategy.IdentityColumn),
                    tournament_id = table.Column<int>(type: "int", nullable: false),
                    team_id = table.Column<int>(type: "int", nullable: false),
                    registration_status = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    seed_number = table.Column<int>(type: "int", nullable: true),
                    registered_at = table.Column<DateTime>(type: "datetime", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tournament_teams", x => x.id);
                    table.ForeignKey(
                        name: "FK_tournament_teams_Teams_team_id",
                        column: x => x.team_id,
                        principalTable: "Teams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tournament_teams_tournaments_tournament_id",
                        column: x => x.tournament_id,
                        principalTable: "tournaments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_tournament_teams_team_id",
                table: "tournament_teams",
                column: "team_id");

            migrationBuilder.CreateIndex(
                name: "IX_tournament_teams_tournament_id_team_id",
                table: "tournament_teams",
                columns: new[] { "tournament_id", "team_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tournaments_created_by",
                table: "tournaments",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "IX_tournaments_sport_id",
                table: "tournaments",
                column: "sport_id");

            migrationBuilder.CreateIndex(
                name: "IX_tournaments_status",
                table: "tournaments",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "IX_tournaments_venue_id",
                table: "tournaments",
                column: "venue_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tournament_teams");

            migrationBuilder.DropTable(
                name: "tournaments");

        }
    }
}
