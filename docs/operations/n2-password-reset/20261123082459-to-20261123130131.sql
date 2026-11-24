START TRANSACTION;
CREATE TABLE `PasswordResetChallenges` (
    `Id` int NOT NULL AUTO_INCREMENT,
    `UserId` int NOT NULL,
    `Nonce` varchar(36) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    `EmailMac` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    `CredentialVersion` varchar(128) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    `OtpMac` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NULL,
    `GrantHash` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NULL,
    `CreatedAt` datetime(6) NOT NULL,
    `ExpiresAt` datetime(6) NOT NULL,
    `GrantExpiresAt` datetime(6) NULL,
    `ConsumedAt` datetime(6) NULL,
    `RevokedAt` datetime(6) NULL,
    `Attempts` int NOT NULL,
    `State` varchar(12) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `CK_PasswordResetChallenges_Values` CHECK (`Attempts` BETWEEN 0 AND 5 AND `ExpiresAt` > `CreatedAt` AND `State` IN ('PENDING','SENT','VERIFIED','CONSUMED','REVOKED') AND (`State` NOT IN ('PENDING','SENT') OR (`OtpMac` IS NOT NULL AND `GrantHash` IS NULL)) AND (`State` <> 'VERIFIED' OR (`OtpMac` IS NULL AND `GrantHash` IS NOT NULL AND `GrantExpiresAt` IS NOT NULL)) AND (`State` NOT IN ('CONSUMED','REVOKED') OR (`OtpMac` IS NULL AND `GrantHash` IS NULL))),
    CONSTRAINT `FK_PasswordResetChallenges_Users_UserId` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `PasswordResetRateBuckets` (
    `BucketKey` varchar(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    `WindowStart` datetime(6) NOT NULL,
    `NextRequestAt` datetime(6) NULL,
    `RequestCount` int NOT NULL,
    `VerifyCount` int NOT NULL,
    `ResetCount` int NOT NULL,
    PRIMARY KEY (`BucketKey`),
    CONSTRAINT `CK_PasswordResetRateBuckets_Values` CHECK (`RequestCount` >= 0 AND `VerifyCount` >= 0 AND `ResetCount` >= 0)
);

CREATE INDEX `IX_PasswordResetChallenges_ExpiresAt` ON `PasswordResetChallenges` (`ExpiresAt`);

CREATE UNIQUE INDEX `IX_PasswordResetChallenges_UserId` ON `PasswordResetChallenges` (`UserId`);

CREATE INDEX `IX_PasswordResetRateBuckets_WindowStart` ON `PasswordResetRateBuckets` (`WindowStart`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261123130131_AddPasswordReset', '10.0.11');

COMMIT;
