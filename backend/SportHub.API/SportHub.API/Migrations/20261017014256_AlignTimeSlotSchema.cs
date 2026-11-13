using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations
{
    /// <inheritdoc />
    public partial class AlignTimeSlotSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_court_prices_courts_CourtId",
                table: "court_prices");

            migrationBuilder.DropForeignKey(
                name: "FK_court_prices_time_slots_TimeSlotId",
                table: "court_prices");

            migrationBuilder.DropForeignKey(
                name: "FK_court_schedules_courts_CourtId",
                table: "court_schedules");

            migrationBuilder.DropForeignKey(
                name: "FK_courts_venues_VenueId",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "venues");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "time_slots");

            migrationBuilder.DropColumn(
                name: "IsActive",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "IsClosed",
                table: "court_schedules");

            migrationBuilder.RenameColumn(
                name: "Name",
                table: "venues",
                newName: "name");

            migrationBuilder.RenameColumn(
                name: "District",
                table: "venues",
                newName: "district");

            migrationBuilder.RenameColumn(
                name: "Description",
                table: "venues",
                newName: "description");

            migrationBuilder.RenameColumn(
                name: "City",
                table: "venues",
                newName: "city");

            migrationBuilder.RenameColumn(
                name: "Address",
                table: "venues",
                newName: "address");

            migrationBuilder.RenameColumn(
                name: "Id",
                table: "venues",
                newName: "id");

            migrationBuilder.RenameColumn(
                name: "UpdatedAt",
                table: "venues",
                newName: "updated_at");

            migrationBuilder.RenameColumn(
                name: "PhoneNumber",
                table: "venues",
                newName: "phone");

            migrationBuilder.RenameColumn(
                name: "OwnerId",
                table: "venues",
                newName: "owner_id");

            migrationBuilder.RenameColumn(
                name: "ImageUrl",
                table: "venues",
                newName: "image_url");

            migrationBuilder.RenameColumn(
                name: "CreatedAt",
                table: "venues",
                newName: "created_at");

            migrationBuilder.RenameColumn(
                name: "Id",
                table: "time_slots",
                newName: "id");

            migrationBuilder.RenameColumn(
                name: "StartTime",
                table: "time_slots",
                newName: "start_time");

            migrationBuilder.RenameColumn(
                name: "EndTime",
                table: "time_slots",
                newName: "end_time");

            migrationBuilder.RenameColumn(
                name: "Name",
                table: "courts",
                newName: "name");

            migrationBuilder.RenameColumn(
                name: "Description",
                table: "courts",
                newName: "description");

            migrationBuilder.RenameColumn(
                name: "Id",
                table: "courts",
                newName: "id");

            migrationBuilder.RenameColumn(
                name: "VenueId",
                table: "courts",
                newName: "venue_id");

            migrationBuilder.RenameColumn(
                name: "SportId",
                table: "courts",
                newName: "sport_id");

            migrationBuilder.RenameColumn(
                name: "ImageUrl",
                table: "courts",
                newName: "image_url");

            migrationBuilder.RenameColumn(
                name: "CreatedAt",
                table: "courts",
                newName: "created_at");

            migrationBuilder.RenameIndex(
                name: "IX_courts_VenueId",
                table: "courts",
                newName: "IX_courts_venue_id");

            migrationBuilder.RenameColumn(
                name: "Id",
                table: "court_schedules",
                newName: "id");

            migrationBuilder.RenameColumn(
                name: "OpenTime",
                table: "court_schedules",
                newName: "open_time");

            migrationBuilder.RenameColumn(
                name: "DayOfWeek",
                table: "court_schedules",
                newName: "day_of_week");

            migrationBuilder.RenameColumn(
                name: "CourtId",
                table: "court_schedules",
                newName: "court_id");

            migrationBuilder.RenameColumn(
                name: "CloseTime",
                table: "court_schedules",
                newName: "close_time");

            migrationBuilder.RenameIndex(
                name: "IX_court_schedules_CourtId",
                table: "court_schedules",
                newName: "IX_court_schedules_court_id");

            migrationBuilder.RenameColumn(
                name: "Price",
                table: "court_prices",
                newName: "price");

            migrationBuilder.RenameColumn(
                name: "Id",
                table: "court_prices",
                newName: "id");

            migrationBuilder.RenameColumn(
                name: "TimeSlotId",
                table: "court_prices",
                newName: "time_slot_id");

            migrationBuilder.RenameColumn(
                name: "DayOfWeek",
                table: "court_prices",
                newName: "day_of_week");

            migrationBuilder.RenameColumn(
                name: "CourtId",
                table: "court_prices",
                newName: "court_id");

            migrationBuilder.RenameIndex(
                name: "IX_court_prices_TimeSlotId",
                table: "court_prices",
                newName: "IX_court_prices_time_slot_id");

            migrationBuilder.RenameIndex(
                name: "IX_court_prices_CourtId",
                table: "court_prices",
                newName: "IX_court_prices_court_id");

            migrationBuilder.AlterColumn<string>(
                name: "district",
                table: "venues",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(50)",
                oldMaxLength: 50,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "description",
                table: "venues",
                type: "longtext",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "city",
                table: "venues",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(50)",
                oldMaxLength: 50,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "address",
                table: "venues",
                type: "varchar(255)",
                maxLength: 255,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(500)",
                oldMaxLength: 500);

            migrationBuilder.AlterColumn<DateTime>(
                name: "created_at",
                table: "venues",
                type: "datetime(6)",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "datetime(6)");

            migrationBuilder.AddColumn<TimeSpan>(
                name: "close_time",
                table: "venues",
                type: "time(6)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "latitude",
                table: "venues",
                type: "decimal(10,7)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "longitude",
                table: "venues",
                type: "decimal(10,7)",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "open_time",
                table: "venues",
                type: "time(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "venues",
                type: "varchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ward",
                table: "venues",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "time_slots",
                type: "varchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AlterColumn<string>(
                name: "description",
                table: "courts",
                type: "longtext",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "created_at",
                table: "courts",
                type: "datetime(6)",
                nullable: true,
                oldClrType: typeof(DateTime),
                oldType: "datetime(6)");

            migrationBuilder.AddColumn<int>(
                name: "capacity",
                table: "courts",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "court_type",
                table: "courts",
                type: "varchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "courts",
                type: "varchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "courts",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "created_at",
                table: "court_schedules",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                table: "court_schedules",
                type: "tinyint(1)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "court_schedules",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AlterColumn<decimal>(
                name: "price",
                table: "court_prices",
                type: "decimal(12,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,2)");

            migrationBuilder.AddColumn<DateTime>(
                name: "created_at",
                table: "court_prices",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "effective_from",
                table: "court_prices",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "effective_to",
                table: "court_prices",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "court_prices",
                type: "varchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "court_prices",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_court_prices_courts_court_id",
                table: "court_prices",
                column: "court_id",
                principalTable: "courts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_court_prices_time_slots_time_slot_id",
                table: "court_prices",
                column: "time_slot_id",
                principalTable: "time_slots",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_court_schedules_courts_court_id",
                table: "court_schedules",
                column: "court_id",
                principalTable: "courts",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_courts_venues_venue_id",
                table: "courts",
                column: "venue_id",
                principalTable: "venues",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_court_prices_courts_court_id",
                table: "court_prices");

            migrationBuilder.DropForeignKey(
                name: "FK_court_prices_time_slots_time_slot_id",
                table: "court_prices");

            migrationBuilder.DropForeignKey(
                name: "FK_court_schedules_courts_court_id",
                table: "court_schedules");

            migrationBuilder.DropForeignKey(
                name: "FK_courts_venues_venue_id",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "close_time",
                table: "venues");

            migrationBuilder.DropColumn(
                name: "latitude",
                table: "venues");

            migrationBuilder.DropColumn(
                name: "longitude",
                table: "venues");

            migrationBuilder.DropColumn(
                name: "open_time",
                table: "venues");

            migrationBuilder.DropColumn(
                name: "status",
                table: "venues");

            migrationBuilder.DropColumn(
                name: "ward",
                table: "venues");

            migrationBuilder.DropColumn(
                name: "status",
                table: "time_slots");

            migrationBuilder.DropColumn(
                name: "capacity",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "court_type",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "status",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "courts");

            migrationBuilder.DropColumn(
                name: "created_at",
                table: "court_schedules");

            migrationBuilder.DropColumn(
                name: "is_active",
                table: "court_schedules");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "court_schedules");

            migrationBuilder.DropColumn(
                name: "created_at",
                table: "court_prices");

            migrationBuilder.DropColumn(
                name: "effective_from",
                table: "court_prices");

            migrationBuilder.DropColumn(
                name: "effective_to",
                table: "court_prices");

            migrationBuilder.DropColumn(
                name: "status",
                table: "court_prices");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "court_prices");

            migrationBuilder.RenameColumn(
                name: "name",
                table: "venues",
                newName: "Name");

            migrationBuilder.RenameColumn(
                name: "district",
                table: "venues",
                newName: "District");

            migrationBuilder.RenameColumn(
                name: "description",
                table: "venues",
                newName: "Description");

            migrationBuilder.RenameColumn(
                name: "city",
                table: "venues",
                newName: "City");

            migrationBuilder.RenameColumn(
                name: "address",
                table: "venues",
                newName: "Address");

            migrationBuilder.RenameColumn(
                name: "id",
                table: "venues",
                newName: "Id");

            migrationBuilder.RenameColumn(
                name: "updated_at",
                table: "venues",
                newName: "UpdatedAt");

            migrationBuilder.RenameColumn(
                name: "phone",
                table: "venues",
                newName: "PhoneNumber");

            migrationBuilder.RenameColumn(
                name: "owner_id",
                table: "venues",
                newName: "OwnerId");

            migrationBuilder.RenameColumn(
                name: "image_url",
                table: "venues",
                newName: "ImageUrl");

            migrationBuilder.RenameColumn(
                name: "created_at",
                table: "venues",
                newName: "CreatedAt");

            migrationBuilder.RenameColumn(
                name: "id",
                table: "time_slots",
                newName: "Id");

            migrationBuilder.RenameColumn(
                name: "start_time",
                table: "time_slots",
                newName: "StartTime");

            migrationBuilder.RenameColumn(
                name: "end_time",
                table: "time_slots",
                newName: "EndTime");

            migrationBuilder.RenameColumn(
                name: "name",
                table: "courts",
                newName: "Name");

            migrationBuilder.RenameColumn(
                name: "description",
                table: "courts",
                newName: "Description");

            migrationBuilder.RenameColumn(
                name: "id",
                table: "courts",
                newName: "Id");

            migrationBuilder.RenameColumn(
                name: "venue_id",
                table: "courts",
                newName: "VenueId");

            migrationBuilder.RenameColumn(
                name: "sport_id",
                table: "courts",
                newName: "SportId");

            migrationBuilder.RenameColumn(
                name: "image_url",
                table: "courts",
                newName: "ImageUrl");

            migrationBuilder.RenameColumn(
                name: "created_at",
                table: "courts",
                newName: "CreatedAt");

            migrationBuilder.RenameIndex(
                name: "IX_courts_venue_id",
                table: "courts",
                newName: "IX_courts_VenueId");

            migrationBuilder.RenameColumn(
                name: "id",
                table: "court_schedules",
                newName: "Id");

            migrationBuilder.RenameColumn(
                name: "open_time",
                table: "court_schedules",
                newName: "OpenTime");

            migrationBuilder.RenameColumn(
                name: "day_of_week",
                table: "court_schedules",
                newName: "DayOfWeek");

            migrationBuilder.RenameColumn(
                name: "court_id",
                table: "court_schedules",
                newName: "CourtId");

            migrationBuilder.RenameColumn(
                name: "close_time",
                table: "court_schedules",
                newName: "CloseTime");

            migrationBuilder.RenameIndex(
                name: "IX_court_schedules_court_id",
                table: "court_schedules",
                newName: "IX_court_schedules_CourtId");

            migrationBuilder.RenameColumn(
                name: "price",
                table: "court_prices",
                newName: "Price");

            migrationBuilder.RenameColumn(
                name: "id",
                table: "court_prices",
                newName: "Id");

            migrationBuilder.RenameColumn(
                name: "time_slot_id",
                table: "court_prices",
                newName: "TimeSlotId");

            migrationBuilder.RenameColumn(
                name: "day_of_week",
                table: "court_prices",
                newName: "DayOfWeek");

            migrationBuilder.RenameColumn(
                name: "court_id",
                table: "court_prices",
                newName: "CourtId");

            migrationBuilder.RenameIndex(
                name: "IX_court_prices_time_slot_id",
                table: "court_prices",
                newName: "IX_court_prices_TimeSlotId");

            migrationBuilder.RenameIndex(
                name: "IX_court_prices_court_id",
                table: "court_prices",
                newName: "IX_court_prices_CourtId");

            migrationBuilder.AlterColumn<string>(
                name: "District",
                table: "venues",
                type: "varchar(50)",
                maxLength: 50,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(100)",
                oldMaxLength: 100,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "venues",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "longtext",
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "City",
                table: "venues",
                type: "varchar(50)",
                maxLength: 50,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "varchar(100)",
                oldMaxLength: 100,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Address",
                table: "venues",
                type: "varchar(500)",
                maxLength: 500,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "varchar(255)",
                oldMaxLength: 255);

            migrationBuilder.AlterColumn<DateTime>(
                name: "CreatedAt",
                table: "venues",
                type: "datetime(6)",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "datetime(6)",
                oldNullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "venues",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "time_slots",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<string>(
                name: "Description",
                table: "courts",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "longtext",
                oldNullable: true);

            migrationBuilder.AlterColumn<DateTime>(
                name: "CreatedAt",
                table: "courts",
                type: "datetime(6)",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified),
                oldClrType: typeof(DateTime),
                oldType: "datetime(6)",
                oldNullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsActive",
                table: "courts",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsClosed",
                table: "court_schedules",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<decimal>(
                name: "Price",
                table: "court_prices",
                type: "decimal(18,2)",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(12,2)");

            migrationBuilder.AddForeignKey(
                name: "FK_court_prices_courts_CourtId",
                table: "court_prices",
                column: "CourtId",
                principalTable: "courts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_court_prices_time_slots_TimeSlotId",
                table: "court_prices",
                column: "TimeSlotId",
                principalTable: "time_slots",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_court_schedules_courts_CourtId",
                table: "court_schedules",
                column: "CourtId",
                principalTable: "courts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_courts_venues_VenueId",
                table: "courts",
                column: "VenueId",
                principalTable: "venues",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
