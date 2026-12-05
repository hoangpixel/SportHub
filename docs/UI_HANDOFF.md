# SportHub .NET → J2EE UI handoff

Reviewed 2026-12-02 on `feat/j2ee-ui-parity`. The original UI checkpoint describes presentation and shared Rank initialization changes. Its verification did not run migrations or restart the runtime. The separately approved fresh-database Seeder checkpoint below adds backend-only initialization and records its subsequent isolated runtime acceptance. Neither checkpoint edits J2EE.

## Fresh Development Seeder checkpoint — 2026-12-02

Implementation: `backend/SportHub.API/SportHub.API/Data/Seed/FreshDevelopmentAccountsInitializer.cs`; focused tests: `backend/SportHub.API.Tests/FreshDevelopmentAccountsTests.cs`. This is a .NET Development bootstrap feature, not UI logic to copy into J2EE.

Implementation/test commit: `14111ff86383e68be5491eb9d5fa1a3bb30352a4` — `feat(seed): initialize demo sports and player ranks on fresh development database`.

- Retains the existing Development-only opt-in, exact migration/table inventory, trigger visibility, fresh-business-table checks, named lock, single Serializable transaction and journal authority. The trigger write-table guard now also covers Sports and UserSportRanks.
- Creates Football, Basketball, Volleyball, Badminton, Tennis and Pickleball through SportService validation and CreateSportRequest defaults: ACTIVE, default match duration 60 minutes. No migration changes or direct SQL Rank inserts.
- Uses the existing RankInitializationService once for the new population. Twenty USER accounts and one OWNER receive six ranks each (126 total); pure ADMIN/STAFF receive none. Initial RatingPoints is 0, RankTier IRON and match/win/loss/draw counters are 0. No Season, Enrollment, Team or Tournament is created.
- New journals retain the existing format with an explicit `InventoryVersion=1` extension, storing exact Sport and Rank identities alongside account/profile/role-link IDs before database commit. COMPLETE restart verifies saved identities without creating missing rows, changing ratings/counters/timestamps or rewriting the journal.
- Existing accounts-only COMPLETE journals (`InventoryVersion=0` or absent) are **not automatically upgraded, reseeded or repaired**. This feature does not catch up an existing database. Pending, IN_PROGRESS or UNKNOWN outcomes still require owner reconciliation; never delete a journal or retry to force completion.

Private local configuration (values are not committed): Development environment, `DemoAccounts__AutoSeedOnFreshDatabase=true`, a configured `DemoAccounts__SharedPassword` and `ConnectionStrings__DefaultConnection` for the explicitly chosen new local database. Existing password behavior is unchanged; no default password is added. The initializer never applies migrations. Apply the reviewed migration chain separately before startup, without enabling another seed workflow or Season automation. Keep local `.env`, credentials, bootstrap journals and runtime logs out of Git.

Verification evidence, not rerun for the commit/push task:

| Gate | Result |
| --- | --- |
| Focused FreshDevelopmentAccounts + RankInitialization tests | 83 PASS / 0 FAIL / 0 SKIP; isolated InMemory/recording evidence, not native MySQL acceptance |
| Backend Release build / diff check | PASS |
| Live target, independently checked for EF design-time and runtime | 127.0.0.1:3306/sporthub_seed_test, MySQL 8.0.46, expected server UUID matched |
| Pre-migration state | No tables/views, triggers, routines or events; no bootstrap journal |
| Migration readback | Exact 41/41 compiled IDs through AddBookingContactPhone; 58 expected tables; business rows empty before bootstrap |
| Automatic seed SQL readback | 23 accounts, 23 profiles, 23 role assignments; USER 20 / ADMIN 1 / OWNER 1 / STAFF 1 |
| Sports / ranks | Six ACTIVE Sports, 21 ranks per Sport; USER 120 / OWNER 6 / ADMIN 0 / STAFF 0; no duplicate pairs |
| Initial ratings / other inventory | All 126 Elo 0, IRON, counters 0; Season/Enrollment/Team/Tournament all 0 |
| Startup / journal | Swagger HTTP 200 at localhost:5170; journal COMPLETE |
| Same-binary restart | Inventory unchanged; all Rank fields including CreatedAt/UpdatedAt and the journal hash unchanged |

The rank fingerprint including timestamps was `0A68B725D1AF55C2689017B15F2F94AAD98990B1C08E4D5BD9069C55EB3D2FE8` before and after restart. The journal SHA-256 remained `A6A7C4CCED6A3EF642B9FF983F7AA7D1012D115C798F9D995578B37AD8A33821`. Local-only evidence is under `%TEMP%/SportHub-Fresh-Seed-Runtime-387e42064ef8415f8e9f68b804d3eb08/`: `runtime-acceptance.json`, SQL readbacks, process identities and artifact hashes. These artifacts are not committed.

SupportNotifications and SupportEmail were disabled **only through the acceptance process environment**; no default configuration or Support delivery policy was changed. No SMTP test was performed. The initial EF invocation failed during Debug build because the old backend locked its apphost; no migration SQL ran then. After stopping the verified old N3 process and reconfirming the target remained empty, all migrations completed. A TEMP-only readback comparison was corrected to compare parsed JSON array values instead of formatting; the accepted Seeder source was unchanged throughout runtime acceptance. Native crash/uncertain-commit fault injection was not performed; fail-closed journal recovery remains mandatory.

## Final checkpoint status (commit/push gate)

The checkpoint includes the separately approved Rank initialization implementation as well as this UI. The initial verification found 875 PASS / 8 FAIL: six password-page cases had a stale `ProfileSidebar` mock, and two Venue cases lacked current review imports. The owner approved adapter-only corrections. `google-profile-hotfix.test.mjs` now supplies the shared AccountLayout wrapper. The Venue adapter supplies VenueRating and an explicit review-service stub that throws if called in its facility-only fixture. No production Venue/authentication logic was changed. All 19 assertion lines in the Google/profile file and all 9 in the Venue file remain identical to the base commit; no test was removed, skipped, renamed or weakened. The repaired files execute **10/10 PASS**, including all six password cases and both Venue cases.

**Final verification: 883 frontend PASS / 0 FAIL / 0 SKIP**, using bounded concurrency 4 and a 60-second per-test timeout. Frontend production build passed with the existing chunk-size warning; diff check passed. Backend Release build and the focused RankInitialization/GoogleAuthentication tests passed **40/40** during the preceding checkpoint, with no subsequent backend edits. Focused frontend 87/87 and repaired-adapter 10/10 runs overlap the full suite and are not additional unique cases. Runtime acceptance is historical evidence and was not replayed. No database, migration, seeder or SMTP action was executed. The legacy DevelopmentDemo2026 change only opts out of shared Rank initialization because that existing guarded workflow journals its ranks itself; this is not a new Sports/demo seeder feature.

There are 42 reviewed source/test/doc candidates, including the two repaired adapters. `.qa-cache`, ignored local configuration/credentials, dumps/logs/TEMP evidence, historical HOLD artifacts and the separately preserved Mapbox stash are excluded. Credential-pattern hits in candidates were synthetic offline authentication-test passwords; no live credential was identified in the candidate changes. Historical credential exposure remains an acknowledged unresolved risk; rotation is not asserted.

The feature branch was based on `6123da4f99f08385a05324bc2f62e46b740fc7f0`; origin/develop advanced independently during fetch. No merge/rebase is part of this checkpoint. No remote `feat/j2ee-ui-parity` existed at preflight. Use the final checkpoint documentation commit (which contains this handoff) as the cross-stack port reference; confirm its full SHA against origin after push.

Checkpoint source commits:

- `23459984463793a6c19156685c8f16fb0c6d1639` — `feat(rank): initialize player ranks for accounts and sports` (9 files).
- `829fe6d7e182a6a8e42f6a628eefb91b3e684eec` — `feat(ui): finalize leaderboard team and profile presentation` (30 files).
- `d3fe2ec80f3bba9dbde60963da2c36e847c89609` — `test(frontend): align mocks with shared components` (2 files).

The following `docs(ui): document cross-stack UI parity handoff` commit completes the 42-file checkpoint. Its own SHA is intentionally obtained from Git rather than embedded recursively in this file. No dependency versions, migrations or Tournament production files were changed by these commits.

## Cross-stack source map

Paths below are relative to `frontend/sporthub-user/src/`. Tournament files already exist in the base commit; they were inspected for handoff only and are not modified by the UI-parity checkpoint.

| Port area | Actual .NET frontend files/components | Dependencies and boundaries |
| --- | --- | --- |
| 1. Leaderboard | `user/pages/leaderboard.jsx`: `LeaderboardPage`, `SportLeaderboard`, `LeaderboardView`, `PersonalRankCard`; `components/shared/season-ui.jsx`: `Standings`, `SeasonSummary` | `services/seasonService.js`, `profile-season.js`, SportPicker/SeasonPicker, rank assets/appearance; keep live vs final snapshot semantics. |
| 2. Tournament listing | `user/pages/tournaments.jsx` → `components/tournaments/TournamentWorkspace.jsx`: `TournamentWorkspace`, `TournamentList`, `Cover`; Admin list: `admin/pages/tournaments.jsx` | `services/tournamentService.js`, `venueService.js`, `tournament-workflow.js`, authz, filters, fee/date/status display. Admin list has its own permissions and actions. |
| 3. Tournament detail | Same workspace: `TournamentDetails`, `MyRegistrations`, `RegistrationCounts`; Admin: `admin/pages/tournament-detail.jsx` | User route reads `id` through `useParams`; Admin also composes `admin/components/tournament-workflow.jsx` and `admin/components/tournaments/tournament-form.jsx`. Preserve server capabilities and registration lifecycle. |
| 4. Results button | `TournamentDetails` in `TournamentWorkspace.jsx` | `setView('bracket')` switches presentation. Label is “Sơ đồ nhánh đấu” while registration is open; otherwise “Xem kết quả” for COMPLETED or “Xem lịch thi đấu”. It does not complete a tournament or generate a bracket. |
| 5. Bracket | Workspace: `TournamentBracketView`, `pendingKnockout`; `admin/components/tournaments/bracket.jsx`: `Bracket`, `BracketConnectors`, `MatchCard`, `TeamRow` | `getTournamentBracket` from venueService; DOM refs, SVG paths, ResizeObserver, `nextMatchId`/`nextMatchSlot`, match statuses, group vs knockout rows. Detailed gates below. |
| 6. Winner celebration | `components/tournaments/ChampionCelebration.jsx`, `ChampionStageEffects.jsx`, `champion-celebration.css` | React lazy/Suspense/portal/hooks; `canvas-confetti`, `three`, `@react-three/fiber`, `@react-three/drei`, `@react-three/postprocessing`. Procedural shaders/CSS, Trophy fallback and the winning team's API logo; no separate video asset. |
| 7. User Teams | `user/pages/my-teams.jsx` → `components/teams/TeamWorkspace.jsx` | `teamService.js`, `teamActions.js`, authz, TeamLogo/TeamLogoPicker, existing membership confirmation; current-rank summary is a separate view, not a Team Elo calculation. |
| 8. Admin Teams | `admin/pages/teams.jsx` → the same TeamWorkspace with `admin` | Admin presentation must retain API `canManage` and active-team gates; Admin mode is not authority to impersonate an owner. |
| 9. Invitations | `components/teams/TeamInvitations.jsx`, TeamWorkspace tabs/modal | Existing pending/my pagination and accept/decline/cancel contracts; UserAvatar, AvatarPreview, PrivateTextPreview, Badge, Dialog. No team logo as recipient avatar. |
| 10. Profile | `user/pages/profile.jsx`, `user/components/profile-rank-summary.jsx` | userService, original default Rank card, avatar upload/save/cancel, field validation; Google-link UI is hidden here without removing the linking contract. |
| 11. Personal matches | `user/components/personal-match-history.jsx`: `PersonalMatchHistory`, `MatchHistoryTable`, `MatchEloMovement`, `HistoryText` | `seasonService.matches`, six columns, receipt-only Elo/tier, signed numbers, search filters and mobile cards. |
| 12. Seasons and modal | `user/pages/profile-history.jsx`: `SeasonHistoryTable`, `SportAccountHistory`, `MatchHistorySummary`; `user/components/profile-season-history.jsx`: `ProfileSeasonEntry` | `profile-season.js`, seasonService, 720px shared Dialog, win rate, final snapshot/reset output and missing-evidence semantics. |
| 13. Shared shell/previews/inputs | `user/components/account-layout.jsx`, `.css`, `account-sidebar.jsx`; `components/shared/avatar-preview.jsx`, `image-preview.jsx`, `rank-emblem.jsx`, `private-text-preview.jsx`, `player-preview.jsx`, `sport-picker.jsx`, `searchable-select.jsx`; `components/ui/dialog.jsx` | React Router, Base UI popover/combobox/dialog, lucide-react, Tailwind tokens, `rank-assets.js` and PNGs in `assets/ranks/`, `rank-appearance.js`, existing rank CSS. Preview portals/collision handling and 230px image area must survive porting. |

### Tournament bracket gates and four-team cases

`TournamentBracketView` separates API rounds using `groupName`. Actual knockout presentation requires `bracketType !== 'ROUND_ROBIN'` and at least one non-group round. There is **no generic frontend `approvedTeamsCount >= 4` gate** that can manufacture a bracket. A four-or-more-team knockout needs real backend rounds/matches and correct linkage. Bracket sorts rounds by `roundNumber` and matches by `matchNumber`; for up to three rounds it renders mirrored quarter/semi branches around the final; more than three rounds uses sequential columns. Third-place matches are separated through `isThirdPlace`.

Before real knockout rounds exist, `pendingKnockout` can show explicitly labelled projected slots: two groups produce two semifinals (four qualifiers), final and third-place placeholders. A single group produces a projected final only with `options.hasFinal` and exactly 3 or 5 approved teams. Other shapes return no projection. These placeholders are not persisted fixtures or permission to start matches. Cancelled tournaments suppress projections and champion selection. Round-robin results remain group/fixture presentation; Java must retain its own authoritative tournament engine.

### Winner-effect trigger, lifetime and cleanup

The user bracket view selects the non-group round whose trimmed lowercase name is exactly `chung kết`, then its first match. Celebration requires a non-cancelled tournament, that final match `COMPLETED`, and `winnerTeamId` matching `team1Id` or `team2Id` with a display name. It is not triggered simply by four participants, opening a list or a client-side score guess. Preserve/migrate this explicit final identity rule; do not silently treat a different J2EE localized round name as the final.

`ChampionCelebration` uses a sessionStorage key scoped by viewer/tournament/final/winning team, opens once per key and exposes “Ăn mừng” to replay the visual effect. It portals to document.body, dismisses after 3600ms or Escape, and schedules confetti bursts at 500/930/1360ms relative to the visual epoch. Cleanup cancels dismissal/burst timers, removes the Escape listener, marks lazy work cancelled and resets the confetti instance. Unmount closes the effect; it does not mutate results.

Reduced-motion skips confetti/3D effects and CSS supplies reduced-motion rules. `ChampionStageEffects` uses procedural buffer geometry/shaders, React Three Fiber lifecycle, performance monitoring (DPR can fall to 1), Bloom and an error boundary/CSS stage fallback. No manually created standalone renderer or independent application RAF loop is present; Fiber owns its frame loop and declarative resource lifetime. Real GPU/device stability remains a manual acceptance concern, not a source-level guarantee. Bracket connector ResizeObserver is disconnected on cleanup. Preserve these ownership boundaries rather than copying effects without teardown.

### API/DTO adaptation rules for Java

- Treat domain team IDs, tournament registration IDs, match IDs and User IDs as different identities. Map `team1Id/team2Id/winnerTeamId`, logo/name/score fields, `roundNumber`, `matchNumber`, `nextMatchId`, `nextMatchSlot`, `isThirdPlace`, `groupName` and tournament format/options explicitly from the actual J2EE DTOs.
- .NET workflows use uppercase state strings (`REGISTRATION_OPEN`, `REGISTRATION_CLOSED`, `ONGOING`, `PAUSED`, `COMPLETED`, etc.) and server permissions/capabilities. Map Java enums, endpoints and pagination rather than copying mutation calls or frontend-only permission assumptions.
- Rank policy, Elo formula, Season transactions/finalization/reset, roster freezing, result evidence and Google/account identity remain backend-owned. Port visual effects and layout, not backend decisions or mock fixture data.
- Existing frontend package.json/lockfile already declare the animation dependencies; no dependency or Tournament implementation change is added in this checkpoint. J2EE must review compatible dependencies/build integration separately.

## Final `/profile` presentation pass

- Account shell, navbar-matched width, sidebar and padding stay unchanged. The overview restores the original flexible-info/auto-rank grid from xl, centered vertically with a 24px gap and 48px horizontal padding applied only to the overview at xl. Smaller screens stack without that extra padding. Avatar is restored to 80px, with existing preview and upload controls retained. Full name, username and email use shared ellipsis/full-text previews.
- The rejected `profile-compact` variant was removed. Profile again uses the pre-polish default Rank card, including its original title/selector/history link and shared 88px RankEmblem with 230px hover preview. No shared RankEmblem/ImagePreview implementation changes. Team variant, Leaderboard and historical views remain unchanged.
- Profile form inputs/select triggers are scoped to 44px height. Validation, values, upload/save/cancel handlers are unchanged.
- Profile no longer imports/renders `GoogleAccountLink`. Its component, backend endpoint, authentication/linking contracts and business tests remain available and unchanged. This is UI removal only.
- This pass: **39 focused tests PASS**, production build PASS, diff check PASS. Native Edge **12/12 Profile fixture scenarios PASS** at 1280/1366/1440/1920/820/390px in light/dark, checking vertical alignment/stacking, 44px fields, absence of the Google/password UI and unchanged account geometry. The subsequent restoration review separately exercises native mouse hover on Rank/avatar (230px) and username/email text previews; repeated cases are not summed. Fixture evidence is not a live account mutation test. Run `node tests/ui-polish.browser.mjs --profile-only` for this focused browser pass.
- That earlier pass awaited owner visual approval; the owner subsequently approved this checkpoint. Earlier verification below belongs to its respective review phase and is not added to these counts.

## Components

| File under `frontend/sporthub-user/src/` | Change |
| --- | --- |
| `components/teams/TeamInvitations.jsx` | Full-width invitation rows, recipient avatar/initials, truncated recipient name with accessible full-text preview, sender/time, pending badge, existing confirmation actions. |
| `components/teams/TeamWorkspace.jsx` | Invite button alongside member/invitation tabs; pending counts read from existing paginated endpoints, gated by the existing `canManage` contract. Same component serves User/Admin. |
| `user/components/account-layout.jsx` and `.css` | One shared max-w-7xl (1280px) outer container, matching the existing navbar with px-4/sm:px-6/lg:px-8, a 256px/minmax(0,1fr) desktop grid and stable scrollbar gutter. Both history tables share centered cells and 12px padding. |
| `user/pages/profile.jsx`, `user/pages/change-password.jsx` | Reuse the same account grid, header spacing and p-5/sm:p-6 card padding. Password submission/verification behavior is untouched; only its duplicated layout wrapper was replaced. |
| `user/pages/profile-history.jsx` | Same outer width for matches and seasons. Sport, season and result filters share one match-history desktop row. Result selection resets match pagination; changing season resets result selection. Season performance summary stays separate. |
| `user/components/personal-match-history.jsx` | Six-column desktop table; stacked cards below xl. Historical Rank is separate from Elo movement. Shared local text/receipt helpers preserve evidence semantics in both views. |

The horizontal personal-rank card on `/my-teams`, Profile and Leaderboard rank components are preserved.

## Invitations

- One recipient per full-width list row. On sm and above: avatar, flexible recipient details, actions. Below sm: actions wrap beneath the details, aligned right.
- Recipient name uses `PrivateTextPreview` for ellipsis plus hover/keyboard access to the full name. `UserAvatar` supplies initials; never substitute a team logo.
- Optional `inviteeAvatarUrl` uses the existing `AvatarPreview`/`ImagePreview` with a 230px preview, clamped to the viewport. **Current .NET `TeamInvitationResponse` does not expose this field**, so live invitations use initials. The synthetic-image path was checked in an isolated fixture, not against a new backend contract.
- Pending count comes from `totalItems` of the existing pending-invitations query, not the current page length. Failure to read the count does not create a fabricated zero or authorize actions.
- Team owners/managers retain existing cancel confirmation. Incoming invitations retain accept/decline confirmation and `canAccept`; inactive/revoked invitations remain non-accepting. Admin gains no additional rights.
- Empty lists show a short message with no fixed-height empty region.

## Match history

Six groups: **Trận đấu / Hai đội / Kết quả / Tỷ số / Biến động Elo / Rank**. The first includes sport, season, match/round, tournament reference, local date/time and a validated detail link when supplied. Long sport/round/tournament/team labels use ellipsis and the existing focusable `PrivateTextPreview` portal for full text.

The Elo column displays only historical `eloBefore → eloAfter` and signed `eloDelta` below. The separate Rank column uses one small `RankEmblem` and the label from historical `tierAfter`; it does not infer a tier from Elo or current rank. Positive delta uses primary green; negative uses destructive red; zero is neutral. Negative ratings are preserved. All values remain gated by `ratingEvidence === 'PERSISTED_RECEIPT'`; missing evidence displays “—” and no invented tier. Live Elo and season totals never substitute for receipts. Draw/tie-break and forfeit labels remain unchanged. Mobile cards keep their existing historical Rank badge beneath the movement.

- xl / 1280px+: six columns with widths 23/21/13/9/20/14%, no fixed 900px minimum or horizontal scrolling workaround. All three searchable filters share a row.
- Below xl: match cards; two columns from lg / 1024px, otherwise one. Filters stack. No information is dropped.
- Profile sidebar: 256px from md / 768px, existing stacked navigation below md.
- Profile, Match History, Season History and Change Password use exactly the same account container/grid. No per-route `wide` option remains. Desktop padding is 32px, tablet 24px and mobile 16px; the shared container stays centered with the navbar. Stable scrollbar gutter prevents horizontal drift when pages differ in height. Standalone booking/team pages are not moved into the account shell.
- Both desktop history tables center headers/cells horizontally and vertically with identical 12px cell padding. Season columns use 28/13/20/23/16%. Long season/sport names use the same portalled text preview. The Eye + “Chi tiết” action opens the existing Dialog primitive at 720px (viewport-clamped on mobile), instead of expanding details below the table. It reuses ProfileSeasonEntry and adds the validated win rate; historical/reset values and missing-evidence states remain unchanged. Elo, delta, scores and statistics are not truncated.
- Existing tokens (`bg-card`, `bg-muted`, `text-primary`, `text-destructive`, borders and focus rings) provide light/dark styling.

## API adaptation when porting to J2EE

Do not copy .NET endpoints or DTO assumptions into Java without an adapter:

- Invitations use `id`, `teamId`, `inviteeUserId`, `inviteeName`, `inviterName`, `createdAt`, `status`, `canAccept`, plus paginated `items/totalItems/totalPages`. Logo fields describe the team, not the recipient. An avatar field needs a separately supported API contract.
- .NET pending reads use `/teams/{id}/invitations` and `/team-invitations/my`; accept/decline/cancel retain their existing endpoints and request bodies. Keep server-derived permissions and lifecycle checks.
- Match reads use `/ranked-matches/me` with optional `sportId`, `rankSeasonId`, `result`, and 1-based `page/size`; never supply another actor's ID.
- Preserve the exact meanings of `ratingEvidence`, `eloBefore`, `eloDelta`, `eloAfter`, `tierAfter`, `wonTieBreak`, score orientation and UTC timestamps. If J2EE uses other evidence states, explicitly map them instead of treating all non-null numbers as verified.
- Reuse J2EE's real authentication, authorization and historical persistence. Do not port mock data, fake credentials, Elo formulas, Rank initialization, reset rules or Season/Tournament state machines from these presentation fixtures.

## Historical verification and remaining acceptance

- Earlier account-layout focused checks: **49 distinct PASS, 0 FAIL/SKIP**, covering personal history, profile/account navigation, J2EE parity, historical Elo snapshots and password-page layout. Repeated focused runs are not added twice. The final full-suite results at the top supersede older test totals and commit gates below.
- Previous invitations/match-history polish evidence: **68 focused PASS** and complete frontend suite **876 PASS, 2 FAIL, 0 SKIP** (878 tests), using bounded concurrency. That earlier account-layout-only pass did not rerun the full suite. The historical Venue adapter failures have since been resolved in the final checkpoint described above; production Venue source remains unchanged.
- Production build: **PASS**, existing >500kB chunk-size warning remains.
- Current navbar-width review: Profile and Match History have **24/24 PASS** across 1280, 1366, 1440, 1920, 820 and 390px in light/dark. Season History/modal checks add **12/12 PASS** at the same viewports: **36 distinct scenarios** for this container review, plus one focused modal-focus smoke rerun (not added twice). Navbar-reference and account container bounds match exactly; real sidebar transitions preserve horizontal bounds and padding. Six match columns fit. Previous wider-container/password and invitation runs are historical evidence, not current-run counts.
- Browser fixtures intercept all application HTTP with a GET-only adapter; this is offline UI evidence, not live account/team/database acceptance. Screenshots/results are under `%TEMP%/SportHub-ui-polish-browser-<run-id>/`.
- Latest focused command from `frontend/sporthub-user`: `node --import ./tests/helpers/render-component.mjs --test tests/personal-match-history.test.mjs tests/profile-account-tabs.test.mjs tests/profile-history-interactions.test.mjs tests/profile-multisport.test.mjs tests/ui-j2ee-parity.test.mjs tests/rank-emblems.test.mjs`; build: `npm run build`; geometry: `node tests/ui-polish.browser.mjs --account-only` and `node tests/ui-polish.browser.mjs --password-only` (installed Edge, local fixture port 5197). The earlier full-suite command remains `node --import ./tests/helpers/render-component.mjs --test --test-concurrency=4 --test-timeout=60000 tests/*.test.mjs`.
- Team Invitations is preserved from the owner-reviewed presentation. Earlier manual acceptance called for refreshing `/profile`, `/profile/matches`, `/profile/seasons` and `/change-password`, including long real names and hover/focus previews. The owner has since approved the scoped checkpoint commit/push. No real account, invitation, membership or ranked-match mutation was made during this polish.
