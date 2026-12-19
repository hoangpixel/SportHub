-- Supplemental V004; run only with Phase 4 preflight and backup guard. Never replay V003.
-- Abort before this file if tournament/user duplicates exist in the old frozen roster.
ALTER TABLE tournament_teams
 ADD COLUMN nominated_by int NULL,
 ADD COLUMN reviewed_by int NULL,
 ADD COLUMN reviewed_at datetime(6) NULL,
 ADD COLUMN roster_frozen_at datetime(6) NULL,
 ADD COLUMN roster_hash varchar(64) NULL,
 ADD COLUMN roster_count int NULL,
 ADD UNIQUE KEY uq_tournament_team_identity(id,tournament_id),
 ADD CONSTRAINT fk_tournament_teams_nominator FOREIGN KEY(nominated_by) REFERENCES Users(Id) ON DELETE RESTRICT,
 ADD CONSTRAINT fk_tournament_teams_reviewer FOREIGN KEY(reviewed_by) REFERENCES Users(Id) ON DELETE RESTRICT;

ALTER TABLE tournament_team_members ADD COLUMN tournament_id int NULL;
UPDATE tournament_team_members r JOIN tournament_teams tt ON tt.id=r.tournament_team_id SET r.tournament_id=tt.tournament_id;
ALTER TABLE tournament_team_members
 MODIFY COLUMN tournament_id int NOT NULL,
 ADD UNIQUE KEY uq_tournament_user(tournament_id,user_id),
 ADD CONSTRAINT fk_frozen_roster_tournament_team FOREIGN KEY(tournament_team_id,tournament_id)
 REFERENCES tournament_teams(id,tournament_id) ON DELETE RESTRICT;

CREATE TABLE tournament_roster_nominations (
 id int NOT NULL AUTO_INCREMENT PRIMARY KEY,
 tournament_team_id int NOT NULL,
 user_id int NOT NULL,
 nominated_by int NOT NULL,
 nominated_at datetime(6) NOT NULL,
 UNIQUE KEY uq_roster_nomination(tournament_team_id,user_id),
 CONSTRAINT fk_nomination_registration FOREIGN KEY(tournament_team_id) REFERENCES tournament_teams(id) ON DELETE RESTRICT,
 CONSTRAINT fk_nomination_user FOREIGN KEY(user_id) REFERENCES Users(Id) ON DELETE RESTRICT,
 CONSTRAINT fk_nomination_actor FOREIGN KEY(nominated_by) REFERENCES Users(Id) ON DELETE RESTRICT
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

ALTER TABLE matches
 ADD COLUMN result_kind varchar(30) NULL,
 ADD COLUMN rating_outcome varchar(20) NULL,
 ADD COLUMN result_audited_at datetime(6) NULL,
 ADD COLUMN forfeiting_team_id int NULL,
 ADD COLUMN result_reason varchar(500) NULL,
 ADD COLUMN tiebreak_type varchar(50) NULL,
 ADD COLUMN tiebreak_winner_id int NULL,
 ADD COLUMN tiebreak_recorded_by int NULL,
 ADD COLUMN tiebreak_recorded_at datetime(6) NULL,
 ADD CONSTRAINT fk_match_forfeiting_team FOREIGN KEY(forfeiting_team_id) REFERENCES tournament_teams(id) ON DELETE RESTRICT,
 ADD CONSTRAINT fk_match_tiebreak_winner FOREIGN KEY(tiebreak_winner_id) REFERENCES tournament_teams(id) ON DELETE RESTRICT,
 ADD CONSTRAINT fk_match_tiebreak_actor FOREIGN KEY(tiebreak_recorded_by) REFERENCES Users(Id) ON DELETE RESTRICT;

DELIMITER $$
CREATE TRIGGER TR_frozen_registration_immutable BEFORE UPDATE ON tournament_teams FOR EACH ROW
BEGIN
 IF OLD.registration_status='APPROVED' AND (
  NOT(OLD.id <=> NEW.id) OR NOT(OLD.tournament_id <=> NEW.tournament_id) OR NOT(OLD.team_id <=> NEW.team_id)
  OR NOT(OLD.registration_status <=> NEW.registration_status) OR NOT(OLD.seed_number <=> NEW.seed_number)
  OR NOT(OLD.registered_at <=> NEW.registered_at) OR NOT(OLD.nominated_by <=> NEW.nominated_by)
  OR NOT(OLD.reviewed_by <=> NEW.reviewed_by) OR NOT(OLD.reviewed_at <=> NEW.reviewed_at)
  OR NOT(OLD.roster_frozen_at <=> NEW.roster_frozen_at) OR NOT(OLD.roster_hash <=> NEW.roster_hash)
  OR NOT(OLD.roster_count <=> NEW.roster_count)) THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Approved tournament registration is immutable';
 END IF;
END$$
CREATE TRIGGER TR_frozen_roster_no_update BEFORE UPDATE ON tournament_team_members FOR EACH ROW
BEGIN
 SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Frozen tournament roster cannot be updated';
END$$
CREATE TRIGGER TR_frozen_roster_insert BEFORE INSERT ON tournament_team_members FOR EACH ROW
BEGIN
 IF NOT EXISTS(SELECT 1 FROM tournament_teams tt WHERE tt.id=NEW.tournament_team_id
   AND tt.tournament_id=NEW.tournament_id AND tt.registration_status='PENDING' AND tt.roster_frozen_at IS NULL) THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Roster can only be frozen during pending approval';
 END IF;
END$$
CREATE TRIGGER TR_nomination_insert BEFORE INSERT ON tournament_roster_nominations FOR EACH ROW
BEGIN
 IF NOT EXISTS(SELECT 1 FROM tournament_teams tt WHERE tt.id=NEW.tournament_team_id AND tt.registration_status='PENDING') THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Nomination requires a pending registration';
 END IF;
END$$
CREATE TRIGGER TR_nomination_no_update BEFORE UPDATE ON tournament_roster_nominations FOR EACH ROW
BEGIN
 SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Replace pending nominations through the registration service';
END$$
CREATE TRIGGER TR_match_v4_result_immutable BEFORE UPDATE ON matches FOR EACH ROW
BEGIN
 IF OLD.status='COMPLETED' AND (
  NOT(OLD.result_kind <=> NEW.result_kind) OR NOT(OLD.rating_outcome <=> NEW.rating_outcome)
  OR NOT(OLD.result_audited_at <=> NEW.result_audited_at) OR NOT(OLD.forfeiting_team_id <=> NEW.forfeiting_team_id)
  OR NOT(OLD.result_reason <=> NEW.result_reason) OR NOT(OLD.tiebreak_type <=> NEW.tiebreak_type)
  OR NOT(OLD.tiebreak_winner_id <=> NEW.tiebreak_winner_id) OR NOT(OLD.tiebreak_recorded_by <=> NEW.tiebreak_recorded_by)
  OR NOT(OLD.tiebreak_recorded_at <=> NEW.tiebreak_recorded_at)) THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Committed result classification and administrative audit are immutable';
 END IF;
END$$
DELIMITER ;
