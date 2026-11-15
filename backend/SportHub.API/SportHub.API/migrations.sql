CREATE TABLE IF NOT EXISTS `__EFMigrationsHistory` (
    `MigrationId` varchar(150) NOT NULL,
    `ProductVersion` varchar(32) NOT NULL,
    PRIMARY KEY (`MigrationId`)
);

START TRANSACTION;
IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260907092958_InitialCreate')
BEGIN
    CREATE TABLE `Roles` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `Name` longtext NOT NULL,
        `Description` longtext NULL,
        `CreatedAt` datetime(6) NOT NULL,
        PRIMARY KEY (`Id`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260907092958_InitialCreate')
BEGIN
    INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
    VALUES ('20260907092958_InitialCreate', '10.0.11');
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260908151120_AddVenueCourtSchedule')
BEGIN
    CREATE TABLE `time_slots` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `StartTime` time(6) NOT NULL,
        `EndTime` time(6) NOT NULL,
        `IsActive` tinyint(1) NOT NULL,
        PRIMARY KEY (`Id`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260908151120_AddVenueCourtSchedule')
BEGIN
    CREATE TABLE `venues` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `OwnerId` int NOT NULL,
        `Name` varchar(200) NOT NULL,
        `Address` varchar(500) NOT NULL,
        `City` varchar(50) NULL,
        `District` varchar(50) NULL,
        `Description` varchar(500) NULL,
        `ImageUrl` varchar(500) NULL,
        `PhoneNumber` varchar(20) NULL,
        `IsActive` tinyint(1) NOT NULL,
        `CreatedAt` datetime(6) NOT NULL,
        `UpdatedAt` datetime(6) NULL,
        PRIMARY KEY (`Id`)
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260908151120_AddVenueCourtSchedule')
BEGIN
    CREATE TABLE `courts` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `VenueId` int NOT NULL,
        `SportId` int NOT NULL,
        `Name` varchar(150) NOT NULL,
        `Description` varchar(500) NULL,
        `ImageUrl` varchar(500) NULL,
        `IsActive` tinyint(1) NOT NULL,
        `CreatedAt` datetime(6) NOT NULL,
        PRIMARY KEY (`Id`),
        CONSTRAINT `FK_courts_venues_VenueId` FOREIGN KEY (`VenueId`) REFERENCES `venues` (`Id`) ON DELETE CASCADE
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260908151120_AddVenueCourtSchedule')
BEGIN
    CREATE TABLE `court_prices` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `CourtId` int NOT NULL,
        `TimeSlotId` int NOT NULL,
        `DayOfWeek` int NULL,
        `Price` decimal(18,2) NOT NULL,
        PRIMARY KEY (`Id`),
        CONSTRAINT `FK_court_prices_courts_CourtId` FOREIGN KEY (`CourtId`) REFERENCES `courts` (`Id`) ON DELETE CASCADE,
        CONSTRAINT `FK_court_prices_time_slots_TimeSlotId` FOREIGN KEY (`TimeSlotId`) REFERENCES `time_slots` (`Id`) ON DELETE CASCADE
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260908151120_AddVenueCourtSchedule')
BEGIN
    CREATE TABLE `court_schedules` (
        `Id` int NOT NULL AUTO_INCREMENT,
        `CourtId` int NOT NULL,
        `DayOfWeek` int NOT NULL,
        `OpenTime` time(6) NOT NULL,
        `CloseTime` time(6) NOT NULL,
        `IsClosed` tinyint(1) NOT NULL,
        PRIMARY KEY (`Id`),
        CONSTRAINT `FK_court_schedules_courts_CourtId` FOREIGN KEY (`CourtId`) REFERENCES `courts` (`Id`) ON DELETE CASCADE
    );
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260908151120_AddVenueCourtSchedule')
BEGIN
    CREATE INDEX `IX_court_prices_CourtId` ON `court_prices` (`CourtId`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260908151120_AddVenueCourtSchedule')
BEGIN
    CREATE INDEX `IX_court_prices_TimeSlotId` ON `court_prices` (`TimeSlotId`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260908151120_AddVenueCourtSchedule')
BEGIN
    CREATE INDEX `IX_court_schedules_CourtId` ON `court_schedules` (`CourtId`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260908151120_AddVenueCourtSchedule')
BEGIN
    CREATE INDEX `IX_courts_VenueId` ON `courts` (`VenueId`);
END;

IF NOT EXISTS(SELECT * FROM `__EFMigrationsHistory` WHERE `MigrationId` = '20260908151120_AddVenueCourtSchedule')
BEGIN
    INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
    VALUES ('20260908151120_AddVenueCourtSchedule', '10.0.11');
END;

COMMIT;

