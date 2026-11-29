using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;

#nullable disable

namespace SportHub.API.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261130010000_AddBookingContactPhone")]
public sealed class AddBookingContactPhone : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AddColumn<string>(
        name: "ContactPhone", table: "Bookings", type: "varchar(20)", maxLength: 20, nullable: true);
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropColumn(name: "ContactPhone", table: "Bookings");
}
