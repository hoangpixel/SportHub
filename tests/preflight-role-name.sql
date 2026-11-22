-- Read-only checks BEFORE applying EnforceUniqueRoleName to an existing database.
-- All three result sets must be empty. Resolve invalid names with the team;
-- do not truncate, rename or merge roles automatically.
SELECT Id, Name, CHAR_LENGTH(Name) AS NameLength
FROM Roles
WHERE CHAR_LENGTH(Name) > 50;

SELECT UPPER(Name) AS NormalizedName, COUNT(*) AS DuplicateCount
FROM Roles
GROUP BY UPPER(Name)
HAVING COUNT(*) > 1;

-- Normalization checks must run before ALTER/index creation, not after data loss.
SELECT Id, Name
FROM Roles
WHERE CHAR_LENGTH(TRIM(Name)) = 0 OR BINARY Name <> BINARY TRIM(Name)
   OR REGEXP_LIKE(Name, '^[[:space:]]|[[:space:]]$');
