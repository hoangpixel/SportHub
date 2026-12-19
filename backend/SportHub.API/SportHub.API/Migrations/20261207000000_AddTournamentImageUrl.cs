using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;

namespace SportHub.API.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261207000000_AddTournamentImageUrl")]
public sealed class AddTournamentImageUrl : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(
            name: "image_url", table: "tournaments", type: "varchar(2048)", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "image_url", table: "tournaments");
}
