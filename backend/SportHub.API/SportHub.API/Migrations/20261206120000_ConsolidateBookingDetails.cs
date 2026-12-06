using Microsoft.EntityFrameworkCore.Migrations;

namespace SportHub.API.Migrations;

public sealed partial class ConsolidateBookingDetails : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP PROCEDURE IF EXISTS sporthub_consolidate_booking_details", suppressTransaction: true);
        migrationBuilder.Sql("""
            CREATE PROCEDURE sporthub_consolidate_booking_details()
            BEGIN
                DECLARE EXIT HANDLER FOR SQLEXCEPTION
                BEGIN
                    ROLLBACK;
                    RESIGNAL;
                END;

                IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA=DATABASE() AND LOWER(TABLE_NAME)='bookingdetails' AND COLUMN_NAME='CreatedAt') THEN
                    ALTER TABLE `BookingDetails` ADD COLUMN `CreatedAt` datetime(6) NULL;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM information_schema.COLUMNS
                    WHERE TABLE_SCHEMA=DATABASE() AND LOWER(TABLE_NAME)='bookingdetails' AND COLUMN_NAME='LegacyDetailId') THEN
                    ALTER TABLE `BookingDetails` ADD COLUMN `LegacyDetailId` int NULL;
                END IF;
                IF NOT EXISTS (SELECT 1 FROM information_schema.STATISTICS
                    WHERE TABLE_SCHEMA=DATABASE() AND LOWER(TABLE_NAME)='bookingdetails'
                    AND INDEX_NAME='IX_BookingDetails_LegacyDetailId') THEN
                    CREATE UNIQUE INDEX `IX_BookingDetails_LegacyDetailId` ON `BookingDetails` (`LegacyDetailId`);
                END IF;

                IF EXISTS (SELECT 1 FROM information_schema.TABLES
                    WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='booking_details') THEN
                    IF EXISTS (SELECT 1 FROM information_schema.KEY_COLUMN_USAGE
                        WHERE REFERENCED_TABLE_SCHEMA=DATABASE() AND LOWER(REFERENCED_TABLE_NAME)='booking_details') THEN
                        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='booking_details has incoming foreign keys; migrate these references first.';
                    END IF;
                    IF EXISTS (SELECT 1 FROM information_schema.TRIGGERS
                        WHERE TRIGGER_SCHEMA=DATABASE() AND EVENT_OBJECT_TABLE='booking_details') THEN
                        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='booking_details has custom triggers; reconcile them before consolidation.';
                    END IF;
                    IF EXISTS (SELECT 1 FROM `booking_details` d
                        LEFT JOIN `Bookings` b ON b.Id=d.booking_id
                        LEFT JOIN `courts` c ON c.id=d.court_id
                        LEFT JOIN `time_slots` t ON t.id=d.time_slot_id
                        WHERE b.Id IS NULL OR c.id IS NULL OR t.id IS NULL) THEN
                        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='booking_details contains orphaned booking, court or time-slot references.';
                    END IF;

                    START TRANSACTION;
                    INSERT INTO `BookingDetails` (`BookingId`,`CourtId`,`TimeSlotId`,`Date`,`Price`,`CreatedAt`,`LegacyDetailId`)
                    SELECT d.booking_id,d.court_id,d.time_slot_id,d.booking_date,d.unit_price,d.created_at,d.id
                    FROM `booking_details` d
                    LEFT JOIN `BookingDetails` imported ON imported.LegacyDetailId=d.id
                    WHERE imported.Id IS NULL;

                    IF EXISTS (SELECT 1 FROM `booking_details` d
                        LEFT JOIN `BookingDetails` imported ON imported.LegacyDetailId=d.id
                        WHERE imported.Id IS NULL OR NOT (
                            imported.BookingId <=> d.booking_id AND imported.CourtId <=> d.court_id
                            AND imported.TimeSlotId <=> d.time_slot_id AND imported.Date <=> d.booking_date
                            AND imported.Price <=> d.unit_price AND imported.CreatedAt <=> d.created_at)) THEN
                        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Imported booking details differ from legacy rows; original table retained.';
                    END IF;
                    COMMIT;
                    DROP TABLE `booking_details`;
                END IF;
            END
            """, suppressTransaction: true);
        migrationBuilder.Sql("CALL sporthub_consolidate_booking_details()", suppressTransaction: true);
        migrationBuilder.Sql("DROP PROCEDURE sporthub_consolidate_booking_details", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Consolidated booking history cannot be split automatically.");
}
