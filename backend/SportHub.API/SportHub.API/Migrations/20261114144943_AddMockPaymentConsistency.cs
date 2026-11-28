using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SportHub.API.Migrations;

public partial class AddMockPaymentConsistency : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(name: "IX_VoucherUsages_BookingId_Support", table: "VoucherUsages", column: "BookingId");
        migrationBuilder.DropIndex(name: "IX_VoucherUsages_BookingId", table: "VoucherUsages");
        migrationBuilder.CreateIndex(name: "IX_VoucherUsages_BookingId", table: "VoucherUsages", column: "BookingId", unique: true);
        migrationBuilder.DropIndex(name: "IX_VoucherUsages_BookingId_Support", table: "VoucherUsages");
        migrationBuilder.AddColumn<bool>(name: "IsMock", table: "Payments", type: "tinyint(1)", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<string>(name: "RequestId", table: "Payments", type: "varchar(36)", maxLength: 36, nullable: true);
        migrationBuilder.CreateIndex(name: "IX_Payments_BookingId_RequestId", table: "Payments", columns: new[] { "BookingId", "RequestId" }, unique: true);
        migrationBuilder.DropIndex(name: "IX_Payments_BookingId", table: "Payments");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(name: "IX_Payments_BookingId", table: "Payments", column: "BookingId");
        migrationBuilder.DropIndex(name: "IX_Payments_BookingId_RequestId", table: "Payments");
        migrationBuilder.DropColumn(name: "IsMock", table: "Payments");
        migrationBuilder.DropColumn(name: "RequestId", table: "Payments");
        migrationBuilder.CreateIndex(name: "IX_VoucherUsages_BookingId_Support", table: "VoucherUsages", column: "BookingId");
        migrationBuilder.DropIndex(name: "IX_VoucherUsages_BookingId", table: "VoucherUsages");
        migrationBuilder.CreateIndex(name: "IX_VoucherUsages_BookingId", table: "VoucherUsages", column: "BookingId");
        migrationBuilder.DropIndex(name: "IX_VoucherUsages_BookingId_Support", table: "VoucherUsages");
    }
}
