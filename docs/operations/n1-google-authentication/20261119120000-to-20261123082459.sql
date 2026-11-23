START TRANSACTION;
ALTER TABLE `Users` MODIFY `PasswordHash` varchar(255) NULL;

CREATE TABLE `UserAuthProviders` (
    `Id` int NOT NULL AUTO_INCREMENT,
    `UserId` int NOT NULL,
    `Provider` varchar(20) NOT NULL,
    `ProviderSubject` varchar(255) NOT NULL,
    `CreatedAt` datetime(6) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_UserAuthProviders_Users_UserId` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT
);

ALTER TABLE `UserAuthProviders`
    MODIFY COLUMN `Provider` varchar(20) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    MODIFY COLUMN `ProviderSubject` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL;

CREATE UNIQUE INDEX `IX_UserAuthProviders_Provider_ProviderSubject` ON `UserAuthProviders` (`Provider`, `ProviderSubject`);

CREATE UNIQUE INDEX `IX_UserAuthProviders_UserId_Provider` ON `UserAuthProviders` (`UserId`, `Provider`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261123082459_AddGoogleAuthentication', '10.0.11');

COMMIT;
