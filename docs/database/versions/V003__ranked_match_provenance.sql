-- Phase 3 supplemental schema. Only run through guarded Phase 3 verifier. No EF history changes.
-- Prerequisite: all six supplemental tables absent, EF Phase 1/2 tables present; MySQL 8.0.16+.
-- MySQL DDL is not transactional. On failure inspect partial objects; do not drop/recreate or replay blindly.
-- Ownership: supplemental SQL only; never add these six tables to the EF model without a separate migration plan.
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
  `created_at` datetime(6) DEFAULT NULL,
  `updated_at` datetime(6) DEFAULT NULL,
  PRIMARY KEY (`id`),
  KEY `ix_tournaments_1` (`sport_id`),
  KEY `ix_tournaments_2` (`venue_id`),
  KEY `ix_tournaments_3` (`status`),
  KEY `fk_tournaments_created_by` (`created_by`),
  CONSTRAINT `fk_tournaments_created_by` FOREIGN KEY (`created_by`) REFERENCES `users` (`Id`),
  CONSTRAINT `fk_tournaments_sport_id` FOREIGN KEY (`sport_id`) REFERENCES `sports` (`Id`),
  CONSTRAINT `fk_tournaments_venue_id` FOREIGN KEY (`venue_id`) REFERENCES `venues` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `tournament_rounds` (
  `id` int NOT NULL AUTO_INCREMENT,
  `tournament_id` int NOT NULL,
  `round_number` int NOT NULL,
  `name` varchar(100) DEFAULT NULL,
  `status` varchar(30) DEFAULT 'PENDING',
  `start_date` date DEFAULT NULL,
  `end_date` date DEFAULT NULL,
  `created_at` datetime(6) DEFAULT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_tournament_rounds_1` (`tournament_id`,`round_number`),
  CONSTRAINT `fk_tournament_rounds_tournament_id` FOREIGN KEY (`tournament_id`) REFERENCES `tournaments` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `tournament_teams` (
  `id` int NOT NULL AUTO_INCREMENT,
  `tournament_id` int NOT NULL,
  `team_id` int NOT NULL,
  `registration_status` varchar(30) DEFAULT 'PENDING',
  `seed_number` int DEFAULT NULL,
  `registered_at` datetime(6) DEFAULT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_tournament_teams_1` (`tournament_id`,`team_id`),
  KEY `fk_tournament_teams_team_id` (`team_id`),
  CONSTRAINT `fk_tournament_teams_team_id` FOREIGN KEY (`team_id`) REFERENCES `teams` (`id`),
  CONSTRAINT `fk_tournament_teams_tournament_id` FOREIGN KEY (`tournament_id`) REFERENCES `tournaments` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `tournament_team_members` (
  `id` int NOT NULL AUTO_INCREMENT,
  `tournament_team_id` int NOT NULL,
  `user_id` int NOT NULL,
  `rating_points_snapshot` int NOT NULL,
  `rank_tier_snapshot` varchar(30) NOT NULL,
  `registered_at` datetime(6) NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_tournament_team_members_1` (`tournament_team_id`,`user_id`),
  KEY `ix_tournament_team_members_2` (`user_id`),
  CONSTRAINT `fk_tournament_team_members_tournament_team_id` FOREIGN KEY (`tournament_team_id`) REFERENCES `tournament_teams` (`id`),
  CONSTRAINT `fk_tournament_team_members_user_id` FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

CREATE TABLE `matches` (
  `id` int NOT NULL AUTO_INCREMENT,
  `tournament_id` int NOT NULL,
  `round_id` int NOT NULL,
  `court_id` int DEFAULT NULL,
  `tournament_team1_id` int DEFAULT NULL,
  `tournament_team2_id` int DEFAULT NULL,
  `match_number` int NOT NULL,
  `scheduled_start_at` datetime(6) DEFAULT NULL,
  `scheduled_end_at` datetime(6) DEFAULT NULL,
  `actual_start_at` datetime(6) DEFAULT NULL,
  `actual_end_at` datetime(6) DEFAULT NULL,
  `team1_score` int DEFAULT '0',
  `team2_score` int DEFAULT '0',
  `winner_tournament_team_id` int DEFAULT NULL,
  `next_match_id` int DEFAULT NULL,
  `next_match_slot` varchar(20) DEFAULT NULL,
  `status` varchar(30) NOT NULL DEFAULT 'SCHEDULED',
  `result_recorded_by` int DEFAULT NULL,
  `result_recorded_at` datetime(6) DEFAULT NULL,
  `rating_processed_at` datetime(6) DEFAULT NULL,
  `rank_season_id` int DEFAULT NULL,
  `rank_season_version` int DEFAULT NULL,
  `start_roster_count` int DEFAULT NULL,
  `started_by` int DEFAULT NULL,
  `rating_policy` varchar(100) DEFAULT NULL,
  `created_at` datetime(6) DEFAULT NULL,
  `updated_at` datetime(6) DEFAULT NULL,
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
  CONSTRAINT `fk_matches_rank_season` FOREIGN KEY (`rank_season_id`) REFERENCES `RankSeasons` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `fk_matches_started_by` FOREIGN KEY (`started_by`) REFERENCES `Users` (`Id`) ON DELETE RESTRICT,
  CONSTRAINT `fk_matches_next_match_id` FOREIGN KEY (`next_match_id`) REFERENCES `matches` (`id`),
  CONSTRAINT `fk_matches_result_recorded_by` FOREIGN KEY (`result_recorded_by`) REFERENCES `users` (`Id`),
  CONSTRAINT `fk_matches_round_id` FOREIGN KEY (`round_id`) REFERENCES `tournament_rounds` (`id`),
  CONSTRAINT `fk_matches_tournament_id` FOREIGN KEY (`tournament_id`) REFERENCES `tournaments` (`id`),
  CONSTRAINT `fk_matches_tournament_team1_id` FOREIGN KEY (`tournament_team1_id`) REFERENCES `tournament_teams` (`id`),
  CONSTRAINT `fk_matches_tournament_team2_id` FOREIGN KEY (`tournament_team2_id`) REFERENCES `tournament_teams` (`id`),
  CONSTRAINT `fk_matches_winner_tournament_team_id` FOREIGN KEY (`winner_tournament_team_id`) REFERENCES `tournament_teams` (`id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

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
  `created_at` datetime(6) NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `uq_match_participants_1` (`match_id`,`user_id`),
  KEY `ix_match_participants_2` (`user_id`),
  KEY `ix_match_participants_3` (`tournament_team_id`),
  KEY `ix_match_participants_4` (`result`),
  CONSTRAINT `fk_match_participants_match_id` FOREIGN KEY (`match_id`) REFERENCES `matches` (`id`),
  CONSTRAINT `fk_match_participants_tournament_team_id` FOREIGN KEY (`tournament_team_id`) REFERENCES `tournament_teams` (`id`),
  CONSTRAINT `fk_match_participants_user_id` FOREIGN KEY (`user_id`) REFERENCES `users` (`Id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

DELIMITER $$
CREATE TRIGGER TR_matches_provenance_immutable BEFORE UPDATE ON matches FOR EACH ROW
BEGIN
  IF NOT (OLD.id <=> NEW.id) OR (OLD.actual_start_at IS NOT NULL AND (
      NOT (OLD.rank_season_id <=> NEW.rank_season_id) OR NOT (OLD.rank_season_version <=> NEW.rank_season_version)
      OR NOT (OLD.actual_start_at <=> NEW.actual_start_at) OR NOT (OLD.started_by <=> NEW.started_by)
      OR NOT (OLD.start_roster_count <=> NEW.start_roster_count) OR NOT (OLD.tournament_id <=> NEW.tournament_id)
      OR NOT (OLD.round_id <=> NEW.round_id) OR NOT (OLD.tournament_team1_id <=> NEW.tournament_team1_id)
      OR NOT (OLD.tournament_team2_id <=> NEW.tournament_team2_id) OR NEW.status='SCHEDULED')) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Started match provenance is immutable';
  END IF;
  IF OLD.status='COMPLETED' AND (NOT (OLD.status <=> NEW.status) OR NOT (OLD.team1_score <=> NEW.team1_score)
      OR NOT (OLD.team2_score <=> NEW.team2_score) OR NOT (OLD.winner_tournament_team_id <=> NEW.winner_tournament_team_id)
      OR NOT (OLD.rating_processed_at <=> NEW.rating_processed_at) OR NOT (OLD.rating_policy <=> NEW.rating_policy)
      OR NOT (OLD.actual_end_at <=> NEW.actual_end_at) OR NOT (OLD.result_recorded_at <=> NEW.result_recorded_at)
      OR NOT (OLD.result_recorded_by <=> NEW.result_recorded_by)) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Committed match result is immutable';
  END IF;
END$$
CREATE TRIGGER TR_match_participants_immutable BEFORE UPDATE ON match_participants FOR EACH ROW
BEGIN
  IF OLD.result<>'PENDING' OR NOT (OLD.id <=> NEW.id) OR NOT (OLD.match_id <=> NEW.match_id)
      OR NOT (OLD.user_id <=> NEW.user_id) OR NOT (OLD.tournament_team_id <=> NEW.tournament_team_id)
      OR NOT (OLD.created_at <=> NEW.created_at) THEN
    SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Match roster and processed rating history are immutable';
  END IF;
END$$
DELIMITER ;
