# Commit đề xuất

```text
fix(auth): enforce current permissions and harden user role sport workflows
```

# PR title

Harden authentication, user administration, permissions and Sport validation

# PR body

JWTs previously retained administrative permissions after an account was banned or its roles changed. Admin user create/update also accepted role and status fields without checking the dedicated permissions. Validate the current account, password credential version and database permissions for every authenticated request, and enforce field-level role/status permissions on admin writes.

Validate normalized inputs and password confirmation consistently, update role permissions atomically, and translate duplicate/FK conflicts into HTTP 409. Harden local/Azure image uploads with size/signature checks and record-owned cleanup; repair admin avatar uploads by adding `PUT /api/admin/users/{id}/avatar`. Validate Sport duration/status/URL, preserve existing response DTOs and public visibility, and keep administrator permission edits across seed reruns. Prevent deleting referenced users from cascading away message history.

Add a migration enforcing the existing DBML unique Role.Name requirement. It changes only Roles.Name to varchar(50) and adds a unique index; existing migrations are untouched. Run the read-only preflight SQL and validate an upgrade on a database copy before applying it to shared data.

Validation:

- 98 scenarios passed, 0 failed, 0 skipped against real Kestrel/JWT and a disposable MySQL 8.0.46 database, including migration, registration/role races, stale tokens, privilege injection, upload validation and FK delete conflicts.
- 6 frontend unit tests passed; Vite production build passed with the existing large-bundle warning.
- API and runner build passed with zero warnings/errors using the explicit offline Swagger 10.2.3 override. Application dependency remains 10.3.0; a standard restore/build with 10.3.0 still needs validation in a network-enabled environment.
- `dotnet test` currently discovers no tests; the 98-scenario evidence is produced by `tests/Run-ModuleTests.ps1`, a console integration runner with a nonzero failure exit code.

Deployment/integration:

- Configure Jwt:Key, ConnectionStrings:DefaultConnection and Cors:AllowedOrigins outside Development; all instances must use the same key. Existing JWTs require login again.
- New passwords must be 8–100 characters and confirmed. Deleted/inactive/banned accounts return 401; removed permissions take effect immediately. Referenced user/Sport deletes return 409.
- Review IRepository/image storage/seeder signature changes when integrating new callers. Each authenticated request now queries current permissions.
- Public inactive-Sport visibility, last-admin protection, delegated permission-manager limits and concurrent multi-instance seeding remain NEEDS_DECISION; no out-of-scope feature was implemented.
- Latest remote branches could not be fetched in the restricted environment; compare again with remote develop before merge. No commit, push or merge has been performed.
- Azure end-to-end and migration upgrade on shared-data copies remain unverified.

See `docs/audits/auth-user-sport.md` for the initial audit matrix, file inventory, verified contracts and project-report checklist.
