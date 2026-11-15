# Module 2 implementation and verification

Updated 2026-11-03. Owner: Person 2 (Huy).

The current requirement-by-requirement acceptance checklist is
`CHECKLIST_NGUOI_2.md`, based on `D:/NET/BB_DoAn_QuanLySportHub_Nhom12.docx`.
This module does not implement every function of the entire registration document.

## Delivered

- Public court search/filter/sort/pagination, venue/court details, weekly schedules,
  applicable prices and actual Booking/Match availability using real APIs.
- Owner/Admin venue and court management with cross-owner enforcement; safe sport
  changes only before Booking/Match history and create-time status preservation.
- Searchable Owner selection; management filters by venue, sport and status.
- Price filters by time/price text, weekday, active state and effective date.
  Saving always preserves rows hidden by filters.
- Admin-only shared time slots with overlap/history guards and serializable writes.
- Venue-to-Staff assignments, revocation and reactivation; active role/account and
  assignment rechecked for Staff operations, rather than trusting JWT alone.
- Scoped operational state, current-slot check-in of CONFIRMED bookings, recorded
  session start/finish actors and overdue-session protection.
- Minimal real PRIVATE reservation adapter: authenticated writes, server prices,
  unit-price snapshots, transaction/row locking, idempotent retries and PENDING
  receipt. Scoped operators can confirm/reject PENDING bookings by code.
- No navigation to mock payment. No automatic paid status, voucher, OPEN_PLAY,
  expiration, full cancellation/refund or full booking-management replacement.

## Persistence and safety

Current database is `sporthub_db`. The earlier schema reconciliation is documented
in `database/DATABASE_INTEGRATION.md`. The new migration
`20261103100447_AddVenueStaffAndCourtOperations` adds only two tables,
`venue_staff_assignments` and `court_use_sessions`; existing tables/data are retained.
There are now 33 tables and seven EF history entries in the local integrated setup.

A full backup was taken before application at
`.local-database/module2-operations-20261103_171327/sporthub_db.sql`.
Test records were created only in `sporthub_module2_verify_20261103_171327`.

`CourtWriteLock.BeginAsync` locks the court row in a serializable transaction.
Reservation, court changes, schedule/price updates and operational writes use it.
Venue closures use serializable prechecks. Duplicate-key, lock-timeout and deadlock
errors produce HTTP 409, not false success. Clients must retry/reload deliberately.
Booking/Match writers in other modules must use this same locking protocol.

`CourtUsageReader` assumes local Vietnam dates/times for Booking/Match, with
half-open intervals. Excluded Booking statuses: CANCELLED/CANCELED/EXPIRED/REJECTED.
Cancelled Matches are excluded. Unknown occupancy fails closed. Court-use session
timestamps are UTC. An overdue unclosed session blocks future occupancy until
explicit finish. A current confirmed booking is required for check-in; a scheduled
reservation alone is displayed as RESERVED, not IN_USE.

Court sessions have unique active-court and booking-detail indexes. BookingDetailId
is an adapter-level reference, not a new EF mapping or physical FK to the supplemental
Booking table. The booking module must not delete historical details referenced by
sessions. Multi-court bookings are deliberately not processed by this adapter.

## Startup and demo

Normal startup seeds roles/permissions and Development users/sports. The new
OPERATE_COURTS permission requires restarting the backend and obtaining a fresh JWT.
It does not give Staff global scope. Optional Development `SeedDemoVenues=true`
uses actual Owner-role and sport lookups rather than hard-coded IDs. It was not
run against the main database during this implementation.

## Verification performed

- 58 tests passed with SPORTHUB_TEST_MYSQL configured (no skipped tests).
- MySQL cases cover double reservation, schedule-versus-reservation race, shared-slot
  concurrency, real Match occupancy/cancellation, assignment/revocation and check-in.
- `scripts/verify-module2-http.ps1`: 34 real HTTP/JWT requests passed, including two
  Owners, Admin, Staff and User; cross-owner 403, revoked Staff 404, anonymous 401,
  idempotent booking retry and conflict 409.
- Browser: real API catalog; Owner management and Staff revoked-scope view; filtered
  price save/reload retained data. Price UI checked at 1366px desktop and 390px mobile
  without horizontal overflow; no console errors observed in the inspected view.
- Backend and frontend builds passed. Existing frontend bundle-size warning remains.
- EF CLI 10.0.7 warns that runtime 10.0.11 is newer; migration application succeeded.

Run normal tests/build from the repository root. The MySQL test is skipped unless
SPORTHUB_TEST_MYSQL targets a migrated disposable sporthub_module2_verify_* database
with supplemental tables. Tests intentionally write fixtures and do not delete the
database. Refer to the checklist for exact commands and limitations.

## Team integration still required

Person 3 should consolidate the minimal reservation adapter with the complete
Booking/Payment/Voucher/OPEN_PLAY workflow, including expiration of PENDING holds.
Person 4 should adopt court-row locking for Match writes and agree status/time
semantics. The existing mock dashboards, review/payment and tournament pages are
not counted as completed by these changes. A read-adapter fixture test does not
prove that another branch's Match writer is concurrency-safe.
