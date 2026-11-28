START TRANSACTION;
ALTER TABLE `Conversations` ADD `AssignedAt` datetime(6) NULL;

ALTER TABLE `Conversations` ADD `ClosedAt` datetime(6) NULL;

ALTER TABLE `Conversations` ADD `InitiatedByUserId` int NULL;

ALTER TABLE `Conversations` ADD `LastMessageAt` datetime(6) NULL;

ALTER TABLE `Conversations` ADD `ResolvedAt` datetime(6) NULL;

ALTER TABLE `Conversations` ADD `TournamentId` int NULL;

ALTER TABLE `Conversations` ADD `VenueId` int NULL;

ALTER TABLE `Conversations` ADD `Version` bigint NOT NULL DEFAULT 0;

ALTER TABLE `Conversations` ALTER COLUMN `Version` DROP DEFAULT;

CREATE TABLE `SupportContactGrants` (
    `Id` int NOT NULL AUTO_INCREMENT,
    `OperatorId` int NOT NULL,
    `CustomerId` int NOT NULL,
    `GrantedByUserId` int NOT NULL,
    `VenueId` int NULL,
    `TournamentId` int NULL,
    `Reason` varchar(500) NOT NULL,
    `CreatedAt` datetime(6) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `CK_SupportContactGrants_Scope` CHECK (`VenueId` IS NULL OR `TournamentId` IS NULL),
    CONSTRAINT `FK_SupportContactGrants_Users_CustomerId` FOREIGN KEY (`CustomerId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_SupportContactGrants_Users_GrantedByUserId` FOREIGN KEY (`GrantedByUserId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_SupportContactGrants_Users_OperatorId` FOREIGN KEY (`OperatorId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_SupportContactGrants_venues_VenueId` FOREIGN KEY (`VenueId`) REFERENCES `venues` (`id`) ON DELETE RESTRICT
);

CREATE TABLE `SupportConversationEvents` (
    `Id` int NOT NULL AUTO_INCREMENT,
    `ConversationId` int NOT NULL,
    `ActorUserId` int NOT NULL,
    `EventType` varchar(30) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    `OldStatus` varchar(30) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NULL,
    `NewStatus` varchar(30) CHARACTER SET utf8mb4 COLLATE utf8mb4_bin NOT NULL,
    `OldAssigneeId` int NULL,
    `NewAssigneeId` int NULL,
    `Note` varchar(500) NULL,
    `CreatedAt` datetime(6) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_SupportConversationEvents_Conversations_ConversationId` FOREIGN KEY (`ConversationId`) REFERENCES `Conversations` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_SupportConversationEvents_Users_ActorUserId` FOREIGN KEY (`ActorUserId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT
);

CREATE INDEX `IX_Messages_ConversationId_IsDeleted_SentAt_Id` ON `Messages` (`ConversationId`, `IsDeleted`, `SentAt`, `Id`);

CREATE INDEX `IX_Conversations_AssignedStaffId_LastMessageAt_Id` ON `Conversations` (`AssignedStaffId`, `LastMessageAt`, `Id`);

CREATE INDEX `IX_Conversations_CustomerId_LastMessageAt_Id` ON `Conversations` (`CustomerId`, `LastMessageAt`, `Id`);

CREATE INDEX `IX_Conversations_InitiatedByUserId` ON `Conversations` (`InitiatedByUserId`);

CREATE INDEX `IX_Conversations_Status_LastMessageAt_Id` ON `Conversations` (`Status`, `LastMessageAt`, `Id`);

CREATE INDEX `IX_Conversations_TournamentId` ON `Conversations` (`TournamentId`);

CREATE INDEX `IX_Conversations_VenueId` ON `Conversations` (`VenueId`);

ALTER TABLE `Conversations` ADD CONSTRAINT `CK_Conversations_SupportScope` CHECK (`VenueId` IS NULL OR `TournamentId` IS NULL);

CREATE INDEX `IX_SupportContactGrants_CustomerId` ON `SupportContactGrants` (`CustomerId`);

CREATE INDEX `IX_SupportContactGrants_GrantedByUserId` ON `SupportContactGrants` (`GrantedByUserId`);

CREATE UNIQUE INDEX `IX_SupportContactGrants_OperatorId_CustomerId` ON `SupportContactGrants` (`OperatorId`, `CustomerId`);

CREATE INDEX `IX_SupportContactGrants_TournamentId` ON `SupportContactGrants` (`TournamentId`);

CREATE INDEX `IX_SupportContactGrants_VenueId` ON `SupportContactGrants` (`VenueId`);

CREATE INDEX `IX_SupportConversationEvents_ActorUserId` ON `SupportConversationEvents` (`ActorUserId`);

CREATE INDEX `IX_SupportConversationEvents_ConversationId_Id` ON `SupportConversationEvents` (`ConversationId`, `Id`);

ALTER TABLE `Conversations` ADD CONSTRAINT `FK_Conversations_Users_InitiatedByUserId` FOREIGN KEY (`InitiatedByUserId`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT;

ALTER TABLE `Conversations` ADD CONSTRAINT `FK_Conversations_venues_VenueId` FOREIGN KEY (`VenueId`) REFERENCES `venues` (`id`) ON DELETE RESTRICT;

ALTER TABLE `Conversations` ADD CONSTRAINT `FK_Conversations_tournaments_TournamentId` FOREIGN KEY (`TournamentId`) REFERENCES `tournaments` (`id`) ON DELETE RESTRICT;

ALTER TABLE `SupportContactGrants` ADD CONSTRAINT `FK_SupportContactGrants_tournaments_TournamentId` FOREIGN KEY (`TournamentId`) REFERENCES `tournaments` (`id`) ON DELETE RESTRICT;

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261126085235_AddSupportPolicyB', '10.0.11');

COMMIT;
