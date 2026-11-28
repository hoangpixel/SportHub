using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;

namespace SportHub.API.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261128030000_AddOwnerContracts")]
public sealed class AddOwnerContracts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        const string schema = """
CREATE TABLE platform_plans (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    code VARCHAR(40) NOT NULL UNIQUE,
    name VARCHAR(150) NOT NULL,
    fee_amount DECIMAL(18,2) NOT NULL,
    billing_cycle VARCHAR(10) NOT NULL,
    currency CHAR(3) NOT NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE
);

CREATE TABLE owner_platform_contracts (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    owner_user_id INT NOT NULL,
    plan_id BIGINT NOT NULL,
    term_start_at DATETIME(6) NOT NULL,
    term_end_at DATETIME(6) NOT NULL,
    agreed_fee DECIMAL(18,2) NOT NULL,
    currency CHAR(3) NOT NULL,
    billing_cycle VARCHAR(10) NOT NULL,
    status VARCHAR(24) NOT NULL,
    owner_accepted_at DATETIME(6) NOT NULL,
    approved_by_admin_id INT,
    admin_approved_at DATETIME(6),
    FOREIGN KEY (owner_user_id) REFERENCES Users(Id),
    FOREIGN KEY (plan_id) REFERENCES platform_plans(id),
    FOREIGN KEY (approved_by_admin_id) REFERENCES Users(Id),
    INDEX idx_platform_contract_owner (owner_user_id, status, term_start_at, term_end_at)
);

CREATE TABLE platform_invoices (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    contract_id BIGINT NOT NULL,
    period_start_at DATETIME(6) NOT NULL,
    period_end_at DATETIME(6) NOT NULL,
    amount_due DECIMAL(18,2) NOT NULL,
    status VARCHAR(20) NOT NULL,
    FOREIGN KEY (contract_id) REFERENCES owner_platform_contracts(id),
    UNIQUE (contract_id, period_start_at)
);

CREATE TABLE platform_payments (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    invoice_id BIGINT NOT NULL UNIQUE,
    amount DECIMAL(18,2) NOT NULL,
    currency CHAR(3) NOT NULL,
    provider_ref VARCHAR(100) NOT NULL UNIQUE,
    verified_by INT NOT NULL,
    verified_at DATETIME(6) NOT NULL,
    FOREIGN KEY (invoice_id) REFERENCES platform_invoices(id),
    FOREIGN KEY (verified_by) REFERENCES Users(Id)
);

CREATE TABLE owner_staff_contracts (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    owner_user_id INT NOT NULL,
    staff_user_id INT NOT NULL,
    start_at DATETIME(6) NOT NULL,
    end_at DATETIME(6) NOT NULL,
    agreed_rate DECIMAL(18,2) NOT NULL,
    currency CHAR(3) NOT NULL,
    terms VARCHAR(2000) NOT NULL,
    status VARCHAR(20) NOT NULL,
    owner_signed_at DATETIME(6) NOT NULL,
    staff_signed_at DATETIME(6),
    terminated_at DATETIME(6),
    active_staff_id INT GENERATED ALWAYS AS
        (CASE WHEN status='ACTIVE' THEN staff_user_id ELSE NULL END) VIRTUAL,
    UNIQUE (active_staff_id),
    FOREIGN KEY (owner_user_id) REFERENCES Users(Id),
    FOREIGN KEY (staff_user_id) REFERENCES Users(Id),
    INDEX idx_staff_contract_interval (staff_user_id,status,start_at,end_at),
    CHECK (start_at < end_at),
    CHECK (owner_user_id <> staff_user_id)
);

ALTER TABLE venue_staff_assignments ADD COLUMN staff_contract_id BIGINT;
ALTER TABLE venue_staff_assignments ADD CONSTRAINT FK_venue_staff_contract FOREIGN KEY (staff_contract_id) REFERENCES owner_staff_contracts(id);
CREATE TABLE staff_payroll_periods (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    staff_contract_id BIGINT NOT NULL,
    period_start_at DATETIME(6) NOT NULL,
    period_end_at DATETIME(6) NOT NULL,
    gross_amount DECIMAL(18,2) NOT NULL,
    adjustment_amount DECIMAL(18,2) NOT NULL,
    net_amount DECIMAL(18,2) NOT NULL,
    due_at DATETIME(6) NOT NULL,
    finalized_by INT NOT NULL,
    finalized_at DATETIME(6) NOT NULL,
    UNIQUE (staff_contract_id,period_start_at),
    FOREIGN KEY (staff_contract_id) REFERENCES owner_staff_contracts(id),
    FOREIGN KEY (finalized_by) REFERENCES Users(Id)
);

CREATE TABLE staff_salary_payments (
    id BIGINT AUTO_INCREMENT PRIMARY KEY,
    payroll_period_id BIGINT NOT NULL,
    amount DECIMAL(18,2) NOT NULL,
    external_ref VARCHAR(100) NOT NULL UNIQUE,
    verified_by INT NOT NULL,
    verified_at DATETIME(6) NOT NULL,
    FOREIGN KEY (payroll_period_id) REFERENCES staff_payroll_periods(id),
    FOREIGN KEY (verified_by) REFERENCES Users(Id)
);
ALTER TABLE platform_plans
    ADD COLUMN terms TEXT NULL,
    ADD COLUMN terms_version VARCHAR(40) NULL,
    ADD COLUMN terms_hash CHAR(64) NULL,
    ADD COLUMN max_venues INT NULL,
    ADD COLUMN max_staff INT NULL;

UPDATE platform_plans SET terms='Owner chỉ được vận hành cơ sở trong phạm vi được cấp khi hợp đồng và kỳ phí đã đối soát còn hiệu lực. Owner chịu trách nhiệm về thông tin cơ sở, phân công nhân viên và bảo mật dữ liệu khách hàng. Hạn mức cơ sở, nhân viên và mức phí áp dụng theo gói đã đăng ký. Lịch sử hợp đồng và nghĩa vụ đã phát sinh được giữ lại khi hợp đồng kết thúc.', terms_version='1';
UPDATE platform_plans SET terms_hash=SHA2(terms,256);

ALTER TABLE owner_platform_contracts
    ADD COLUMN terms_snapshot TEXT NULL,
    ADD COLUMN terms_version VARCHAR(40) NULL,
    ADD COLUMN terms_hash CHAR(64) NULL,
    ADD COLUMN terms_accepted_at DATETIME(6) NULL,
    ADD COLUMN max_venues INT NULL,
    ADD COLUMN max_staff INT NULL;

-- Existing contracts retain their actual acceptance history. Do not fabricate consent.
-- NULL limits mean unlimited, preserving the previously agreed legacy entitlements.
ALTER TABLE platform_plans
    ADD CONSTRAINT ck_plan_limits CHECK ((max_venues IS NULL OR max_venues>=0) AND (max_staff IS NULL OR max_staff>=0));
ALTER TABLE owner_platform_contracts
    ADD CONSTRAINT ck_contract_limits CHECK ((max_venues IS NULL OR max_venues>=0) AND (max_staff IS NULL OR max_staff>=0));

""";
        foreach (var statement in schema.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            migrationBuilder.Sql(statement + ";", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE venue_staff_assignments DROP FOREIGN KEY FK_venue_staff_contract;", suppressTransaction: true);
        migrationBuilder.Sql("ALTER TABLE venue_staff_assignments DROP COLUMN staff_contract_id;", suppressTransaction: true);
        foreach (var table in new[] { "staff_salary_payments", "staff_payroll_periods", "owner_staff_contracts",
            "platform_payments", "platform_invoices", "owner_platform_contracts", "platform_plans" })
            migrationBuilder.Sql($"DROP TABLE {table};", suppressTransaction: true);
    }
}
