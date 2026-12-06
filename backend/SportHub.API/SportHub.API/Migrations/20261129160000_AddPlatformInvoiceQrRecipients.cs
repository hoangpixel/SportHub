using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;

namespace SportHub.API.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261129160000_AddPlatformInvoiceQrRecipients")]
public sealed class AddPlatformInvoiceQrRecipients : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE platform_invoice_qr_recipients (
            invoice_id BIGINT NOT NULL PRIMARY KEY,
            admin_user_id INT NOT NULL,
            bank_bin CHAR(6) NOT NULL,
            account_number VARCHAR(34) NOT NULL,
            account_holder VARCHAR(150) NOT NULL,
            issued_at DATETIME NOT NULL,
            FOREIGN KEY (invoice_id) REFERENCES platform_invoices(id) ON DELETE CASCADE,
            FOREIGN KEY (admin_user_id) REFERENCES Users(Id)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE platform_invoice_qr_recipients;");
}
