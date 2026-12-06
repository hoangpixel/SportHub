using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddMatchSportsmanship : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "match_sportsmanship",
                columns: table => new
                {
                    match_id = table.Column<int>(type: "int", nullable: false),
                    team1_penalty = table.Column<int>(type: "int", nullable: false),
                    team2_penalty = table.Column<int>(type: "int", nullable: false),
                    confirmed_at = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    confirmed_by = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_match_sportsmanship", x => x.match_id);
                    table.CheckConstraint("CK_match_sportsmanship_penalties", "`team1_penalty` >= 0 AND `team2_penalty` >= 0");
                    table.ForeignKey(
                        name: "FK_match_sportsmanship_Users_confirmed_by",
                        column: x => x.confirmed_by,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.Sql("""
                ALTER TABLE match_sportsmanship
                ADD CONSTRAINT FK_match_sportsmanship_matches_match_id
                FOREIGN KEY (match_id) REFERENCES matches (id) ON DELETE RESTRICT;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_match_sportsmanship_confirmed_by",
                table: "match_sportsmanship",
                column: "confirmed_by");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "match_sportsmanship");
        }
    }
}
