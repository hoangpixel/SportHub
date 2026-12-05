
/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!50503 SET NAMES utf8mb4 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_UNIQUE_CHECKS=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0 */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*!40111 SET @OLD_SQL_NOTES=@@SQL_NOTES, SQL_NOTES=0 */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `bookings` (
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
  `open_play_title` varchar(100) DEFAULT NULL,
  `open_play_level` varchar(30) DEFAULT NULL,
  `note` varchar(500) DEFAULT NULL,
  `created_at` datetime NOT NULL,
  `updated_at` datetime DEFAULT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_bookings_4` (`booking_code`),
  KEY `ix_bookings_1` (`user_id`),
  KEY `ix_bookings_2` (`booking_date`),
  KEY `ix_bookings_3` (`status`),
  KEY `fk_bookings_voucher_id` (`voucher_id`),
  CONSTRAINT `fk_bookings_user_id` FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`),
  CONSTRAINT `fk_bookings_voucher_id` FOREIGN KEY (`voucher_id`) REFERENCES `vouchers` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `booking_details` (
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
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE IF NOT EXISTS `booking_participants` (
  `id` int NOT NULL AUTO_INCREMENT,
  `booking_id` int NOT NULL,
  `user_id` int DEFAULT NULL,
  `guest_name` varchar(150) DEFAULT NULL,
  `guest_phone` varchar(20) DEFAULT NULL,
  `added_by_user_id` int DEFAULT NULL,
  `status` varchar(30) NOT NULL DEFAULT 'JOINED',
  `joined_at` datetime(6) NOT NULL,
  `left_at` datetime(6) DEFAULT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_booking_participants_1` (`booking_id`,`user_id`),
  KEY `ix_booking_participants_2` (`booking_id`),
  KEY `ix_booking_participants_3` (`user_id`),
  KEY `ix_booking_participants_4` (`status`),
  KEY `ix_booking_participants_added_by_user_id` (`added_by_user_id`),
  CONSTRAINT `fk_booking_participants_booking_id` FOREIGN KEY (`booking_id`) REFERENCES `bookings` (`id`) ON DELETE RESTRICT,
  CONSTRAINT `fk_booking_participants_user_id` FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `fk_booking_participants_added_by_user_id` FOREIGN KEY (`added_by_user_id`) REFERENCES `users` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `ck_booking_participants_identity` CHECK (
    (`user_id` IS NOT NULL AND `guest_name` IS NULL AND `guest_phone` IS NULL)
    OR (`user_id` IS NULL AND `guest_name` IS NOT NULL AND `guest_phone` IS NOT NULL AND `added_by_user_id` IS NOT NULL)
  )
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `payments` (
  `id` int NOT NULL AUTO_INCREMENT,
  `booking_id` int NOT NULL,
  `user_id` int NOT NULL,
  `payment_method` varchar(50) NOT NULL,
  `transaction_code` varchar(100) DEFAULT NULL,
  `amount` decimal(12,2) NOT NULL,
  `status` varchar(30) DEFAULT 'PENDING',
  `paid_at` datetime DEFAULT NULL,
  `created_at` datetime NOT NULL,
  `updated_at` datetime DEFAULT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_payments_4` (`transaction_code`),
  KEY `ix_payments_1` (`booking_id`),
  KEY `ix_payments_2` (`user_id`),
  KEY `ix_payments_3` (`status`),
  CONSTRAINT `fk_payments_booking_id` FOREIGN KEY (`booking_id`) REFERENCES `bookings` (`id`),
  CONSTRAINT `fk_payments_user_id` FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `reviews` (
  `id` int NOT NULL AUTO_INCREMENT,
  `user_id` int NOT NULL,
  `court_id` int NOT NULL,
  `booking_id` int NOT NULL,
  `rating` int NOT NULL,
  `comment` text,
  `status` varchar(30) DEFAULT 'VISIBLE',
  `created_at` datetime NOT NULL,
  `updated_at` datetime DEFAULT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_reviews_1` (`booking_id`),
  KEY `ix_reviews_2` (`court_id`),
  KEY `ix_reviews_3` (`user_id`),
  CONSTRAINT `fk_reviews_booking_id` FOREIGN KEY (`booking_id`) REFERENCES `bookings` (`id`),
  CONSTRAINT `fk_reviews_court_id` FOREIGN KEY (`court_id`) REFERENCES `courts` (`id`),
  CONSTRAINT `fk_reviews_user_id` FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `teams` (
  `id` int NOT NULL AUTO_INCREMENT,
  `owner_user_id` int NOT NULL,
  `sport_id` int NOT NULL,
  `name` varchar(150) NOT NULL,
  `description` text,
  `logo_url` varchar(500) DEFAULT NULL,
  `status` varchar(30) DEFAULT 'ACTIVE',
  `created_at` datetime DEFAULT NULL,
  `updated_at` datetime DEFAULT NULL,
  PRIMARY KEY (`id`),
  KEY `ix_teams_1` (`owner_user_id`),
  KEY `ix_teams_2` (`sport_id`),
  CONSTRAINT `fk_teams_owner_user_id` FOREIGN KEY (`owner_user_id`) REFERENCES `users` (`Id`),
  CONSTRAINT `fk_teams_sport_id` FOREIGN KEY (`sport_id`) REFERENCES `sports` (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `team_members` (
  `id` int NOT NULL AUTO_INCREMENT,
  `team_id` int NOT NULL,
  `user_id` int NOT NULL,
  `team_role` varchar(50) DEFAULT 'MEMBER',
  `status` varchar(30) DEFAULT 'ACTIVE',
  `joined_at` datetime DEFAULT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_team_members_1` (`team_id`,`user_id`),
  KEY `fk_team_members_user_id` (`user_id`),
  CONSTRAINT `fk_team_members_team_id` FOREIGN KEY (`team_id`) REFERENCES `teams` (`id`),
  CONSTRAINT `fk_team_members_user_id` FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `tournaments` (
  `id` int NOT NULL AUTO_INCREMENT,
  `sport_id` int NOT NULL,
  `venue_id` int DEFAULT NULL,
  `created_by` int NOT NULL,
  `name` varchar(200) NOT NULL,
  `description` text,
  `start_date` date NOT NULL,
  `end_date` date NOT NULL,
  `registration_start` date DEFAULT NULL,
  `registration_end` date DEFAULT NULL,
  `max_teams` int DEFAULT NULL,
  `entry_fee` decimal(12,2) DEFAULT '0.00',
  `bracket_type` varchar(30) NOT NULL DEFAULT 'SINGLE_ELIMINATION',
  `auto_generate_bracket` tinyint(1) NOT NULL DEFAULT '1',
  `match_duration_minutes` int DEFAULT NULL,
  `break_duration_minutes` int NOT NULL DEFAULT '5',
  `is_ranked` tinyint(1) NOT NULL DEFAULT '1',
  `min_rating_points` int DEFAULT NULL,
  `max_rating_points` int DEFAULT NULL,
  `rank_eligibility_rule` varchar(30) NOT NULL DEFAULT 'ALL_MEMBERS',
  `status` varchar(30) DEFAULT 'UPCOMING',
  `created_at` datetime DEFAULT NULL,
  `updated_at` datetime DEFAULT NULL,
  PRIMARY KEY (`id`),
  KEY `ix_tournaments_1` (`sport_id`),
  KEY `ix_tournaments_2` (`venue_id`),
  KEY `ix_tournaments_3` (`status`),
  KEY `fk_tournaments_created_by` (`created_by`),
  CONSTRAINT `fk_tournaments_created_by` FOREIGN KEY (`created_by`) REFERENCES `users` (`Id`),
  CONSTRAINT `fk_tournaments_sport_id` FOREIGN KEY (`sport_id`) REFERENCES `sports` (`Id`),
  CONSTRAINT `fk_tournaments_venue_id` FOREIGN KEY (`venue_id`) REFERENCES `venues` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `tournament_rounds` (
  `id` int NOT NULL AUTO_INCREMENT,
  `tournament_id` int NOT NULL,
  `round_number` int NOT NULL,
  `name` varchar(100) DEFAULT NULL,
  `status` varchar(30) DEFAULT 'PENDING',
  `start_date` date DEFAULT NULL,
  `end_date` date DEFAULT NULL,
  `created_at` datetime DEFAULT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_tournament_rounds_1` (`tournament_id`,`round_number`),
  CONSTRAINT `fk_tournament_rounds_tournament_id` FOREIGN KEY (`tournament_id`) REFERENCES `tournaments` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `tournament_teams` (
  `id` int NOT NULL AUTO_INCREMENT,
  `tournament_id` int NOT NULL,
  `team_id` int NOT NULL,
  `registration_status` varchar(30) DEFAULT 'PENDING',
  `seed_number` int DEFAULT NULL,
  `registered_at` datetime DEFAULT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_tournament_teams_1` (`tournament_id`,`team_id`),
  KEY `fk_tournament_teams_team_id` (`team_id`),
  CONSTRAINT `fk_tournament_teams_team_id` FOREIGN KEY (`team_id`) REFERENCES `teams` (`id`),
  CONSTRAINT `fk_tournament_teams_tournament_id` FOREIGN KEY (`tournament_id`) REFERENCES `tournaments` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `tournament_team_members` (
  `id` int NOT NULL AUTO_INCREMENT,
  `tournament_team_id` int NOT NULL,
  `user_id` int NOT NULL,
  `rating_points_snapshot` int NOT NULL,
  `rank_tier_snapshot` varchar(30) NOT NULL,
  `registered_at` datetime NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_tournament_team_members_1` (`tournament_team_id`,`user_id`),
  KEY `ix_tournament_team_members_2` (`user_id`),
  CONSTRAINT `fk_tournament_team_members_tournament_team_id` FOREIGN KEY (`tournament_team_id`) REFERENCES `tournament_teams` (`id`),
  CONSTRAINT `fk_tournament_team_members_user_id` FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `matches` (
  `id` int NOT NULL AUTO_INCREMENT,
  `tournament_id` int NOT NULL,
  `round_id` int NOT NULL,
  `court_id` int DEFAULT NULL,
  `tournament_team1_id` int DEFAULT NULL,
  `tournament_team2_id` int DEFAULT NULL,
  `match_number` int NOT NULL,
  `scheduled_start_at` datetime DEFAULT NULL,
  `scheduled_end_at` datetime DEFAULT NULL,
  `actual_start_at` datetime DEFAULT NULL,
  `actual_end_at` datetime DEFAULT NULL,
  `team1_score` int DEFAULT '0',
  `team2_score` int DEFAULT '0',
  `winner_tournament_team_id` int DEFAULT NULL,
  `next_match_id` int DEFAULT NULL,
  `next_match_slot` varchar(20) DEFAULT NULL,
  `status` varchar(30) NOT NULL DEFAULT 'SCHEDULED',
  `result_recorded_by` int DEFAULT NULL,
  `result_recorded_at` datetime DEFAULT NULL,
  `rating_processed_at` datetime DEFAULT NULL,
  `created_at` datetime DEFAULT NULL,
  `updated_at` datetime DEFAULT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_matches_2` (`round_id`,`match_number`),
  KEY `ix_matches_1` (`court_id`,`scheduled_start_at`,`scheduled_end_at`),
  KEY `ix_matches_3` (`tournament_id`),
  KEY `ix_matches_4` (`round_id`),
  KEY `ix_matches_5` (`tournament_team1_id`),
  KEY `ix_matches_6` (`tournament_team2_id`),
  KEY `ix_matches_7` (`winner_tournament_team_id`),
  KEY `ix_matches_8` (`next_match_id`),
  KEY `ix_matches_9` (`status`),
  KEY `fk_matches_result_recorded_by` (`result_recorded_by`),
  CONSTRAINT `fk_matches_court_id` FOREIGN KEY (`court_id`) REFERENCES `courts` (`id`),
  CONSTRAINT `fk_matches_next_match_id` FOREIGN KEY (`next_match_id`) REFERENCES `matches` (`id`),
  CONSTRAINT `fk_matches_result_recorded_by` FOREIGN KEY (`result_recorded_by`) REFERENCES `users` (`Id`),
  CONSTRAINT `fk_matches_round_id` FOREIGN KEY (`round_id`) REFERENCES `tournament_rounds` (`id`),
  CONSTRAINT `fk_matches_tournament_id` FOREIGN KEY (`tournament_id`) REFERENCES `tournaments` (`id`),
  CONSTRAINT `fk_matches_tournament_team1_id` FOREIGN KEY (`tournament_team1_id`) REFERENCES `tournament_teams` (`id`),
  CONSTRAINT `fk_matches_tournament_team2_id` FOREIGN KEY (`tournament_team2_id`) REFERENCES `tournament_teams` (`id`),
  CONSTRAINT `fk_matches_winner_tournament_team_id` FOREIGN KEY (`winner_tournament_team_id`) REFERENCES `tournament_teams` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `match_participants` (
  `id` int NOT NULL AUTO_INCREMENT,
  `match_id` int NOT NULL,
  `user_id` int NOT NULL,
  `tournament_team_id` int NOT NULL,
  `result` varchar(20) NOT NULL,
  `rating_before` int DEFAULT NULL,
  `rating_change` int NOT NULL DEFAULT '0',
  `rating_after` int DEFAULT NULL,
  `rank_tier_before` varchar(30) DEFAULT NULL,
  `rank_tier_after` varchar(30) DEFAULT NULL,
  `created_at` datetime NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_match_participants_1` (`match_id`,`user_id`),
  KEY `ix_match_participants_2` (`user_id`),
  KEY `ix_match_participants_3` (`tournament_team_id`),
  KEY `ix_match_participants_4` (`result`),
  CONSTRAINT `fk_match_participants_match_id` FOREIGN KEY (`match_id`) REFERENCES `matches` (`id`),
  CONSTRAINT `fk_match_participants_tournament_team_id` FOREIGN KEY (`tournament_team_id`) REFERENCES `tournament_teams` (`id`),
  CONSTRAINT `fk_match_participants_user_id` FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `vouchers` (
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
  CONSTRAINT `fk_vouchers_created_by` FOREIGN KEY (`created_by`) REFERENCES `users` (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `voucher_usages` (
  `id` int NOT NULL AUTO_INCREMENT,
  `voucher_id` int NOT NULL,
  `user_id` int NOT NULL,
  `booking_id` int NOT NULL,
  `discount_amount` decimal(12,2) NOT NULL,
  `used_at` datetime NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_voucher_usages_1` (`voucher_id`,`user_id`,`booking_id`),
  KEY `ix_voucher_usages_2` (`user_id`),
  KEY `fk_voucher_usages_booking_id` (`booking_id`),
  CONSTRAINT `fk_voucher_usages_booking_id` FOREIGN KEY (`booking_id`) REFERENCES `bookings` (`id`),
  CONSTRAINT `fk_voucher_usages_user_id` FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`),
  CONSTRAINT `fk_voucher_usages_voucher_id` FOREIGN KEY (`voucher_id`) REFERENCES `vouchers` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;
/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*!40111 SET SQL_NOTES=@OLD_SQL_NOTES */;
