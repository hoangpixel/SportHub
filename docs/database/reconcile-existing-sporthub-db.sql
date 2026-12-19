USE `sporthub_db`;
SET NAMES utf8mb4;

ALTER TABLE `venues`
  MODIFY `description` LONGTEXT NULL,
  MODIFY `open_time` TIME(6) NULL,
  MODIFY `close_time` TIME(6) NULL,
  MODIFY `status` VARCHAR(30) NOT NULL DEFAULT 'ACTIVE',
  MODIFY `created_at` DATETIME(6) NULL,
  MODIFY `updated_at` DATETIME(6) NULL,
  RENAME INDEX `fk_venues_owner_id` TO `IX_venues_owner_id`,
  DROP FOREIGN KEY `fk_venues_owner_id`,
  ADD CONSTRAINT `FK_venues_Users_owner_id` FOREIGN KEY (`owner_id`) REFERENCES `users` (`Id`) ON DELETE RESTRICT;

ALTER TABLE `courts`
  MODIFY `description` LONGTEXT NULL,
  MODIFY `status` VARCHAR(30) NOT NULL DEFAULT 'AVAILABLE',
  MODIFY `created_at` DATETIME(6) NULL,
  MODIFY `updated_at` DATETIME(6) NULL,
  RENAME INDEX `ix_courts_1` TO `IX_courts_venue_id`,
  RENAME INDEX `ix_courts_2` TO `IX_courts_sport_id`,
  DROP FOREIGN KEY `fk_courts_sport_id`,
  DROP FOREIGN KEY `fk_courts_venue_id`,
  ADD CONSTRAINT `FK_courts_Sports_sport_id` FOREIGN KEY (`sport_id`) REFERENCES `sports` (`Id`) ON DELETE RESTRICT,
  ADD CONSTRAINT `FK_courts_venues_venue_id` FOREIGN KEY (`venue_id`) REFERENCES `venues` (`id`) ON DELETE CASCADE;

ALTER TABLE `court_schedules`
  MODIFY `open_time` TIME(6) NOT NULL,
  MODIFY `close_time` TIME(6) NOT NULL,
  MODIFY `is_active` BOOLEAN NOT NULL DEFAULT TRUE,
  MODIFY `created_at` DATETIME(6) NULL,
  MODIFY `updated_at` DATETIME(6) NULL,
  RENAME INDEX `uq_court_schedules_1` TO `IX_court_schedules_court_id_day_of_week`,
  DROP FOREIGN KEY `fk_court_schedules_court_id`,
  ADD CONSTRAINT `FK_court_schedules_courts_court_id` FOREIGN KEY (`court_id`) REFERENCES `courts` (`id`) ON DELETE CASCADE;

ALTER TABLE `time_slots`
  MODIFY `start_time` TIME(6) NOT NULL,
  MODIFY `end_time` TIME(6) NOT NULL,
  MODIFY `status` VARCHAR(30) NOT NULL DEFAULT 'ACTIVE',
  RENAME INDEX `uq_time_slots_1` TO `IX_time_slots_start_time_end_time`;

ALTER TABLE `court_prices`
  MODIFY `status` VARCHAR(30) NOT NULL DEFAULT 'ACTIVE',
  MODIFY `created_at` DATETIME(6) NULL,
  MODIFY `updated_at` DATETIME(6) NULL,
  RENAME INDEX `ix_court_prices_1` TO `IX_court_prices_court_id`,
  RENAME INDEX `ix_court_prices_2` TO `IX_court_prices_time_slot_id`,
  DROP FOREIGN KEY `fk_court_prices_court_id`,
  DROP FOREIGN KEY `fk_court_prices_time_slot_id`,
  ADD CONSTRAINT `FK_court_prices_courts_court_id` FOREIGN KEY (`court_id`) REFERENCES `courts` (`id`) ON DELETE CASCADE,
  ADD CONSTRAINT `FK_court_prices_time_slots_time_slot_id` FOREIGN KEY (`time_slot_id`) REFERENCES `time_slots` (`id`) ON DELETE CASCADE;

ALTER TABLE `users` MODIFY `Status` INT NOT NULL DEFAULT 0;
ALTER TABLE `sports` MODIFY `Status` LONGTEXT NOT NULL DEFAULT ('ACTIVE');
