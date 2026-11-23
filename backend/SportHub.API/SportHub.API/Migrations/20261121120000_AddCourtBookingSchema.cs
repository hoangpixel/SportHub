using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;

namespace SportHub.API.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261121120000_AddCourtBookingSchema")]
public sealed class AddCourtBookingSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS `vouchers` (
              `id` int NOT NULL AUTO_INCREMENT,
              `created_by` int DEFAULT NULL,
              `code` varchar(50) NOT NULL,
              `name` varchar(150) DEFAULT NULL,
              `description` varchar(500) DEFAULT NULL,
              `discount_type` varchar(30) NOT NULL,
              `discount_value` decimal(12,2) NOT NULL,
              `min_order_amount` decimal(12,2) DEFAULT '0.00',
              `max_discount_amount` decimal(12,2) DEFAULT NULL,
              `start_at` datetime NOT NULL,
              `end_at` datetime NOT NULL,
              `usage_limit` int DEFAULT NULL,
              `per_user_limit` int DEFAULT '1',
              `status` varchar(30) DEFAULT 'ACTIVE',
              `created_at` datetime DEFAULT NULL,
              `updated_at` datetime DEFAULT NULL,
              PRIMARY KEY (`id`),
              UNIQUE KEY `uq_vouchers_1` (`code`),
              KEY `fk_vouchers_created_by` (`created_by`),
              CONSTRAINT `fk_vouchers_created_by` FOREIGN KEY (`created_by`) REFERENCES `Users` (`Id`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
            """, suppressTransaction: true);

        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS `bookings` (
              `id` int NOT NULL AUTO_INCREMENT,
              `user_id` int NOT NULL,
              `voucher_id` int DEFAULT NULL,
              `booking_code` varchar(50) NOT NULL,
              `booking_date` date NOT NULL,
              `subtotal` decimal(12,2) NOT NULL,
              `discount_amount` decimal(12,2) DEFAULT '0.00',
              `total_amount` decimal(12,2) NOT NULL,
              `status` varchar(30) NOT NULL DEFAULT 'PENDING',
              `booking_type` varchar(30) NOT NULL DEFAULT 'PRIVATE',
              `min_players` int DEFAULT NULL,
              `max_players` int DEFAULT NULL,
              `join_deadline` datetime DEFAULT NULL,
              `note` varchar(500) DEFAULT NULL,
              `created_at` datetime NOT NULL,
              `updated_at` datetime DEFAULT NULL,
              PRIMARY KEY (`id`),
              UNIQUE KEY `uq_bookings_4` (`booking_code`),
              KEY `ix_bookings_1` (`user_id`),
              KEY `ix_bookings_2` (`booking_date`),
              KEY `ix_bookings_3` (`status`),
              KEY `fk_bookings_voucher_id` (`voucher_id`),
              CONSTRAINT `fk_bookings_user_id` FOREIGN KEY (`user_id`) REFERENCES `Users` (`Id`),
              CONSTRAINT `fk_bookings_voucher_id` FOREIGN KEY (`voucher_id`) REFERENCES `vouchers` (`id`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
            """, suppressTransaction: true);

        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS `booking_details` (
              `id` int NOT NULL AUTO_INCREMENT,
              `booking_id` int NOT NULL,
              `court_id` int NOT NULL,
              `time_slot_id` int NOT NULL,
              `booking_date` date NOT NULL,
              `unit_price` decimal(12,2) NOT NULL,
              `created_at` datetime DEFAULT NULL,
              PRIMARY KEY (`id`),
              KEY `ix_booking_details_1` (`court_id`,`booking_date`,`time_slot_id`),
              KEY `ix_booking_details_2` (`booking_id`),
              KEY `fk_booking_details_time_slot_id` (`time_slot_id`),
              CONSTRAINT `fk_booking_details_booking_id` FOREIGN KEY (`booking_id`) REFERENCES `bookings` (`id`),
              CONSTRAINT `fk_booking_details_court_id` FOREIGN KEY (`court_id`) REFERENCES `courts` (`id`),
              CONSTRAINT `fk_booking_details_time_slot_id` FOREIGN KEY (`time_slot_id`) REFERENCES `time_slots` (`id`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
            """, suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        throw new NotSupportedException("Downgrading would risk deleting existing booking data.");
    }
}
