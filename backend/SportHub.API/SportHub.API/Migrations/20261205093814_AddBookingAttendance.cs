using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddBookingAttendance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "booking_attendance",
                columns: table => new
                {
                    booking_detail_id = table.Column<int>(type: "int", nullable: false),
                    checked_in_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    checked_in_by = table.Column<int>(type: "int", nullable: true),
                    checked_out_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    checked_out_by = table.Column<int>(type: "int", nullable: true),
                    no_show_at = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    no_show_by = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_booking_attendance", x => x.booking_detail_id);
                    table.ForeignKey(
                        name: "FK_booking_attendance_BookingDetails_booking_detail_id",
                        column: x => x.booking_detail_id,
                        principalTable: "BookingDetails",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_booking_attendance_Users_checked_in_by",
                        column: x => x.checked_in_by,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_booking_attendance_Users_checked_out_by",
                        column: x => x.checked_out_by,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_booking_attendance_Users_no_show_by",
                        column: x => x.no_show_by,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_booking_attendance_checked_in_by",
                table: "booking_attendance",
                column: "checked_in_by");

            migrationBuilder.CreateIndex(
                name: "IX_booking_attendance_checked_out_by",
                table: "booking_attendance",
                column: "checked_out_by");

            migrationBuilder.CreateIndex(
                name: "IX_booking_attendance_no_show_by",
                table: "booking_attendance",
                column: "no_show_by");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "booking_attendance");
        }
    }
}
