# Venue map data audit - 2026-11-19

## Observed API and data

Read the running API using `GET http://localhost:5170/api/venues` (no authentication or writes).
The response is an unpaginated array, not the court pagination contract. All three returned venues are active.
The entity and migration snapshot store nullable decimal(10,7) coordinates. The public controller projection
already exposes latitude, longitude, isActive and totalCourts, with no Take/Skip limit. No schema migration is needed.

| Source | ID | Name | Address | Latitude | Longitude | Map status |
| --- | --- | --- | --- | --- | --- | --- |
| Running public API | 1 | Bà Triệu Arena | 2 Võ Văn Ngân | null | null | Excluded: both coordinates missing |
| Running public API | 2 | Real Marid | 22 Phạm Văn Đồng | null | null | Excluded: both coordinates missing |
| Running public API | 3 | Barcelona | 112 Kha Vạn Cân | 10.8462918 | 106.7506357 | Included using the existing saved pin |
| DataSeeder source | Not fixed | CLB Thể Thao Rạng Đông | 123 Đường số 7, Phường Linh Trung | null | null | No verified coordinates supplied |
| DataSeeder source | Not fixed | Sân Bóng Chảo Lửa Sài Gòn | 30 Phan Thúc Duyện, Phường 4 | null | null | No verified coordinates supplied |

Seed definitions and current API rows are separate observations; do not assume the original seed names still
match records edited by users. Inactive records are not exposed by the public API and were not enumerated.
The existing Barcelona pin is preserved, not independently re-geocoded or certified as its exact building.
Some current ward strings are inconsistent with the address (including `adsfaaaaa`); do not guess a location from them.

## Root cause and fix

- One marker for these three API records is correct: two have no coordinates. Neither DTO mapping nor range filtering loses a valid pin.
- A separate frontend bug passed `filteredVenues` into the map. Keyword/sport/ward list filtering could remove otherwise valid venues even with all map areas selected.
- The map now always receives the complete API venue collection, independent of list search, sport, sort and page. Only the explicit map area (city/district/ward) restricts markers.
- All areas clears area restrictions; one marker centers at zoom 15, multiple markers fit bounds, none resets to Vietnam.
- Footer counts are calculated from the same active collection as the markers, including zero missing records.
- OpenStreetMap attribution, popup name/address/court count and detail links remain unchanged.

## Counts before / after

| Dataset | Active | Valid coordinates | Missing/invalid | Markers before | Markers after |
| --- | ---: | ---: | ---: | ---: | ---: |
| Running API, all areas | 3 | 1 | 2 | 1 (reported UI) | 1 (current data mapping) |
| Regression fixture, API collection larger than a list page | 125 | 125 | 0 | Could be limited by the list subset | 125 |

Live Node audit logged API=3, active=3, valid=1, missing/invalid=2, markers=1, marker IDs=[3].
These counts cannot legitimately become three markers until two real locations are supplied.

## Coordinate seed / backfill

Preferred: Owner/Admin edits the exact venue, opens Add Location, selects its verified real location in Vietnam,
confirms, then saves the venue form. Merely confirming the map does not persist it. Repeat for IDs 1 and 2.
Correct misleading address/ward data when verified; the map does not silently alter addresses or existing pins.

For database maintenance, `docs/database/backfill-venue-coordinates.sql` is an explicit seed-update template.
Fill venue ID, exact current name/address, and both coordinates verified from the real venue. All parameters
default to NULL so an unconfigured script updates nothing. It only fills missing/invalid pairs and never
overwrites a valid existing pair. It locks/previews the target and defaults to ROLLBACK; change the final
statement to COMMIT only after verifying the target and coordinates. Use a privileged maintenance connection,
not a public API endpoint. The script was provided but not executed against the user's database.

Do not substitute district/city centers or random nationwide coordinates. The two original seed definitions
remain unlocated until verified pins are available; rerunning DataSeeder does not repair edited existing records.

## Validation

- Frontend `npm test`: 56 passed, 0 failed (rerun outside sandbox after spawn EPERM).
- Frontend `npm run build`: success; existing large-bundle warning remains.
- Backend `dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj --no-restore -c Release -p:UseAppHost=false`:
  114 passed, 1 skipped (existing MySQL test requires SPORTHUB_TEST_MYSQL), 0 failed.
- Backend regression verifies the public API returns 127 active records without a frontend-page limit.
- Frontend tests verify 125 markers for 125 valid active records, no list-page truncation, ward/all-area filtering,
  optional/invalid coordinates, numeric coordinate strings, zero coordinates, counts, popup and viewport wiring.
- `git diff --check`: no whitespace errors.
- Live API data mapping was checked; browser click/zoom interaction was not exercised in this run.

No court, booking, schedule, match, payment or tournament behavior was changed.
