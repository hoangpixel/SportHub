# Merge develop into feat/booking-payment-review — 2026-11-29

Resolved 15 conflicted files after comparing the common ancestor, Booking and develop index stages. Booking remains API-backed: select actual slots and prices, confirm the quote, create the pending booking, then create/reload PayOS payment. Cancellation remains inside the payment card; adjacent display ranges do not change slot IDs, prices or payment payloads. Develop's theme changes, court timeline and staff contract flows are retained.

Integration fixes:

- Court completion retains the booking lifecycle endpoint and owner entitlement filter. Booking visibility uses the same effective staff contracts as court operations; MySQL verifies visibility disappears after assignment revocation.
- Staff employment contact queries use EF's Booking/BookingDetail mappings instead of develop's incompatible legacy SQL column names.
- The shared court timeline preserves peak/unknown metadata and exact slot identity where a timeline segment matches a real slot. Mixed-duration rows retain their own slots and prices.
- Migration expectations retain AddBookingCreator, PayOS, review edit timestamps, notification outbox and AddOwnerContracts (40 migrations). Snapshot/model equality passes. The snapshot required no edit; Program retains PayOS services alongside contract scope and worker registration.
- Adapted tests for the new controller dependency, map stylesheet, scoped support API and timeline gaps. The local configuration regression checks the tracked Development settings instead of a nonexistent appsettings.json.

## Validation

| Check | Pass | Fail | Skip |
| --- | ---: | ---: | ---: |
| Backend full suite | 1984 | 0 | 20 |
| Module2 MySQL tests on disposable clone (two tests skipped in the full suite above) | 2 | 0 | 0 |
| Frontend full suite | 855 | 0 | 0 |

Unique backend coverage across both runs: **1986 passed, 0 failed, 18 skipped**. Remaining skips require separate database/harness opt-ins; they were not represented as executed. Backend compilation and frontend production build pass. Vite retains the large-chunk advisory.

## Database and demo

- Backed up sporthub_db and restored it into a new sporthub_module2_verify_20261129_* clone. Verified restoration checksums, applied AddOwnerContracts, then verified all original-column hashes remained unchanged and pending migrations were empty. Source database checksums remained unchanged.
- Backed up sporthub_development before migration/demo writes. Ran the merged API temporarily on port 5191 with process-only PayOS demo flags; stopped that process afterward. Local .env, User Secrets, existing API processes and PayOS configuration were not edited.
- Real HTTP demo: admin quote/create for another account preserved UserId and CreatedByUserId; two adjacent slots cost 160000 VND, a 10% voucher reduced the total to 144000 VND; PayOS returned a QR with IsDemo=true; GET payment reloaded the same transaction in PENDING state. No transfer or simulated paid webhook was performed.
- Real HTTP demo: created a review on an explicit completed demo fixture, edited it to four stars, rejected another user's edit with 403, and checked both public court and venue summaries at 4 stars / 1 review.
- Demo fixtures, pending demo payment links and backups are retained locally for inspection. These checks exercise HTTP and database behavior; they do not constitute a browser visual acceptance test.

Private evidence and database backups remain under .local-database/merge-20261129/ and .local-database/merge-demo-20261129/. Existing untracked audits and requirements documents are excluded from the merge commit. No push or PR merge is performed.
