-- PROPOSAL ONLY: AWAITING_TEAM_APPROVAL. Do not run against a shared DB now.
-- Bind the approved @support_matrix_json and explicitly set
-- @support_rollout_approved=1 only after owner approval, backup and dry-run review.
-- Unset/0 approval or any missing role/catalog entry makes this a no-op.
-- Export dry-run pairs BEFORE applying; recovery may remove only grants this
-- rollout actually inserted, after checking no later admin changes overlap.
START TRANSACTION;
INSERT INTO RolePermissions (RoleId,PermissionId,CreatedAt)
SELECT DISTINCT r.Id,p.Id,UTC_TIMESTAMP()
FROM JSON_TABLE(IF(JSON_VALID(@support_matrix_json),@support_matrix_json,'[]'), '$[*]'
  COLUMNS(role_name VARCHAR(50) PATH '$.role', permission_name VARCHAR(100) PATH '$.permission')) j
JOIN Roles r ON r.Name=UPPER(TRIM(j.role_name))
JOIN Permissions p ON p.Name=UPPER(TRIM(j.permission_name))
WHERE COALESCE(@support_rollout_approved,0)=1
AND NOT EXISTS (
  SELECT 1 FROM JSON_TABLE(IF(JSON_VALID(@support_matrix_json),@support_matrix_json,'[]'), '$[*]'
    COLUMNS(role_name VARCHAR(50) PATH '$.role', permission_name VARCHAR(100) PATH '$.permission')) missing
  LEFT JOIN Roles mr ON mr.Name=UPPER(TRIM(missing.role_name))
  LEFT JOIN Permissions mp ON mp.Name=UPPER(TRIM(missing.permission_name))
  WHERE mr.Id IS NULL OR mp.Id IS NULL
)
AND NOT EXISTS (SELECT 1 FROM RolePermissions rp WHERE rp.RoleId=r.Id AND rp.PermissionId=p.Id);
SELECT ROW_COUNT() AS InsertedGrants,
       CASE WHEN COALESCE(@support_rollout_approved,0)=1 THEN 'CHECK_CATALOG_AND_REVIEW_RESULTS'
            ELSE 'AWAITING_TEAM_APPROVAL_NO_GRANTS_APPLIED' END AS RolloutStatus;
COMMIT;
