using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;

namespace SportHub.API.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261129150000_AddContractReceivingAccounts")]
public sealed class AddContractReceivingAccounts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE contract_receiving_accounts (
            user_id INT NOT NULL PRIMARY KEY,
            bank_bin CHAR(6) NOT NULL,
            account_number VARCHAR(34) NOT NULL,
            account_holder VARCHAR(150) NOT NULL,
            CONSTRAINT fk_contract_receiving_accounts_user
                FOREIGN KEY (user_id) REFERENCES Users (Id) ON DELETE CASCADE
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("DROP TABLE contract_receiving_accounts;");
}
