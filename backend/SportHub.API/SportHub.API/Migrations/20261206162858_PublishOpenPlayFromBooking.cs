using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class PublishOpenPlayFromBooking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "OpenPlayCloseBeforeMinutes",
                table: "courts",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "OpenPlayEnabled",
                table: "courts",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "OpenPlayMaxCapacity",
                table: "courts",
                type: "int",
                nullable: false,
                defaultValue: 100);

            migrationBuilder.AddColumn<DateTime>(
                name: "OpenPlayClosedAt",
                table: "Bookings",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OpenPlayClosedByUserId",
                table: "Bookings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OpenPlayClosedReason",
                table: "Bookings",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OpenPlayDescription",
                table: "Bookings",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OpenPlayExistingGroupSize",
                table: "Bookings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "OpenPlayFeePerPersonVnd",
                table: "Bookings",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "OpenPlayGroupLeaderId",
                table: "booking_participants",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RemovalReason",
                table: "booking_participants",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RemovedByUserId",
                table: "booking_participants",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "OpenPlayCloseBeforeMinutes",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "OpenPlayEnabled",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "OpenPlayMaxCapacity",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "OpenPlayClosedAt",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OpenPlayClosedByUserId",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OpenPlayClosedReason",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OpenPlayDescription",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OpenPlayExistingGroupSize",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OpenPlayFeePerPersonVnd",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "OpenPlayGroupLeaderId",
                table: "booking_participants");

            migrationBuilder.DropColumn(
                name: "RemovalReason",
                table: "booking_participants");

            migrationBuilder.DropColumn(
                name: "RemovedByUserId",
                table: "booking_participants");
        }
    }
}
