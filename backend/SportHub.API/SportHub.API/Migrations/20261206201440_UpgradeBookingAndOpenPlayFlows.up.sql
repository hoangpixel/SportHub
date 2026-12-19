START TRANSACTION;
ALTER TABLE `Bookings` DROP CONSTRAINT `FK_Bookings_Users_UserId`;

ALTER TABLE `VoucherUsages` DROP CONSTRAINT `FK_VoucherUsages_Users_UserId`;

DROP INDEX IX_VoucherUsages_VoucherId ON VoucherUsages;

ALTER TABLE `VoucherUsages` MODIFY `UserId` int NULL;

ALTER TABLE `VoucherUsages` ADD `GuestPhone` varchar(20) NULL;

ALTER TABLE `VoucherReservations` MODIFY `UserId` int NULL;

ALTER TABLE `VoucherReservations` ADD `GuestPhone` varchar(20) NULL;

ALTER TABLE `Bookings` MODIFY `UserId` int NULL;

ALTER TABLE `Bookings` ADD `CancelReasonText` varchar(500) NULL;

ALTER TABLE `Bookings` ADD `CancelledByRole` varchar(30) NULL;

ALTER TABLE `Bookings` ADD `CancelledByUserId` int NULL;

ALTER TABLE `Bookings` ADD `GuestName` varchar(150) NULL;

ALTER TABLE `Bookings` ADD `GuestPhone` varchar(20) NULL;

ALTER TABLE `Bookings` ADD `InitialPlayersSnapshot` int NULL;

ALTER TABLE `Bookings` ADD `OpenPlayAutoCancelProcessedAt` datetime(6) NULL;

ALTER TABLE `Bookings` ADD `RefundAmount` decimal(18,2) NULL;

ALTER TABLE `Bookings` ADD `RefundDueAtUtc` datetime(6) NULL;

ALTER TABLE `Bookings` ADD `RefundMarkedByUserId` int NULL;

ALTER TABLE `Bookings` ADD `RefundNote` varchar(500) NULL;

ALTER TABLE `Bookings` ADD `RefundStatus` varchar(30) NOT NULL DEFAULT 'NONE';

ALTER TABLE `Bookings` ADD `RefundedAtUtc` datetime(6) NULL;

CREATE TABLE `booking_audit_logs` (
    `Id` int NOT NULL AUTO_INCREMENT,
    `BookingId` int NOT NULL,
    `Action` varchar(50) NOT NULL,
    `ActorUserId` int NULL,
    `ActorRole` varchar(30) NULL,
    `ReasonText` varchar(500) NULL,
    `BeforeJson` longtext NULL,
    `AfterJson` longtext NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_booking_audit_logs_Bookings_BookingId` FOREIGN KEY (`BookingId`) REFERENCES `Bookings` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_booking_audit_logs_Users_ActorUserId` FOREIGN KEY (`ActorUserId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `notification_outbox` (
    `Id` int NOT NULL AUTO_INCREMENT,
    `Type` varchar(50) NOT NULL,
    `BookingId` int NOT NULL,
    `RecipientUserId` int NOT NULL,
    `RecipientEmail` varchar(255) NOT NULL,
    `PayloadJson` longtext NOT NULL,
    `Status` varchar(20) NOT NULL DEFAULT 'PENDING',
    `Attempts` int NOT NULL,
    `NextAttemptAtUtc` datetime(6) NOT NULL,
    `LeaseExpiresAtUtc` datetime(6) NULL,
    `LastError` varchar(500) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `CK_NotificationOutbox_Status` CHECK (`Status` IN ('PENDING','LEASED','SENT','FAILED','AMBIGUOUS')),
    CONSTRAINT `FK_notification_outbox_Bookings_BookingId` FOREIGN KEY (`BookingId`) REFERENCES `Bookings` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_notification_outbox_Users_RecipientUserId` FOREIGN KEY (`RecipientUserId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT
);

CREATE INDEX `IX_VoucherUsages_VoucherId_GuestPhone` ON `VoucherUsages` (`VoucherId`, `GuestPhone`);

CREATE INDEX `IX_VoucherReservations_VoucherId_GuestPhone_ExpiresAtUtc` ON `VoucherReservations` (`VoucherId`, `GuestPhone`, `ExpiresAtUtc`);

CREATE INDEX `IX_UserProfiles_Phone` ON `UserProfiles` (`Phone`);

CREATE INDEX `IX_Bookings_booking_type_Status_BookingDate` ON `Bookings` (`booking_type`, `Status`, `BookingDate`);

CREATE INDEX `IX_Bookings_BookingDate_Id` ON `Bookings` (`BookingDate`, `Id`);

CREATE INDEX `IX_Bookings_CancelledByUserId` ON `Bookings` (`CancelledByUserId`);

CREATE INDEX `IX_Bookings_ContactPhone` ON `Bookings` (`ContactPhone`);

CREATE INDEX `IX_Bookings_GuestPhone` ON `Bookings` (`GuestPhone`);

CREATE INDEX `IX_Bookings_RefundMarkedByUserId` ON `Bookings` (`RefundMarkedByUserId`);

CREATE INDEX `IX_Bookings_Status_join_deadline` ON `Bookings` (`Status`, `join_deadline`);

ALTER TABLE `Bookings` ADD CONSTRAINT `CK_Bookings_CustomerIdentity` CHECK (((`UserId` IS NOT NULL AND `GuestName` IS NULL) OR (`UserId` IS NULL AND `GuestName` IS NOT NULL AND `GuestPhone` IS NOT NULL AND `CreatedByUserId` IS NOT NULL)));

ALTER TABLE `Bookings` ADD CONSTRAINT `CK_Bookings_RefundStatus` CHECK (`RefundStatus` IN ('NONE','REFUND_PENDING','REFUNDED','NOT_REQUIRED'));

CREATE INDEX `IX_BookingDetails_CourtId_Date` ON `BookingDetails` (`CourtId`, `Date`);

CREATE INDEX `IX_booking_audit_logs_ActorUserId` ON `booking_audit_logs` (`ActorUserId`);

CREATE INDEX `IX_booking_audit_logs_BookingId_CreatedAtUtc` ON `booking_audit_logs` (`BookingId`, `CreatedAtUtc`);

CREATE INDEX `IX_notification_outbox_BookingId` ON `notification_outbox` (`BookingId`);

CREATE INDEX `IX_notification_outbox_RecipientUserId` ON `notification_outbox` (`RecipientUserId`);

CREATE INDEX `IX_notification_outbox_Status_LeaseExpiresAtUtc` ON `notification_outbox` (`Status`, `LeaseExpiresAtUtc`);

CREATE INDEX `IX_notification_outbox_Status_NextAttemptAtUtc_Id` ON `notification_outbox` (`Status`, `NextAttemptAtUtc`, `Id`);

CREATE UNIQUE INDEX `IX_notification_outbox_Type_BookingId_RecipientUserId` ON `notification_outbox` (`Type`, `BookingId`, `RecipientUserId`);

ALTER TABLE `Bookings` ADD CONSTRAINT `FK_Bookings_Users_CancelledByUserId` FOREIGN KEY (`CancelledByUserId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT;

ALTER TABLE `Bookings` ADD CONSTRAINT `FK_Bookings_Users_RefundMarkedByUserId` FOREIGN KEY (`RefundMarkedByUserId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT;

ALTER TABLE `Bookings` ADD CONSTRAINT `FK_Bookings_Users_UserId` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT;

ALTER TABLE `VoucherUsages` ADD CONSTRAINT `FK_VoucherUsages_Users_UserId` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT;

UPDATE `Bookings` b
INNER JOIN `Payments` p ON p.`BookingId` = b.`Id`
SET b.`RefundStatus` = 'REFUND_PENDING',
    b.`RefundAmount` = COALESCE(b.`RefundAmount`, p.`Amount`)
WHERE p.`ReconciliationReason` = 'OWNER_CANCELLED_REFUND_REQUIRED'
  AND b.`RefundStatus` = 'NONE';

UPDATE `Bookings` b
SET b.`InitialPlayersSnapshot` = COALESCE(b.`OpenPlayExistingGroupSize`, 1)
WHERE b.`booking_type` = 'OPEN_PLAY'
  AND b.`InitialPlayersSnapshot` IS NULL;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261206201440_UpgradeBookingAndOpenPlayFlows', '10.0.11');

COMMIT;

