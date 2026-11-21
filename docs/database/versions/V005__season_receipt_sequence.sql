-- Supplemental ownership retained. Run once after the Phase 5 EF enrollment migration, with preflight.
ALTER TABLE matches
 ADD COLUMN result_sequence bigint NULL,
 ADD UNIQUE KEY uq_season_result_sequence(rank_season_id,result_sequence),
 ADD CONSTRAINT ck_match_result_sequence CHECK(result_sequence IS NULL OR (result_sequence>0 AND rank_season_id IS NOT NULL));

DELIMITER $$
CREATE TRIGGER TR_match_result_sequence_immutable BEFORE UPDATE ON matches FOR EACH ROW
BEGIN
 IF OLD.status='COMPLETED' AND NOT(OLD.result_sequence <=> NEW.result_sequence) THEN
  SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Committed Season result sequence is immutable';
 END IF;
END$$
DELIMITER ;
