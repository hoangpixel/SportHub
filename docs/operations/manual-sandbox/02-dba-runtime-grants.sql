-- DBA manual-only, after reviewed fresh schema: 17 migrations + V003/V004/V005.
-- All statements explicitly name ONLY the manual sandbox.
SELECT @@port, @@version, @@lower_case_table_names;
SELECT COUNT(*) AS migration_count FROM sporthub_manual_test.__EFMigrationsHistory; -- 17
SELECT COUNT(*) AS table_count FROM information_schema.TABLES
WHERE TABLE_SCHEMA='sporthub_manual_test' AND TABLE_TYPE='BASE TABLE'; -- 34
SELECT COUNT(*) AS trigger_count FROM information_schema.TRIGGERS
WHERE TRIGGER_SCHEMA='sporthub_manual_test'; -- 23 (DBA visibility required)
-- STOP if counts differ; do not apply grants or start API on partial schema.

GRANT SELECT ON sporthub_manual_test.* TO 'sporthub_manual_demo'@'localhost';
-- First-start Auth bootstrap only: revoke these first THREE INSERT grants after bootstrap,
-- as documented in README. No UPDATE/DELETE on grant tables.
GRANT INSERT ON sporthub_manual_test.Roles TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT ON sporthub_manual_test.Permissions TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT ON sporthub_manual_test.RolePermissions TO 'sporthub_manual_demo'@'localhost';
-- Persistent register/demo-account graph privileges:
GRANT INSERT ON sporthub_manual_test.Users TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT ON sporthub_manual_test.UserProfiles TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT ON sporthub_manual_test.UserRoles TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT, UPDATE ON sporthub_manual_test.UserSportRanks TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT, UPDATE ON sporthub_manual_test.RankSeasons TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT ON sporthub_manual_test.UserSeasonEnrollments TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT ON sporthub_manual_test.RankSeasonLifecycleAudits TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT, UPDATE ON sporthub_manual_test.Teams TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT, UPDATE ON sporthub_manual_test.TeamMembers TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT, UPDATE ON sporthub_manual_test.TeamInvitations TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT, UPDATE ON sporthub_manual_test.tournaments TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT ON sporthub_manual_test.tournament_rounds TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT, UPDATE ON sporthub_manual_test.tournament_teams TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT ON sporthub_manual_test.tournament_team_members TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT, DELETE ON sporthub_manual_test.tournament_roster_nominations TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT, UPDATE ON sporthub_manual_test.matches TO 'sporthub_manual_demo'@'localhost';
GRANT INSERT, UPDATE ON sporthub_manual_test.match_participants TO 'sporthub_manual_demo'@'localhost';

SHOW GRANTS FOR 'sporthub_manual_demo'@'localhost';
-- Expected: SELECT + table-specific DML above, USAGE; no other schema/global DML,
-- DDL/TRIGGER/GRANT OPTION/roles/admin privileges. DBA reviews effective inherited grants too.
-- No write privileges for snapshots/finalization audits/VOID; finalization stays Disabled.
-- These grants support the documented flow, not every feature of the full application.
