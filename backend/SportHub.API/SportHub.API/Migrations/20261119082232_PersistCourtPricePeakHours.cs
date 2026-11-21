using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class PersistCourtPricePeakHours : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_peak",
                table: "court_prices",
                type: "tinyint(1)",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "peak_end_time",
                table: "court_prices",
                type: "time(6)",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "peak_start_time",
                table: "court_prices",
                type: "time(6)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "is_peak",
                table: "court_prices");

            migrationBuilder.DropColumn(
                name: "peak_end_time",
                table: "court_prices");

            migrationBuilder.DropColumn(
                name: "peak_start_time",
                table: "court_prices");
        }
    }
}
