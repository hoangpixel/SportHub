USE `sporthub_db`;

CREATE TABLE `venues` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `owner_id` INT NOT NULL,
  `name` VARCHAR(200) NOT NULL,
  `description` TEXT NULL,
  `image_url` VARCHAR(500) NULL,
  `address` VARCHAR(255) NOT NULL,
  `ward` VARCHAR(100) NULL,
  `district` VARCHAR(100) NULL,
  `city` VARCHAR(100) NULL,
  `latitude` DECIMAL(10,7) NULL,
  `longitude` DECIMAL(10,7) NULL,
  `phone` VARCHAR(20) NULL,
  `open_time` TIME NULL,
  `close_time` TIME NULL,
  `status` VARCHAR(30) NULL DEFAULT 'ACTIVE',
  `created_at` DATETIME NULL,
  `updated_at` DATETIME NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `courts` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `venue_id` INT NOT NULL,
  `sport_id` INT NOT NULL,
  `name` VARCHAR(150) NOT NULL,
  `description` TEXT NULL,
  `image_url` VARCHAR(500) NULL,
  `court_type` VARCHAR(100) NULL,
  `capacity` INT NULL,
  `status` VARCHAR(30) NULL DEFAULT 'AVAILABLE',
  `created_at` DATETIME NULL,
  `updated_at` DATETIME NULL,
  KEY `ix_courts_1` (`venue_id`),
  KEY `ix_courts_2` (`sport_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `court_schedules` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `court_id` INT NOT NULL,
  `day_of_week` INT NOT NULL,
  `open_time` TIME NOT NULL,
  `close_time` TIME NOT NULL,
  `is_active` BOOLEAN NULL DEFAULT true,
  `created_at` DATETIME NULL,
  `updated_at` DATETIME NULL,
  UNIQUE KEY `uq_court_schedules_1` (`court_id`, `day_of_week`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `time_slots` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `start_time` TIME NOT NULL,
  `end_time` TIME NOT NULL,
  `status` VARCHAR(30) NULL DEFAULT 'ACTIVE',
  UNIQUE KEY `uq_time_slots_1` (`start_time`, `end_time`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `court_prices` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `court_id` INT NOT NULL,
  `time_slot_id` INT NOT NULL,
  `day_of_week` INT NULL,
  `price` DECIMAL(12,2) NOT NULL,
  `effective_from` DATE NULL,
  `effective_to` DATE NULL,
  `status` VARCHAR(30) NULL DEFAULT 'ACTIVE',
  `created_at` DATETIME NULL,
  `updated_at` DATETIME NULL,
  KEY `ix_court_prices_1` (`court_id`),
  KEY `ix_court_prices_2` (`time_slot_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `bookings` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `user_id` INT NOT NULL,
  `voucher_id` INT NULL,
  `booking_code` VARCHAR(50) NOT NULL,
  `booking_date` DATE NOT NULL,
  `subtotal` DECIMAL(12,2) NOT NULL,
  `discount_amount` DECIMAL(12,2) NULL DEFAULT 0,
  `total_amount` DECIMAL(12,2) NOT NULL,
  `status` VARCHAR(30) NOT NULL DEFAULT 'PENDING',
  `booking_type` VARCHAR(30) NOT NULL DEFAULT 'PRIVATE',
  `min_players` INT NULL,
  `max_players` INT NULL,
  `join_deadline` DATETIME NULL,
  `open_play_title` VARCHAR(100) NULL,
  `open_play_level` VARCHAR(30) NULL,
  `note` VARCHAR(500) NULL,
  `created_at` DATETIME NOT NULL,
  `updated_at` DATETIME NULL,
  KEY `ix_bookings_1` (`user_id`),
  KEY `ix_bookings_2` (`booking_date`),
  KEY `ix_bookings_3` (`status`),
  UNIQUE KEY `uq_bookings_4` (`booking_code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `booking_details` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `booking_id` INT NOT NULL,
  `court_id` INT NOT NULL,
  `time_slot_id` INT NOT NULL,
  `booking_date` DATE NOT NULL,
  `unit_price` DECIMAL(12,2) NOT NULL,
  `created_at` DATETIME NULL,
  KEY `ix_booking_details_1` (`court_id`, `booking_date`, `time_slot_id`),
  KEY `ix_booking_details_2` (`booking_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `booking_participants` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `booking_id` INT NOT NULL,
  `user_id` INT NULL,
  `guest_name` VARCHAR(150) NULL,
  `guest_phone` VARCHAR(20) NULL,
  `added_by_user_id` INT NULL,
  `status` VARCHAR(30) NOT NULL DEFAULT 'JOINED',
  `joined_at` DATETIME(6) NOT NULL,
  `left_at` DATETIME(6) NULL,
  UNIQUE KEY `uq_booking_participants_1` (`booking_id`, `user_id`),
  KEY `ix_booking_participants_2` (`booking_id`),
  KEY `ix_booking_participants_3` (`user_id`),
  KEY `ix_booking_participants_4` (`status`),
  KEY `ix_booking_participants_added_by_user_id` (`added_by_user_id`),
  CONSTRAINT `ck_booking_participants_identity` CHECK (
    (`user_id` IS NOT NULL AND `guest_name` IS NULL AND `guest_phone` IS NULL)
    OR (`user_id` IS NULL AND `guest_name` IS NOT NULL AND `guest_phone` IS NOT NULL AND `added_by_user_id` IS NOT NULL)
  )
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `payments` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `booking_id` INT NOT NULL,
  `user_id` INT NOT NULL,
  `payment_method` VARCHAR(50) NOT NULL,
  `transaction_code` VARCHAR(100) NULL,
  `amount` DECIMAL(12,2) NOT NULL,
  `status` VARCHAR(30) NULL DEFAULT 'PENDING',
  `paid_at` DATETIME NULL,
  `created_at` DATETIME NOT NULL,
  `updated_at` DATETIME NULL,
  KEY `ix_payments_1` (`booking_id`),
  KEY `ix_payments_2` (`user_id`),
  KEY `ix_payments_3` (`status`),
  UNIQUE KEY `uq_payments_4` (`transaction_code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `vouchers` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `created_by` INT NULL,
  `code` VARCHAR(50) NOT NULL,
  `name` VARCHAR(150) NULL,
  `description` VARCHAR(500) NULL,
  `discount_type` VARCHAR(30) NOT NULL,
  `discount_value` DECIMAL(12,2) NOT NULL,
  `min_order_amount` DECIMAL(12,2) NULL DEFAULT 0,
  `max_discount_amount` DECIMAL(12,2) NULL,
  `start_at` DATETIME NOT NULL,
  `end_at` DATETIME NOT NULL,
  `usage_limit` INT NULL,
  `per_user_limit` INT NULL DEFAULT 1,
  `status` VARCHAR(30) NULL DEFAULT 'ACTIVE',
  `created_at` DATETIME NULL,
  `updated_at` DATETIME NULL,
  UNIQUE KEY `uq_vouchers_1` (`code`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `voucher_usages` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `voucher_id` INT NOT NULL,
  `user_id` INT NOT NULL,
  `booking_id` INT NOT NULL,
  `discount_amount` DECIMAL(12,2) NOT NULL,
  `used_at` DATETIME NOT NULL,
  UNIQUE KEY `uq_voucher_usages_1` (`voucher_id`, `user_id`, `booking_id`),
  KEY `ix_voucher_usages_2` (`user_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `reviews` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `user_id` INT NOT NULL,
  `court_id` INT NOT NULL,
  `booking_id` INT NOT NULL,
  `rating` INT NOT NULL,
  `comment` TEXT NULL,
  `status` VARCHAR(30) NULL DEFAULT 'VISIBLE',
  `created_at` DATETIME NOT NULL,
  `updated_at` DATETIME NULL,
  UNIQUE KEY `uq_reviews_1` (`booking_id`),
  KEY `ix_reviews_2` (`court_id`),
  KEY `ix_reviews_3` (`user_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `teams` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `owner_user_id` INT NOT NULL,
  `sport_id` INT NOT NULL,
  `name` VARCHAR(150) NOT NULL,
  `description` TEXT NULL,
  `logo_url` VARCHAR(500) NULL,
  `status` VARCHAR(30) NULL DEFAULT 'ACTIVE',
  `created_at` DATETIME NULL,
  `updated_at` DATETIME NULL,
  KEY `ix_teams_1` (`owner_user_id`),
  KEY `ix_teams_2` (`sport_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `team_members` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `team_id` INT NOT NULL,
  `user_id` INT NOT NULL,
  `team_role` VARCHAR(50) NULL DEFAULT 'MEMBER',
  `status` VARCHAR(30) NULL DEFAULT 'ACTIVE',
  `joined_at` DATETIME NULL,
  UNIQUE KEY `uq_team_members_1` (`team_id`, `user_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `tournaments` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `sport_id` INT NOT NULL,
  `venue_id` INT NULL,
  `created_by` INT NOT NULL,
  `name` VARCHAR(200) NOT NULL,
  `description` TEXT NULL,
  `start_date` DATE NOT NULL,
  `end_date` DATE NOT NULL,
  `registration_start` DATE NULL,
  `registration_end` DATE NULL,
  `max_teams` INT NULL,
  `entry_fee` DECIMAL(12,2) NULL DEFAULT 0,
  `bracket_type` VARCHAR(30) NOT NULL DEFAULT 'SINGLE_ELIMINATION',
  `auto_generate_bracket` BOOLEAN NOT NULL DEFAULT true,
  `match_duration_minutes` INT NULL,
  `break_duration_minutes` INT NOT NULL DEFAULT 5,
  `is_ranked` BOOLEAN NOT NULL DEFAULT true,
  `min_rating_points` INT NULL,
  `max_rating_points` INT NULL,
  `rank_eligibility_rule` VARCHAR(30) NOT NULL DEFAULT 'ALL_MEMBERS',
  `status` VARCHAR(30) NULL DEFAULT 'UPCOMING',
  `created_at` DATETIME NULL,
  `updated_at` DATETIME NULL,
  KEY `ix_tournaments_1` (`sport_id`),
  KEY `ix_tournaments_2` (`venue_id`),
  KEY `ix_tournaments_3` (`status`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `tournament_teams` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `tournament_id` INT NOT NULL,
  `team_id` INT NOT NULL,
  `registration_status` VARCHAR(30) NULL DEFAULT 'PENDING',
  `seed_number` INT NULL,
  `registered_at` DATETIME NULL,
  UNIQUE KEY `uq_tournament_teams_1` (`tournament_id`, `team_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `tournament_team_members` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `tournament_team_id` INT NOT NULL,
  `user_id` INT NOT NULL,
  `rating_points_snapshot` INT NOT NULL,
  `rank_tier_snapshot` VARCHAR(30) NOT NULL,
  `registered_at` DATETIME NOT NULL,
  UNIQUE KEY `uq_tournament_team_members_1` (`tournament_team_id`, `user_id`),
  KEY `ix_tournament_team_members_2` (`user_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `tournament_rounds` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `tournament_id` INT NOT NULL,
  `round_number` INT NOT NULL,
  `name` VARCHAR(100) NULL,
  `status` VARCHAR(30) NULL DEFAULT 'PENDING',
  `start_date` DATE NULL,
  `end_date` DATE NULL,
  `created_at` DATETIME NULL,
  UNIQUE KEY `uq_tournament_rounds_1` (`tournament_id`, `round_number`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `matches` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `tournament_id` INT NOT NULL,
  `round_id` INT NOT NULL,
  `court_id` INT NULL,
  `tournament_team1_id` INT NULL,
  `tournament_team2_id` INT NULL,
  `match_number` INT NOT NULL,
  `scheduled_start_at` DATETIME NULL,
  `scheduled_end_at` DATETIME NULL,
  `actual_start_at` DATETIME NULL,
  `actual_end_at` DATETIME NULL,
  `team1_score` INT NULL DEFAULT 0,
  `team2_score` INT NULL DEFAULT 0,
  `winner_tournament_team_id` INT NULL,
  `next_match_id` INT NULL,
  `next_match_slot` VARCHAR(20) NULL,
  `status` VARCHAR(30) NOT NULL DEFAULT 'SCHEDULED',
  `result_recorded_by` INT NULL,
  `result_recorded_at` DATETIME NULL,
  `rating_processed_at` DATETIME NULL,
  `created_at` DATETIME NULL,
  `updated_at` DATETIME NULL,
  KEY `ix_matches_1` (`court_id`, `scheduled_start_at`, `scheduled_end_at`),
  UNIQUE KEY `uq_matches_2` (`round_id`, `match_number`),
  KEY `ix_matches_3` (`tournament_id`),
  KEY `ix_matches_4` (`round_id`),
  KEY `ix_matches_5` (`tournament_team1_id`),
  KEY `ix_matches_6` (`tournament_team2_id`),
  KEY `ix_matches_7` (`winner_tournament_team_id`),
  KEY `ix_matches_8` (`next_match_id`),
  KEY `ix_matches_9` (`status`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

CREATE TABLE `match_participants` (
  `id` INT NOT NULL AUTO_INCREMENT,
  PRIMARY KEY (`id`),
  `match_id` INT NOT NULL,
  `user_id` INT NOT NULL,
  `tournament_team_id` INT NOT NULL,
  `result` VARCHAR(20) NOT NULL,
  `rating_before` INT NULL,
  `rating_change` INT NOT NULL DEFAULT 0,
  `rating_after` INT NULL,
  `rank_tier_before` VARCHAR(30) NULL,
  `rank_tier_after` VARCHAR(30) NULL,
  `created_at` DATETIME NOT NULL,
  UNIQUE KEY `uq_match_participants_1` (`match_id`, `user_id`),
  KEY `ix_match_participants_2` (`user_id`),
  KEY `ix_match_participants_3` (`tournament_team_id`),
  KEY `ix_match_participants_4` (`result`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;

ALTER TABLE `venues` ADD CONSTRAINT `fk_venues_owner_id`
  FOREIGN KEY (`owner_id`) REFERENCES `users` (`Id`);

ALTER TABLE `courts` ADD CONSTRAINT `fk_courts_venue_id`
  FOREIGN KEY (`venue_id`) REFERENCES `venues` (`id`);

ALTER TABLE `courts` ADD CONSTRAINT `fk_courts_sport_id`
  FOREIGN KEY (`sport_id`) REFERENCES `sports` (`Id`);

ALTER TABLE `court_schedules` ADD CONSTRAINT `fk_court_schedules_court_id`
  FOREIGN KEY (`court_id`) REFERENCES `courts` (`id`);

ALTER TABLE `court_prices` ADD CONSTRAINT `fk_court_prices_court_id`
  FOREIGN KEY (`court_id`) REFERENCES `courts` (`id`);

ALTER TABLE `court_prices` ADD CONSTRAINT `fk_court_prices_time_slot_id`
  FOREIGN KEY (`time_slot_id`) REFERENCES `time_slots` (`id`);

ALTER TABLE `bookings` ADD CONSTRAINT `fk_bookings_user_id`
  FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`);

ALTER TABLE `bookings` ADD CONSTRAINT `fk_bookings_voucher_id`
  FOREIGN KEY (`voucher_id`) REFERENCES `vouchers` (`id`);

ALTER TABLE `booking_details` ADD CONSTRAINT `fk_booking_details_booking_id`
  FOREIGN KEY (`booking_id`) REFERENCES `bookings` (`id`);

ALTER TABLE `booking_details` ADD CONSTRAINT `fk_booking_details_court_id`
  FOREIGN KEY (`court_id`) REFERENCES `courts` (`id`);

ALTER TABLE `booking_details` ADD CONSTRAINT `fk_booking_details_time_slot_id`
  FOREIGN KEY (`time_slot_id`) REFERENCES `time_slots` (`id`);

ALTER TABLE `booking_participants` ADD CONSTRAINT `fk_booking_participants_booking_id`
  FOREIGN KEY (`booking_id`) REFERENCES `bookings` (`id`) ON DELETE RESTRICT;

ALTER TABLE `booking_participants` ADD CONSTRAINT `fk_booking_participants_user_id`
  FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`) ON DELETE RESTRICT;

ALTER TABLE `booking_participants` ADD CONSTRAINT `fk_booking_participants_added_by_user_id`
  FOREIGN KEY (`added_by_user_id`) REFERENCES `users` (`Id`) ON DELETE RESTRICT;

ALTER TABLE `payments` ADD CONSTRAINT `fk_payments_booking_id`
  FOREIGN KEY (`booking_id`) REFERENCES `bookings` (`id`);

ALTER TABLE `payments` ADD CONSTRAINT `fk_payments_user_id`
  FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`);

ALTER TABLE `vouchers` ADD CONSTRAINT `fk_vouchers_created_by`
  FOREIGN KEY (`created_by`) REFERENCES `users` (`Id`);

ALTER TABLE `voucher_usages` ADD CONSTRAINT `fk_voucher_usages_voucher_id`
  FOREIGN KEY (`voucher_id`) REFERENCES `vouchers` (`id`);

ALTER TABLE `voucher_usages` ADD CONSTRAINT `fk_voucher_usages_user_id`
  FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`);

ALTER TABLE `voucher_usages` ADD CONSTRAINT `fk_voucher_usages_booking_id`
  FOREIGN KEY (`booking_id`) REFERENCES `bookings` (`id`);

ALTER TABLE `reviews` ADD CONSTRAINT `fk_reviews_user_id`
  FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`);

ALTER TABLE `reviews` ADD CONSTRAINT `fk_reviews_court_id`
  FOREIGN KEY (`court_id`) REFERENCES `courts` (`id`);

ALTER TABLE `reviews` ADD CONSTRAINT `fk_reviews_booking_id`
  FOREIGN KEY (`booking_id`) REFERENCES `bookings` (`id`);

ALTER TABLE `teams` ADD CONSTRAINT `fk_teams_owner_user_id`
  FOREIGN KEY (`owner_user_id`) REFERENCES `users` (`Id`);

ALTER TABLE `teams` ADD CONSTRAINT `fk_teams_sport_id`
  FOREIGN KEY (`sport_id`) REFERENCES `sports` (`Id`);

ALTER TABLE `team_members` ADD CONSTRAINT `fk_team_members_team_id`
  FOREIGN KEY (`team_id`) REFERENCES `teams` (`id`);

ALTER TABLE `team_members` ADD CONSTRAINT `fk_team_members_user_id`
  FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`);

ALTER TABLE `tournaments` ADD CONSTRAINT `fk_tournaments_sport_id`
  FOREIGN KEY (`sport_id`) REFERENCES `sports` (`Id`);

ALTER TABLE `tournaments` ADD CONSTRAINT `fk_tournaments_venue_id`
  FOREIGN KEY (`venue_id`) REFERENCES `venues` (`id`);

ALTER TABLE `tournaments` ADD CONSTRAINT `fk_tournaments_created_by`
  FOREIGN KEY (`created_by`) REFERENCES `users` (`Id`);

ALTER TABLE `tournament_teams` ADD CONSTRAINT `fk_tournament_teams_tournament_id`
  FOREIGN KEY (`tournament_id`) REFERENCES `tournaments` (`id`);

ALTER TABLE `tournament_teams` ADD CONSTRAINT `fk_tournament_teams_team_id`
  FOREIGN KEY (`team_id`) REFERENCES `teams` (`id`);

ALTER TABLE `tournament_team_members` ADD CONSTRAINT `fk_tournament_team_members_tournament_team_id`
  FOREIGN KEY (`tournament_team_id`) REFERENCES `tournament_teams` (`id`);

ALTER TABLE `tournament_team_members` ADD CONSTRAINT `fk_tournament_team_members_user_id`
  FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`);

ALTER TABLE `tournament_rounds` ADD CONSTRAINT `fk_tournament_rounds_tournament_id`
  FOREIGN KEY (`tournament_id`) REFERENCES `tournaments` (`id`);

ALTER TABLE `matches` ADD CONSTRAINT `fk_matches_tournament_id`
  FOREIGN KEY (`tournament_id`) REFERENCES `tournaments` (`id`);

ALTER TABLE `matches` ADD CONSTRAINT `fk_matches_round_id`
  FOREIGN KEY (`round_id`) REFERENCES `tournament_rounds` (`id`);

ALTER TABLE `matches` ADD CONSTRAINT `fk_matches_court_id`
  FOREIGN KEY (`court_id`) REFERENCES `courts` (`id`);

ALTER TABLE `matches` ADD CONSTRAINT `fk_matches_tournament_team1_id`
  FOREIGN KEY (`tournament_team1_id`) REFERENCES `tournament_teams` (`id`);

ALTER TABLE `matches` ADD CONSTRAINT `fk_matches_tournament_team2_id`
  FOREIGN KEY (`tournament_team2_id`) REFERENCES `tournament_teams` (`id`);

ALTER TABLE `matches` ADD CONSTRAINT `fk_matches_winner_tournament_team_id`
  FOREIGN KEY (`winner_tournament_team_id`) REFERENCES `tournament_teams` (`id`);

ALTER TABLE `matches` ADD CONSTRAINT `fk_matches_next_match_id`
  FOREIGN KEY (`next_match_id`) REFERENCES `matches` (`id`);

ALTER TABLE `matches` ADD CONSTRAINT `fk_matches_result_recorded_by`
  FOREIGN KEY (`result_recorded_by`) REFERENCES `users` (`Id`);

ALTER TABLE `match_participants` ADD CONSTRAINT `fk_match_participants_match_id`
  FOREIGN KEY (`match_id`) REFERENCES `matches` (`id`);

ALTER TABLE `match_participants` ADD CONSTRAINT `fk_match_participants_user_id`
  FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`);

ALTER TABLE `match_participants` ADD CONSTRAINT `fk_match_participants_tournament_team_id`
  FOREIGN KEY (`tournament_team_id`) REFERENCES `tournament_teams` (`id`);
