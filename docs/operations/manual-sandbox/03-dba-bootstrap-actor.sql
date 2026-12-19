-- Run ONLY after first approved API bootstrap + successful registration, API then stopped.
-- DBA edits this one variable to EXACT Id returned by registration. Never use prefix matching.
SET @manual_actor_id = 1;
SELECT Id, Username, Status FROM sporthub_manual_test.Users
WHERE Id=@manual_actor_id AND Username='manual_manager' AND Status=0;
-- MUST be exactly one reviewed row. If zero/mismatch, STOP before transaction.
SELECT Name FROM sporthub_manual_test.Roles ORDER BY Id; -- USER OWNER STAFF ADMIN
SELECT Name FROM sporthub_manual_test.Permissions
WHERE Name IN ('MANAGE_RANK_SEASONS','MANAGE_TOURNAMENTS','MANAGE_MATCHES'); -- 3
SELECT COUNT(*) AS sports_before FROM sporthub_manual_test.Sports; -- 0, fresh setup only
SELECT COUNT(*) AS seasons_before FROM sporthub_manual_test.RankSeasons; -- 0

-- Owner explicitly authorizes this bootstrap grant to ONE sandbox actor.
-- STAFF is required by the existing React Tournament route role check. Its defaults
-- already include MANAGE_TOURNAMENTS/MANAGE_MATCHES plus other standard STAFF permissions.
-- A dedicated extra role grants only Season management; never add it to shared USER/STAFF.
START TRANSACTION;
INSERT INTO sporthub_manual_test.Roles(Name, Description, CreatedAt)
VALUES ('MANUAL_SEASON_MANAGER','Owner-approved isolated manual sandbox actor',UTC_TIMESTAMP(6));
SET @manual_role_id = LAST_INSERT_ID();
INSERT INTO sporthub_manual_test.RolePermissions(RoleId, PermissionId, CreatedAt)
SELECT @manual_role_id, Id, UTC_TIMESTAMP(6) FROM sporthub_manual_test.Permissions
WHERE Name='MANAGE_RANK_SEASONS';
INSERT INTO sporthub_manual_test.UserRoles(UserId, RoleId, CreatedAt)
SELECT u.Id, r.Id, UTC_TIMESTAMP(6)
FROM sporthub_manual_test.Users u CROSS JOIN sporthub_manual_test.Roles r
WHERE u.Id=@manual_actor_id AND u.Username='manual_manager' AND u.Status=0
AND r.Name IN ('STAFF','MANUAL_SEASON_MANAGER');
INSERT INTO sporthub_manual_test.Sports(Name, Description, DefaultMatchDurationMinutes, Status, CreatedAt)
VALUES ('Football','Manual sandbox only',90,'ACTIVE',UTC_TIMESTAMP(6));
SELECT LAST_INSERT_ID() AS FootballSportId;
SELECT @manual_actor_id AS ActorUserId;
-- Before COMMIT: expect one RolePermission insert, two UserRoles inserts, one Sport insert.
-- Any error/count mismatch: do NOT COMMIT; ROLLBACK this bootstrap transaction and review.
-- Owner issues COMMIT separately ONLY after reviewing affected row counts; otherwise ROLLBACK.

SELECT DISTINCT p.Name FROM sporthub_manual_test.Permissions p
JOIN sporthub_manual_test.RolePermissions rp ON rp.PermissionId=p.Id
JOIN sporthub_manual_test.UserRoles ur ON ur.RoleId=rp.RoleId
WHERE ur.UserId=@manual_actor_id ORDER BY p.Name;
-- Must include MANAGE_RANK_SEASONS / MANAGE_TOURNAMENTS / MANAGE_MATCHES;
-- must NOT include FINALIZE_RANK_SEASONS. No Season/status/Elo/result mutations here.
