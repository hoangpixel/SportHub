# V003 supplemental Match schema

Ownership is **supplemental SQL**, not EF Core. This version derives exactly six
tables from `supplement-integrated-schema.sql`: tournaments, tournament_rounds,
tournament_teams, tournament_team_members, matches, match_participants. It reuses
the existing EF Users/Sports/Teams/Courts/Venues/RankSeasons tables and never
creates teams or team_members. Do not run the entire old supplemental export.

The reviewed target is Windows MySQL 8 with `lower_case_table_names=1`. EF still
owns 22 business tables and 12 migrations; V003 adds six business tables, 21 FKs,
the existing canonical unique match/user participant index and two immutable
provenance/history triggers. No EF history row is inserted.

## Apply and inspect

Run from repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase3.ps1 -InitializeSchema
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase3.ps1 -InspectOnly
```

The wrapper reads the effective configuration through AppDbContextFactory and
refuses any target except localhost/127.0.0.1/::1:3306, database exactly sporthub.
It inventories actual rows, checks the 12 EF IDs/model and Phase 1 trigger, then
creates this schema only when **all six supplemental tables are absent**. If
business rows already exist in any table, a full mysqldump backup must succeed
before DDL. SQL, SHA256 and before/after metadata are recorded under
`.local-database/rank-seasons-phase3/`; backups must stay untracked.

If all six tables already exist, the tool only verifies the V003 columns, FKs,
index and triggers. An incompatible or partial legacy installation is refused;
it is never automatically renamed, ALTERed or reconciled. Check Linux identifier
casing separately rather than disabling the guard.

## Match contract

`matches` adds nullable rank_season_id (RESTRICT FK), rank_season_version,
start_roster_count, started_by (RESTRICT FK) and rating_policy. All Match times
use datetime(6). No legacy row is backfilled into a season.

Explicit start records selected users from tournament_team_members in the
existing match_participants table with result=PENDING, empty before/after/tier
history and delta=0. This is a frozen match roster, not a claim of a processed
result. Canonical uniqueness `(match_id,user_id)` and start_roster_count allow
missing/duplicate receipt detection. Result processing writes those same rows
once to WIN/LOSS with the complete audit fields, then marks rating_processed_at
and COMPLETED atomically. No second receipt or Match table is introduced.

The two new BEFORE UPDATE triggers protect started match identity/season/roster
count and committed result fields, and prevent participant identity changes or
rewriting processed histories. They do not grant a privileged SQL operator an
application-level proof of correct Sport/Season or prohibit deliberate DELETE;
service validation and the completion gate remain required.

Runtime Team Elo and finalize remain fail-closed pending approved business
policy. Do not turn a SCHEDULED row into a started row based on wall-clock time,
invent a team-average formula, disable triggers, or use upsert/INSERT IGNORE.

## Partial application, recovery and rollback

MySQL DDL cannot roll back this entire file as one transaction. On any DDL
failure stop: preserve the saved SQL hash, inspect SHOW CREATE TABLE, FK/index
metadata and trigger bodies for the objects that actually exist. The wrapper
refuses a blind replay on a partial schema. Back up existing data before a
separately reviewed **forward repair** that creates only verified missing
objects; do not fabricate an EF migration history entry or delete existing rows.

There is deliberately no automatic DROP-based down script. For an application
rollback, keep the additive schema and disable Match mutations; do not restore
the old nontransactional result writer. Restoring a backup over live data or
removing schema requires a separate reviewed recovery operation and explicit
data-retention decision. Neither operation is performed by this task.

Test fixtures have an independent ID journal. Recover only those rows:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase3.ps1 -RecoverRegistryFile '.local-database/rank-seasons-phase3/<run>/fixtures.json'
```

Recovery validates IDs, names, ownership chains and incoming FKs before deleting
fixtures. Unknown dependencies stop cleanup and leave the journal for review.
It never TRUNCATEs, resets AUTO_INCREMENT, drops schema, or edits EF history.
