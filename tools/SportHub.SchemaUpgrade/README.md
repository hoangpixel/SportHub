# Verified supplemental schema adoption

This is an explicit local deployment tool for the reviewed legacy two-table Tournament schema. It does not run during API startup or ordinary EF migrations. The original `ManageSupplementalRankedSchema` migration and pinned V003–V005 resources are unchanged.

Use a separate clean reference database created by the current EF chain through `20261119120000_ManageSupplementalRankedSchema` (the V003–V005 baseline). Later tournament-format migrations change these tables and must not be included in the baseline reference. The seven supplemental tables in the reference must be empty, with all nine protective triggers present. Inspect and compare columns, defaults, precision, collation, indexes, foreign keys and their actions, check constraints, trigger bodies and trigger session settings. V003–V005 insert no seed Tournament records; V004 only backfills the newly added roster tournament ID when roster rows exist.

Build from the repository root:

```powershell
dotnet build tools/SportHub.SchemaUpgrade/SportHub.SchemaUpgrade.csproj -c Release
```

The tool reads the existing Development configuration without printing credentials, and overrides only the database name. It refuses remote hosts, ports other than localhost:3306, unreviewed fingerprints, pending migrations outside the reviewed baseline or integrated chain, an incomplete/changed backup and unsupported partial supplemental schemas.

```powershell
# Read-only. Save both target and reference SHA256 values for review.
dotnet tools/SportHub.SchemaUpgrade/bin/Release/net10.0/SportHub.SchemaUpgrade.dll inspect TARGET_DB CLEAN_REFERENCE_DB .local-database/REVIEW_DIRECTORY

# Execute only after a consistent full backup has been restored to a new clone,
# the same procedure has passed on that clone, and the target API is stopped.
dotnet tools/SportHub.SchemaUpgrade/bin/Release/net10.0/SportHub.SchemaUpgrade.dll upgrade TARGET_DB CLEAN_REFERENCE_DB .local-database/REVIEW_DIRECTORY BEFORE_SHA256 BACKUP_SQL BACKUP_SHA256 REFERENCE_SHA256
```

`CLEAN_REFERENCE_DB` must start with `sporthub_ref_`; identifiers must match `sporthub_[a-z0-9_]+`. Use a fresh output directory for each run. Keep backup SQL, configuration, data hashes and operational reports in ignored private directories. Do not commit private evidence.

The supported repair retains both existing tables and all original values. It relaxes nullability, widens datetime precision, aligns defaults, renames indexes and replaces FK definitions atomically within each ALTER. It creates only the missing V003 objects, then applies the pinned V004/V005 additions. It never drops Tournament tables, deletes records, fabricates approved rosters or directly writes migration history. Unknown/partial shapes are rejected; after interrupted MySQL DDL, inspect the durable schema before deciding recovery. There is no automatic destructive rollback.

After repair, the entire supplemental catalog must match the clean reference exactly. Only then can the tool create an internal verification proof and install its deployment-only `IMigrationsAssembly` adapter. For the supplemental migration ID, EF executes an adoption migration which rechecks every expected catalog row and category count on the migration connection. A mismatch deliberately fails its temporary primary-key guard. EF then records successful adoption through its own migrator/history mechanism and executes the remaining original migrations in the reviewed chain. No `INSERT`/`UPDATE` of `__EFMigrationsHistory` is issued by this tool. Ordinary API/EF contexts never obtain this adapter or proof and retain the original fresh-only admission guard.

The tool snapshots all pre-existing columns and rows (including extra columns outside the current model), and verifies their counts and SHA256 before and after both repair and migration. Old history entries must remain; all pending migration IDs in the explicitly reviewed chain must be applied. New columns are not included in the original-column data hash. Use exclusive deployment access; the advisory lock coordinates this tool, not arbitrary external writers/DDL.

Before using the original database, smoke test the clone through the actual API: existing tournaments/registrations, a new non-ranked tournament and frozen roster, idempotent court booking, test-only mock payment, and create/update review. Check guards reject catalog drift and immutable-record updates. Keep mock payment tests on the clone. After original upgrade, use read-only smoke checks and correlate the API's MySQL socket with `information_schema.PROCESSLIST`, rather than relying solely on launch settings.

Legacy `APPROVED` registrations without historical frozen-roster evidence remain unchanged with unknown new fields. Do not infer a historical roster from today's team membership or change their status to make them pass new rules. Protective triggers preserve that evidence; a future legacy-roster policy requires separate review.
