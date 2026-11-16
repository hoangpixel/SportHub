using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AddPendingBookingLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "InvalidationReason",
                table: "Payments",
                type: "varchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PriceRevision",
                table: "Payments",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "Bookings",
                type: "varchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAtUtc",
                table: "Bookings",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                table: "Bookings",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeadlineSource",
                table: "Bookings",
                type: "varchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "HoldExpiresAtUtc",
                table: "Bookings",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PriceRevision",
                table: "Bookings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "RequestTotalAmount",
                table: "Bookings",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestVoucherCode",
                table: "Bookings",
                type: "varchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE Bookings SET RequestVoucherCode = VoucherCode, RequestTotalAmount = TotalAmount;
                UPDATE Bookings b
                JOIN (
                    SELECT d.BookingId, MIN(DATE_SUB(TIMESTAMP(d.Date, s.start_time), INTERVAL 7 HOUR)) AS FirstStartUtc
                    FROM BookingDetails d JOIN time_slots s ON s.id = d.TimeSlotId
                    GROUP BY d.BookingId
                ) slots ON slots.BookingId = b.Id
                SET b.HoldExpiresAtUtc = LEAST(DATE_ADD(UTC_TIMESTAMP(6), INTERVAL 15 MINUTE), slots.FirstStartUtc),
                    b.DeadlineSource = 'LEGACY_TRANSITION'
                WHERE b.Status = 0 AND b.HoldExpiresAtUtc IS NULL
                  AND NOT EXISTS (SELECT 1 FROM Payments p WHERE p.BookingId = b.Id AND p.Status = 1);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_Status_HoldExpiresAtUtc",
                table: "Bookings",
                columns: new[] { "Status", "HoldExpiresAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Bookings_Status_HoldExpiresAtUtc",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "InvalidationReason",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "PriceRevision",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CancelledAtUtc",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "DeadlineSource",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "HoldExpiresAtUtc",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "PriceRevision",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "RequestTotalAmount",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "RequestVoucherCode",
                table: "Bookings");
        }
    }
}
