# V004 — frozen tournament registration and classified Match results

V004 is additive **supplemental SQL**, after V003. EF continues to own 22 business
tables and exactly 12 migrations. The seven supplemental tables bring the total
to 29 business tables (30 including EF history). Do not add these tables to the
EF model, replay V003, or edit migration history.

## Apply and verify

From repository root, using the existing effective AppDbContextFactory configuration:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase4.ps1 -InitializeSchema
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase4.ps1 -InspectOnly
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase4.ps1
```

Initialization applies only when V003 is intact and every V004 column, table and
trigger is absent. An already complete V004 installation is verified, never
replayed. Missing/partial/incompatible state stops before fixture work. A fresh
developer database needs the existing EF migrations, then the guarded Phase 3
initialization, then Phase 4 initialization. Review identifier casing separately
on servers other than the tested Windows MySQL 8 configuration.

The target guard accepts only loopback port 3306, database exactly `sporthub`.
Preflight inventories rows, verifies all 12 EF IDs/model and existing protective
triggers, and refuses duplicate legacy `(TournamentId,UserId)` roster entries or
orphan mappings. If any business rows exist, a full `mysqldump` backup must succeed
before DDL. Passwords are passed through a child-process environment variable,
never printed. Artifacts/backups stay untracked in `.local-database/`.

## Data changes and compatibility

- `tournament_roster_nominations` contains editable-before-approval nominations,
  separately from the frozen roster. Three RESTRICT foreign keys retain its
  registration, player and nominator identity.
- `tournament_teams` adds nominator/reviewer/freeze metadata, roster count and
  SHA256 of sorted invariant `UserId:Rating:Tier` records. Approved identity,
  status, seed, snapshot hash and audit metadata cannot be updated.
- `tournament_team_members.tournament_id` is derived from its existing parent
  relationship, then made NOT NULL. This structural lineage population creates
  no ratings, approval evidence, matches or Season binding. A unique
  `(tournament_id,user_id)` prohibits representing two teams in one tournament.
  Composite FK `(tournament_team_id,tournament_id)` references the corresponding
  unique parent identity. No unique `(UserId,SportId)` is added to TeamMembers.
- Existing APPROVED legacy registrations keep NULL freeze metadata. They cannot
  start new matches without a separately reviewed business migration; V004 does
  not fabricate historical roster approval. Existing result classification also
  stays NULL and fails evidence validation.
- `matches` adds classification, rating outcome, completed-audit timestamp,
  forfeiting team/reason and separate tie-break winner/type/actor/time. Scores
  remain nullable: administrative results store NULL, never a synthetic score.
  Three new RESTRICT FKs retain administrative/tie-break references.

There are 27 FKs across the original six supplemental tables, plus three in the
new nomination table. The existing V003 Match/participant triggers and Phase 1
snapshot trigger remain unchanged. Six companion triggers freeze approved
registration, roster updates/inserts, nomination updates/inserts and committed
new Match result fields. Verification checks trigger bodies against the versioned
source, required types/time precision, unique/composite keys and SHOW CREATE TABLE.

Triggers do not prohibit a privileged SQL operator from deleting historical
rows. There is no roster amendment/delete API in V1. Stored count/hash and receipt
checks fail closed when evidence is missing or altered; they do not claim to
authenticate a malicious DBA who can replace triggers. Use restricted runtime DB
credentials operationally.

## Failure and recovery

MySQL DDL is not atomic across this file. On failure preserve the saved SQL/hash,
inspect SHOW CREATE TABLE and trigger bodies, and prepare a reviewed forward
repair of only the missing compatible objects. Never drop/recreate or blindly
rerun a partial version. There is no automatic destructive down script. An
application rollback keeps additive schema and disables Match mutations; do not
restore the pre-audit result writer.

Fixture cleanup accepts only the workspace registry:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase4.ps1 -RecoverRegistryFile '.local-database/rank-seasons-phase4/<run>/fixtures.json'
```

Fixture parent IDs are journaled before commit. A verification-only transaction
interceptor journals service-generated Tournament/registration/roster/Match IDs
before commit. Recovery can discover an uncertain committed response only under
owned Sport + actor + exact fixture name prefix, then journal exact child IDs.
Cleanup validates identities and all incoming FK dependencies, deletes exact
registered IDs in FK order, and aborts on unknown dependencies. It never resets
AUTO_INCREMENT, truncates tables, or deletes by a shared SportId.

## Runtime prerequisite

Deploy V004 before the Phase 4 API binary. Team Elo policy is
`TEAM_ELO_AVG_FULL_DELTA_V1`; every selected player receives their full side delta.
Administrative no-rating uses `ADMIN_NO_RATING_V1`, completed audit marker and
no `rating_processed_at`. Every Single Elimination draw, including the final,
requires an explicit audited tie-break decision; Elo remains DRAW.

The production finalize gate stays `UnavailableSeasonMatchCompletionGate`.
Passing Team Elo/roster tests does not establish Season enrollment or a baseline
for imported rank counters. No finalize endpoint or scheduler is added.
