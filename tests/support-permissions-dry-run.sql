-- READ ONLY. Bind @support_matrix_json to the proposed JSON reviewed by the team.
-- No role, catalog entry or grant is created. NULL/invalid input yields no grants.
-- Current code still uses VIEW_SUPPORT/MANAGE_SUPPORT and role-based Support APIs.
SELECT 'AWAITING_TEAM_APPROVAL' AS RolloutStatus,
       COALESCE(JSON_LENGTH(IF(JSON_VALID(@support_matrix_json),@support_matrix_json,'[]')),0) AS ProposedPairs;

WITH desired AS (
  SELECT DISTINCT UPPER(TRIM(j.role_name)) AS RoleName, UPPER(TRIM(j.permission_name)) AS PermissionName
  FROM JSON_TABLE(IF(JSON_VALID(@support_matrix_json),@support_matrix_json,'[]'), '$[*]'
    COLUMNS(role_name VARCHAR(50) PATH '$.role', permission_name VARCHAR(100) PATH '$.permission')) j
)
SELECT d.RoleName,d.PermissionName,r.Id AS RoleId,p.Id AS PermissionId,
       CASE WHEN r.Id IS NULL THEN 'ROLE_MISSING'
            WHEN p.Id IS NULL THEN 'PERMISSION_NOT_IN_CURRENT_CATALOG'
            ELSE 'GRANT_MISSING_REQUIRES_APPROVAL' END AS Finding
FROM desired d
LEFT JOIN Roles r ON r.Name=d.RoleName
LEFT JOIN Permissions p ON p.Name=d.PermissionName
LEFT JOIN RolePermissions rp ON rp.RoleId=r.Id AND rp.PermissionId=p.Id
WHERE rp.Id IS NULL
ORDER BY d.RoleName,d.PermissionName;
