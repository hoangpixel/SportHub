START TRANSACTION;
ALTER TABLE `Bookings` DROP CONSTRAINT `FK_Bookings_Users_CancelledByUserId`;

ALTER TABLE `Bookings` DROP CONSTRAINT `FK_Bookings_Users_RefundMarkedByUserId`;

ALTER TABLE `Bookings` DROP CONSTRAINT `FK_Bookings_Users_UserId`;

ALTER TABLE `VoucherUsages` DROP CONSTRAINT `FK_VoucherUsages_Users_UserId`;

DROP TABLE `booking_audit_logs`;

DROP TABLE `notification_outbox`;

DROP INDEX IX_VoucherUsages_VoucherId_GuestPhone ON VoucherUsages;

DROP INDEX IX_VoucherReservations_VoucherId_GuestPhone_ExpiresAtUtc ON VoucherReservations;

DROP INDEX IX_UserProfiles_Phone ON UserProfiles;

DROP INDEX IX_Bookings_booking_type_Status_BookingDate ON Bookings;

DROP INDEX IX_Bookings_BookingDate_Id ON Bookings;

DROP INDEX IX_Bookings_CancelledByUserId ON Bookings;

DROP INDEX IX_Bookings_ContactPhone ON Bookings;

DROP INDEX IX_Bookings_GuestPhone ON Bookings;

DROP INDEX IX_Bookings_RefundMarkedByUserId ON Bookings;

DROP INDEX IX_Bookings_Status_join_deadline ON Bookings;

ALTER TABLE `Bookings` DROP CONSTRAINT `CK_Bookings_CustomerIdentity`;

ALTER TABLE `Bookings` DROP CONSTRAINT `CK_Bookings_RefundStatus`;

DROP INDEX IX_BookingDetails_CourtId_Date ON BookingDetails;

ALTER TABLE `VoucherUsages` DROP COLUMN `GuestPhone`;

ALTER TABLE `VoucherReservations` DROP COLUMN `GuestPhone`;

ALTER TABLE `Bookings` DROP COLUMN `CancelReasonText`;

ALTER TABLE `Bookings` DROP COLUMN `CancelledByRole`;

ALTER TABLE `Bookings` DROP COLUMN `CancelledByUserId`;

ALTER TABLE `Bookings` DROP COLUMN `GuestName`;

ALTER TABLE `Bookings` DROP COLUMN `GuestPhone`;

ALTER TABLE `Bookings` DROP COLUMN `InitialPlayersSnapshot`;

ALTER TABLE `Bookings` DROP COLUMN `OpenPlayAutoCancelProcessedAt`;

ALTER TABLE `Bookings` DROP COLUMN `RefundAmount`;

ALTER TABLE `Bookings` DROP COLUMN `RefundDueAtUtc`;

ALTER TABLE `Bookings` DROP COLUMN `RefundMarkedByUserId`;

ALTER TABLE `Bookings` DROP COLUMN `RefundNote`;

ALTER TABLE `Bookings` DROP COLUMN `RefundStatus`;

ALTER TABLE `Bookings` DROP COLUMN `RefundedAtUtc`;

ALTER TABLE `VoucherUsages` MODIFY `UserId` int NOT NULL DEFAULT 0;

ALTER TABLE `VoucherReservations` MODIFY `UserId` int NOT NULL DEFAULT 0;

ALTER TABLE `Bookings` MODIFY `UserId` int NOT NULL DEFAULT 0;

CREATE INDEX `IX_VoucherUsages_VoucherId` ON `VoucherUsages` (`VoucherId`);

ALTER TABLE `Bookings` ADD CONSTRAINT `FK_Bookings_Users_UserId` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE;

ALTER TABLE `VoucherUsages` ADD CONSTRAINT `FK_VoucherUsages_Users_UserId` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE;

DELETE FROM `__EFMigrationsHistory`
WHERE `MigrationId` = '20261206201440_UpgradeBookingAndOpenPlayFlows';

COMMIT;

