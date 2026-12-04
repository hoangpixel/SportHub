# Open Play (UC08)

Open Play publishes a confirmed court booking as a joinable session. Session
creation uses the existing booking quote, availability, idempotency and payment
flow; a pending or failed payment is not visible in public listings.

## Player flow

1. Browse and filter confirmed sessions by sport, venue/court, date, keyword or
   remaining capacity. Expired and started sessions are excluded.
2. Open a session to see its schedule, venue, court, estimated per-player cost
   and joined participant names.
3. Join or leave while registration is open. The host is counted as a joined
   participant and cannot leave; cancelling the booking releases the court.
4. Create a session by choosing an available court and slot, title, level,
   player limits and a join deadline, then complete the normal checkout.

Public participant data contains names and account/Guest type, but no phone
numbers. A Guest's name is visible on the public roster; their phone is returned
only by the manager participant endpoint after permission and venue-scope
checks. Open Play participation does not update Rank history or ratings.

## API

| Method | Route | Access |
| --- | --- | --- |
| `GET` | `/api/open-play` | Public; optional filters and current-user participation status |
| `GET` | `/api/open-play/{bookingId}` | Public; confirmed session and phone-free roster |
| `POST` | `/api/open-play` | `CREATE_BOOKING`; creates through existing booking/payment flow |
| `POST` | `/api/open-play/{bookingId}/join` | `CREATE_BOOKING`; authenticated player |
| `DELETE` | `/api/open-play/{bookingId}/leave` | `CREATE_BOOKING`; authenticated participant |
| `GET` | `/api/open-play/{bookingId}/participants` | `MANAGE_OPEN_PLAY_PARTICIPANTS`; venue-scoped |
| `POST` | `/api/open-play/{bookingId}/participants/guests` | Manager permission; adds a Guest |
| `POST` | `/api/open-play/{bookingId}/participants/users` | Manager permission; adds a registered user by ID |
| `DELETE` | `/api/open-play/{bookingId}/participants/{participantId}` | Manager permission; marks a joined participant as left |

## Integrity and privacy rules

- Capacity is based on the joined participant count, including the host.
  Join, leave and manager additions/removals are serialized per booking.
- Rejoining a prior registered participant reactivates their history row.
  Leaving/removing records `LEFT` rather than deleting the row.
- Active Guest duplicates are rejected by normalized name and phone together.
  Different household members may share one phone number.
- Public DTOs never include phone numbers. Manager phone access additionally
  requires `MANAGE_OPEN_PLAY_PARTICIPANTS` and access to the booking's venue.
- Manager additions and public joins require a confirmed booking, an open
  deadline and a future start time. The host cannot be removed.

## Schema and verification

Migration `20261202155841_AddOpenPlayGuestParticipants` adds the session title
and level and upgrades or creates the existing `booking_participants` table.
It preserves legacy participant rows, supports nullable `user_id` for Guests,
and conditionally adds missing columns, indexes and booking/user foreign keys.
New foreign keys use RESTRICT semantics, and the identity check requires either
a registered user or a manager-attributed Guest. The FK guard does not change an
existing FK's delete rule, so verify any pre-existing participant FKs already
use RESTRICT before applying the migration. `Down` deliberately refuses to run
because reversing the migration would discard participant history.

The migration has not been applied to MySQL. The development database is not
safe to update until its schema and `__EFMigrationsHistory` are independently
verified: migration `20260914071710_AddBookingPaymentReviewTables` creates the
booking/payment tables, so missing history for that migration can cause table
creation failures even when those tables already exist. The Open Play guards do
not repair or bypass that older history inconsistency.

For validation, use a separate disposable MySQL database with the same provider
and server version, apply the known-good predecessor migrations, inspect the
resulting schema/history, then apply the Open Play migration once and verify
columns, indexes, constraints and foreign-key delete rules. Also seed a legacy
participant table with registered rows before applying it, and verify those
rows remain readable. Do not use the development, shared or production database
for this validation. An existing orphan participant row, duplicate registered
participant, invalid identity row, or `NULL joined_at` can make adding the
corresponding constraint/index or normalizing the timestamp columns fail; the
migration intentionally does not delete or rewrite those rows.

Focused checks:

```powershell
dotnet test backend\SportHub.API.Tests\SportHub.API.Tests.csproj --no-restore --filter FullyQualifiedName~OpenPlayServiceTests
npm --prefix frontend\sporthub-user test
```

The backend tests cover visibility, capacity races, participant history,
Guest deduplication, manager venue scope, host/deadline rules and no Rank
side-effects. The frontend tests cover loading/empty/error states, Join
success/failure, public phone privacy and access-control UI assertions.
