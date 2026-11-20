-- DBA SELECT/SHOW only; owner runs manually after separately approved deployment.
SELECT DATABASE(), CURRENT_USER(), @@port, @@log_bin, @@log_bin_trust_function_creators;
SELECT MigrationId FROM sporthub_manual_test.__EFMigrationsHistory ORDER BY MigrationId;
SELECT TABLE_NAME, ENGINE FROM information_schema.TABLES
WHERE TABLE_SCHEMA='sporthub_manual_test' AND TABLE_TYPE='BASE TABLE' ORDER BY TABLE_NAME;
-- PRIVATE evidence: no export to Git/public reports.
SELECT TRIGGER_NAME, EVENT_OBJECT_SCHEMA, EVENT_OBJECT_TABLE, ACTION_TIMING,
       EVENT_MANIPULATION, ACTION_ORDER, SQL_MODE, DEFINER, CHARACTER_SET_CLIENT,
       COLLATION_CONNECTION, DATABASE_COLLATION, ACTION_STATEMENT
FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA='sporthub_manual_test'
ORDER BY TRIGGER_NAME;
-- All FK references touching the target; reads metadata only, not other schemas' business rows.
SELECT TABLE_SCHEMA, TABLE_NAME, CONSTRAINT_NAME, COLUMN_NAME, ORDINAL_POSITION,
       REFERENCED_TABLE_SCHEMA, REFERENCED_TABLE_NAME, REFERENCED_COLUMN_NAME
FROM information_schema.KEY_COLUMN_USAGE
WHERE REFERENCED_TABLE_NAME IS NOT NULL
AND (TABLE_SCHEMA='sporthub_manual_test' OR REFERENCED_TABLE_SCHEMA='sporthub_manual_test')
ORDER BY TABLE_SCHEMA,TABLE_NAME,CONSTRAINT_NAME,ORDINAL_POSITION;
SELECT CONSTRAINT_SCHEMA, TABLE_NAME, CONSTRAINT_NAME, UNIQUE_CONSTRAINT_SCHEMA,
       REFERENCED_TABLE_NAME, UPDATE_RULE, DELETE_RULE
FROM information_schema.REFERENTIAL_CONSTRAINTS
WHERE CONSTRAINT_SCHEMA='sporthub_manual_test' OR UNIQUE_CONSTRAINT_SCHEMA='sporthub_manual_test';
SHOW GRANTS; -- inspecting DBA identity only; effective roles also require DBA review
SHOW GRANTS FOR 'sporthub_manual_deploy'@'localhost';
SHOW GRANTS FOR 'sporthub_manual_demo'@'localhost';
-- If actual trigger DEFINER differs, DBA separately SHOW GRANTS for that exact reviewed
-- identity (no authentication data). No generic credential/account enumeration required.
-- Check source-known trigger body read/write dependencies manually; FK metadata alone
-- does not prove trigger side-effect scope. Visibility/identity/body ambiguity => STOP.
