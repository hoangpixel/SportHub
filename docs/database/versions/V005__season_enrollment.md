# Phase 5 — enrollment, activation proof and ordered receipts

Phase 5 extends the existing EF lineage with two additive migrations:

- `20261116035037_AddSeasonEnrollmentsAndResultSequence`: UserSeasonEnrollments,
  composite parent identities/FKs, baseline checks/immutability, RankSeasons.ResultSequence.
- `20261116040322_AddSeasonEnrollmentActivationProof`: nullable UTC activation
  completion marker, period check and companion protective triggers.

The second migration was added after the first had been applied locally. The
first applied migration was preserved. The final lineage has **14 EF migrations**,
23 EF business tables and 7 supplemental tables: 30 business tables plus history.
No Phase 1–4 migration or supplemental SQL is rewritten or replayed.

`V005__season_receipt_sequence.sql` separately adds nullable matches.result_sequence,
unique `(rank_season_id,result_sequence)`, its positive/bound CHECK and immutable
completed-result sequence trigger. Match/Tournament tables retain supplemental
ownership; no EF Match entity is introduced.

## Upgrade an existing V004 installation

Quiesce ranked writers during schema/application rollout. Run from repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase5.ps1 -Migrate
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase5.ps1 -InspectOnly
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase5.ps1
```

The effective AppDbContextFactory connection must name exactly loopback
`localhost/127.0.0.1/::1:3306/sporthub`. Preflight checks inventory, the compiled
14-ID lineage (accepting only its known 12/13-ID prefix during upgrade), model
snapshot and V003/V004 metadata/trigger bodies. Partial Phase 5 objects without
matching history are refused. No automatic down/repair/replay is attempted.

The verifier generates and saves forward migration SQL, checks its additive
scope, and records SHA256 before IMigrator applies pending approved migrations.
If business data exists, mysqldump must succeed **before the first DDL**, including
the case where EF migrations are already applied and only V005 remains. One
pre-DDL backup is retained; a later step does not overwrite it with a post-DDL
backup. Backup credentials are never printed. Artifacts stay in .local-database.

V005 initializes only when its column and trigger are absent; complete V005 is
verified. Existing partial/incompatible state stops. Verification checks types,
nullability, datetime(6), exact unique-index columns, composite FK mappings,
checks, RESTRICT rules and all five new trigger bodies against migration/SQL
source. SHOW CREATE TABLE is exported for review.

For a clean teammate database, first establish the reviewed EF lineage on a
confirmed empty `sporthub`, then initialize the supplemental versions in order.
Use the schema-only verifier modes so fixtures do not run against an intermediate
schema:

```powershell
dotnet run --project tests/SportHub.RankSeasons.Phase3.Verify -c Release -- --initialize
dotnet run --project tests/SportHub.RankSeasons.Phase4.Verify -c Release -- --initialize
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase5.ps1 -Migrate
```

Do not run schema initialization on populated/unknown databases, the old combined
supplemental export, or a different database name. Review identifier casing on
non-Windows servers separately. The Phase 5 wrapper expects V004 to exist; it
does not bootstrap unrelated database schemas.

## Enrollment contract

UserSeasonEnrollments has unique `(SeasonId,UserId)` and immutable initial
rating/tier, four counter baselines, source, activation version and UTC timestamps.
SportId is explicit. Composite RESTRICT FKs bind `(SeasonId,SportId)` to its
Season and `(UserSportRankId,UserId,SportId)` to the exact rank. Another RESTRICT
FK retains User identity. Counter sum/nonnegativity, source, initial tier and
version/time checks are enforced by MySQL.

Sources:

- FRESH_START: existing rank has zero counters at explicit activation.
- NEW_RANK: rank is created during an ACTIVE, fully activated Season.
- LEGACY_CARRY_FORWARD: explicit activation observes nonzero consistent counters.

FRESH_START describes the observed zero-counter baseline; it does not claim to
reconstruct a user's entire earlier history. Neither migration creates any
enrollment or modifies rating/counters.

UPCOMING -> ACTIVE locks Sport, Season and every rank in UserId order. It inserts
all baselines, then persists ACTIVE and EnrollmentActivatedAt in the same
transaction. Zero-rank activation still has this completion proof. An ACTIVE
legacy Season with NULL proof cannot be bootstrapped by retry, admit ranked
starts, or create a NEW_RANK enrollment. No history is silently assigned a Season.

New rank + NEW_RANK enrollment commit together under the existing Sport/Season
barrier. Same-request retries/concurrent calls do not duplicate either row.
CLOSING/CLOSED refuse new enrollment. UTC enrollment time comes from the clock,
not a caller-supplied historical timestamp.

## Counter retention policy

For enrolled finalization, snapshots contain `current counter - enrollment
baseline`. Live UserSportRank counters are **retained**, including the new
Season's results; finalization resets only rating by floor(50%) and recalculates
tier. The next Season captures the retained counters as its next baseline.

This preserves all existing totals from the observation point onward. It does
not assert that totals already reset by pre-Phase-5 code contain complete
all-time history. Earlier snapshots remain unchanged. The legacy pure-plan
overload remains for old domain contract tests; the runtime finalizer always
uses the enrollment-aware overload.

## Receipt ordering and gate

Each ranked normal/DRAW/FORFEIT completion allocates the next ResultSequence
while holding Sport/Season locks. Match, sequence allocator, Elo/counters,
participants and advancement commit or roll back together. WALKOVER/unranked
results have no Season result sequence. Completed sequence is immutable.

The candidate gate requires a complete sequence 1..N, valid frozen historical
rosters, policy receipts and matching enrollments for every current rank. Each
player chain starts at InitialRating, follows sequence rather than timestamp or
MatchId, and ends at current rating. Nonplayers must remain at InitialRating
with zero season-only counters. FORFEIT has a no-rating receipt; WALKOVER has no
rank receipt. Missing evidence, legacy unbound matches and zero bound matches
remain blocking conditions.

Runtime DI remains **UnavailableSeasonMatchCompletionGate**. There is no bypass
configuration, finalize endpoint or scheduler.

## Recovery and data retention

MySQL DDL is not atomic across the upgrade. Keep saved SQL/hashes and inspect
partial SHOW CREATE TABLE/trigger metadata before a separately reviewed forward
repair. Do not downgrade/drop enrollment evidence or modify EF history manually.
An application rollback keeps additive schema and stops ranked writes until its
counter/receipt contract is compatible.

Fixture recovery accepts the Phase 5 workspace registry only:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase5.ps1 -RecoverRegistryFile '.local-database/rank-seasons-phase5/<run>/fixtures.json'
```

IDs are recorded before commit, including production-service IDs through a
verification-only transaction interceptor. Fault interceptors journal allocated
IDs before throwing. Cleanup verifies exact ownership and incoming FKs,
including composite referenced columns, before deleting exact IDs in FK order.
Unexpected dependencies abort. No TRUNCATE, shared-Sport delete or AUTO_INCREMENT
reset is performed. Evidence export contains only owned Season/rank/enrollment/
Match/participant/snapshot data and excludes user credentials.
