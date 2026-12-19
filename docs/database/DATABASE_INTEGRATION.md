# Develop and Venue-Court-Schedule database integration

## Latest module extension (2026-11-03)

The active database remains `sporthub_db`. Migration
`20261103100447_AddVenueStaffAndCourtOperations` was applied after a full backup
at `.local-database/module2-operations-20261103_171327/sporthub_db.sql`.
It adds only `venue_staff_assignments` and `court_use_sessions`; there are now
33 tables, 59 foreign keys and seven EF migration history rows. Existing table
definitions and business rows were not replaced by this migration.

Verification fixtures and HTTP/browser writes were isolated in
`sporthub_module2_verify_20261103_171327`, not the active database. This disposable
database is retained for inspection. The optional MySQL test requires the prefix
`sporthub_module2_verify_` and intentionally writes fixtures. New installs still
apply the EF chain followed by the 15-table supplemental schema; do not replay the
old 20-table supplement. Test-only data is never needed by the production schema.

Runtime role/permission seeding supplies OPERATE_COURTS to Owner/Staff/Admin on
startup. Obtain a fresh JWT after restart. Staff additionally needs an active
venue assignment. Optional Development-only SeedDemoVenues uses real Owner/Sport
lookups and was not enabled against sporthub_db in this work.

The sections below record the earlier 31-table integration before this extension.

## Current local database (2026-11-03)

At the user's request, the existing `sporthub_db` is now the active database.
The local User Secrets connection was switched from `sporthub_integrated` to
`sporthub_db`. Both branches share this UserSecretsId on this machine; switching
Git branches does not isolate or change that connection setting.

The existing tables were reconciled in place using
`reconcile-existing-sporthub-db.sql`. No tables were dropped or recreated and
no business rows were changed. The script aligns precision, nullability,
defaults, index names and foreign-key names/delete rules with the EF model.
The old `sporthub` and intermediate `sporthub_integrated` databases remain.

Backup before these changes:
`.local-database/reconcile-20261103-163638/sporthub_db.sql`.
That folder also contains before/after row counts and structural comparison
results. All 612 metadata records matched the migrated reference database
(tables, columns, indexes, foreign keys and key columns). Only AFTER this
verification was the completed integration recorded in EF migration history.
The baseline five develop migrations were already present and unchanged.

Final checks: 31 tables OK, 56 foreign keys, six migration history rows,
no pending migrations, no pending EF model changes and unchanged business row
counts. Restart an already running API to use the updated connection.

The reconciliation SQL is a one-time script for the inspected pre-integration
local schema, not a general-purpose migration or an idempotent script. It does
not insert migration history itself. Do not rerun it on the reconciled database.
For another installation, back up first, review column/index/constraint names,
resolve NULL status/is_active values explicitly, and compare the resulting
schema to an EF-migrated reference before recording migration completion.
MySQL DDL cannot be transactionally rolled back. The script changes delete
rules to match EF (including cascades); review these before use on live data.

## Earlier fresh-database integration (2026-11-03)

- Branch: `feat/venue-court-schedule`; fetched `origin/develop` at `6833594`.
- Develop was already an ancestor of this branch; no Git merge was needed.
- Initially created database: `sporthub_integrated`, configured through User Secrets
  at that stage; the current connection now uses `sporthub_db` as described above.
- Original databases were unchanged during this initial stage.
- Both source databases contained zero business rows at inspection time. Only
  migration history had rows, so no business data conversion was necessary.
- Backups: `.local-database/20261103-162136/sporthub.sql` and `sporthub_db.sql`.
  This directory is ignored by Git; do not commit database backups or secrets.

The integrated database has 30 business tables and one EF history table, with
56 foreign keys. All 31 tables passed MySQL CHECK TABLE. Every foreign key
targets an existing column in the integrated database, not either source DB.

## Migration history

The five original develop migrations are retained unchanged, followed by
`20261103092135_IntegrateVenueCourtSchedule`. The new migration creates
`venues`, `courts`, `court_schedules`, `court_prices`, and `time_slots`, with
foreign keys to the existing develop Users and Sports tables. It also aligns
the configured User/Sport status defaults. The Sport LONGTEXT default uses a
MySQL expression, requiring MySQL 8.0.13 or newer.

Four legacy branch migrations and their designers remain on disk for reference
but are excluded from compilation in `SportHub.API.csproj`:

- `20260908151120_AddVenueCourtSchedule`
- `20261017014256_AlignTimeSlotSchema`
- `20261017022627_VenueScheduleDbmlAlignment`
- `20261017033856_AddUsersSportsForVenueCourt`

They belong to the old isolated database lineage; the last creates Users and
Sports again with incompatible columns. Do not re-enable or replay them on the
develop lineage. The current snapshot includes all 15 EF entities. Regression
tests verify both the migration chain and snapshot/model consistency.

`AppDbContextFactory` allows EF tools to operate without executing application
startup or seeders. It reads appsettings from the working directory, optional
Development User Secrets, environment variables, then command-line settings.
When neither environment variable is set it defaults to Development for local
EF tooling. Explicit non-Development environments do not load User Secrets.

## Supplemental tables

The historical supplemental schema contains 15 tables preserved from the local `sporthub_db` schema:
bookings, booking_details, booking_participants, payments, reviews, teams,
team_members, tournaments, tournament_rounds, tournament_teams,
tournament_team_members, matches, match_participants, vouchers, voucher_usages.

`Booking`, `BookingDetail` and `BookingParticipant` are mapped by the current
EF model. The Open Play migration creates `booking_participants` when absent
and upgrades the legacy user-only shape without discarding participant rows.
Its participant-to-booking and participant-to-user relationships are
RESTRICT on delete, matching the EF model.
The API enables Connector/NET `AllowUserVariables` in its parsed connection
configuration so the migration's guarded conditional DDL can use MySQL session
variables without changing the configured server, database, or credentials.
The other supplemental tables remain schema-only; their presence does not mean
that payment or tournament workflows are implemented. The supplemental SQL is
still a schema export, not an in-place upgrader. It does not select a database,
drop tables, or alter EF migration history. It targets the local Windows MySQL
setup (`lower_case_table_names=1`); check Users/Sports table-name casing before
adapting it for Linux.

## Current EF setup

On the current branch, `dotnet ef database update` includes
`20261121120000_AddCourtBookingSchema`, which creates `vouchers`, `bookings`,
and `booking_details` if absent. The earlier ranked-schema migration already
creates `matches`. The later `20261206120000_ConsolidateBookingDetails` migration
imports any supplemental detail rows into the canonical EF `BookingDetails` table
and removes `booking_details`. Imported rows retain their creation timestamps and
legacy IDs, while existing canonical IDs and foreign keys are preserved. Runtime
booking and contract queries use the EF table. Use the [current setup in README](../../README.md#development-dotenv)
for new databases and apply pending migrations to update existing EF databases.

## Recreate the historical integrated database

1. Back up any existing database. Create a NEW empty MySQL database using utf8mb4.
2. Configure `ConnectionStrings:DefaultConnection` securely for that database
   via local User Secrets or `ConnectionStrings__DefaultConnection`. Never put
   passwords into tracked files. Confirm the destination before applying DDL.
3. From the repository root run:

   ```powershell
   dotnet ef database update --project backend/SportHub.API/SportHub.API
   dotnet ef migrations has-pending-model-changes --project backend/SportHub.API/SportHub.API
   ```

4. In a MySQL client connected to the NEW database, apply once:

   ```sql
   SOURCE D:/NET/SportHub/docs/database/supplement-integrated-schema.sql;
   ```

5. Verify 31 tables, 56 foreign keys and six EF history rows. Start the API
   normally when ready to run its existing role/permission and Development
   user/sport seeders. The integration itself does not seed business data.

Do not run `complete-develop-schema.sql` after the new EF migration: that legacy
script also creates the five module tables. The supplemental export is not
idempotent. MySQL DDL is not transactionally rolled back; inspect partial
application before retrying. Do not roll back the module migration while
supplemental tables reference its tables.

## Existing populated installations

The fresh setup procedure is NOT an automatic in-place upgrader
for the old `sporthub` migration history or an already manually supplemented
`sporthub_db`. Do not mark migrations as applied without executing/reconciling
their operations. Populated installations need a separate reviewed data
mapping for legacy users/sports, IDs, statuses and dependent foreign keys.

The supported current connection is `sporthub_db`. To switch back to the
intermediate reference database, change only the database component in User
Secrets to `sporthub_integrated`; leave other settings intact. This switches
the connection only and does not undo the ALTER TABLE operations in sporthub_db.
The original `sporthub` has the obsolete isolated schema and requires matching
old application code. Keep backups for recovery; do not restore over live data
without reviewing changes made since the backup. Restart the API after any
connection configuration change.

## Verification

- Six migrations successfully applied to a fresh database.
- All 31 MySQL tables checked OK; 56 foreign keys, zero missing targets and
  zero references to other databases.
- Backend test suite: 34 passed, including two migration regression tests.
- EF tooling 10.0.7 reports a version warning against runtime 10.0.11;
  migration application succeeded. No package/tool versions were changed.
