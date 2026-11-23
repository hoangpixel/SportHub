-- PREPARED ONLY. DBA runs each block manually AFTER owner authorization.
-- MySQL 8.0.46 / lower_case_table_names=1. STOP at any error/unexpected row.
-- Owner attests this exact database was freshly created by owner and has zero tables.
-- This is approval to REVIEW the empty container, not authorization for writes.
SELECT @@hostname, @@port, @@version, @@lower_case_table_names;
SELECT @@log_bin AS binary_logging, @@log_bin_trust_function_creators AS trusted_creators;
-- Expected log_bin=1 / trust=0. Deployment must use the separately approved DBA path.
SELECT SCHEMA_NAME FROM information_schema.SCHEMATA
WHERE SCHEMA_NAME = 'sporthub_manual_test'; -- MUST return exactly one row
SELECT TABLE_NAME FROM information_schema.TABLES
WHERE TABLE_SCHEMA='sporthub_manual_test'; -- MUST return zero rows (includes views)
SELECT TRIGGER_NAME FROM information_schema.TRIGGERS
WHERE TRIGGER_SCHEMA='sporthub_manual_test'; -- MUST return zero rows
SELECT ROUTINE_NAME FROM information_schema.ROUTINES
WHERE ROUTINE_SCHEMA='sporthub_manual_test'; -- MUST return zero rows
SELECT EVENT_NAME FROM information_schema.EVENTS
WHERE EVENT_SCHEMA='sporthub_manual_test'; -- MUST return zero rows

-- NO CREATE DATABASE / DROP / IF NOT EXISTS. Stop on unknown provenance or objects.
-- DBA records owner attestation + observation time before separately approving deployment.

-- Run these separately; generated passwords are PRIVATE result-grid values.
-- Do not export/screenshot/transcribe them into scripts, terminal history or logs.
CREATE USER 'sporthub_manual_deploy'@'localhost' IDENTIFIED BY RANDOM PASSWORD;
CREATE USER 'sporthub_manual_demo'@'localhost' IDENTIFIED BY RANDOM PASSWORD;

-- Limited deployment identity only. With binary logging policy above, these grants
-- alone do NOT authorize trigger creation. Do not run the old Migrate action.
-- Existing approved DBA identity performs one-time DDL; never grant global SUPER here.
-- Keep this identity for its trigger DEFINER dependencies; never use it in the API.
GRANT SELECT, INSERT, UPDATE, DELETE, CREATE, ALTER, INDEX, REFERENCES, TRIGGER
ON `sporthub_manual_test`.* TO 'sporthub_manual_deploy'@'localhost';

SHOW GRANTS FOR 'sporthub_manual_deploy'@'localhost';
SHOW GRANTS FOR 'sporthub_manual_demo'@'localhost'; -- at this point USAGE only
-- Runtime table grants are in 02, AFTER schema deployment. No FLUSH PRIVILEGES needed.
