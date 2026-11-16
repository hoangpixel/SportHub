# Rank Seasons Phase 9 — Frontend và read API

## Gap analysis trước triển khai frontend

Frontend hiện hành: `frontend/sporthub-user`, React 19 / React Router 7 / Vite 8, Tailwind tokens, Base UI Dialog, shared Button/Input/Badge/Card/Table, SweetAlert toast. API dùng `config/axiosClient.js`, JWT interceptor và current-account validation ở backend. Test runner hiện có là `node --test`, component SSR qua Vite. Không có lint script. Tái sử dụng AdminShell và UserLayout; không tạo ứng dụng hay design system khác.

| UI requirement | Existing endpoint / fields | Missing | Permission | Decision |
|---|---|---|---|---|
| Admin list/create | GET/POST `/api/rank-seasons`: paginated items, status, dates, version; command code | Không thiếu; search chỉ trang hiện tại | MANAGE_RANK_SEASONS, current DB | Reuse |
| Detail/audit | GET `/api/rank-seasons/{id}`: season, voidAudit, lifecycleAudits | Không thiếu | Same | Reuse |
| Activate/close/VOID | POST `/{id}/activate`, `/close`, `/void`; expectedVersion / reason | Không thiếu | Same + transactional DB recheck | Reuse, không finalize |
| Readiness | GET `/readiness`, `/{id}/readiness`: findings, proof, activity, candidate, consistency, paged ranks/matches | Counts hiện chưa đưa lên header | Same | Reuse; thêm counts chỉ đọc từ diagnostic DTO |
| Scheduler | GET `/scheduler`: enabled, pollIntervalSeconds, batchSize, instanceId, lastTick | Không thiếu | Same | Monitor only |
| Public season selection/current | Legacy `/api/user-sport-ranks/sports/{sportId}/leaderboard` không có Season | Season metadata / schedule | Public, giống leaderboard cũ | Add GET `/api/season-rankings/sports/{sportId}/seasons`, `/current` |
| Current season leaderboard | Legacy DTO rating/tier và **cumulative** counters; controller reorders rating DESC / UpdatedAt; repository limits top 50 | Baseline-aware counters, stable position, pagination | Public | New GET `/api/season-rankings/seasons/{id}/leaderboard`; current sorting rating DESC / userId ASC; giữ nguyên legacy |
| CLOSED leaderboard | Immutable UserSeasonRankResult đã có schema | Read endpoint / pagination | Public, same leaderboard policy | Same new endpoint; order immutable FinalPosition |
| Own profile history | Legacy GET `/api/user-sport-ranks/me` chỉ có current cumulative ranks | Season / snapshot / state-aware entries | Authenticated, positive current actor; không nhận arbitrary userId | Add GET `/api/season-rankings/me` |

Các endpoint mới chỉ đọc bằng READ ONLY / REPEATABLE READ; không migration, không đổi write flows. Không trả raw enrollments, receipt hay account data. Current counters chỉ xuất khi baseline/identity/proof hợp lệ; lỗi provenance không được biến thành thành tích 0. UPCOMING/VOIDED không trả final results; CLOSING chỉ provisional.

## 1. Baseline và phạm vi

Ngày kiểm chứng **2026-11-16**, Asia/Bangkok. Nhánh `feat/rank-seasons`, HEAD `33a18cd0cf11603fb8e40333370be01506a0975e`. Working tree đã chứa Phase 8 chưa commit; giữ lại toàn bộ thay đổi đó. Đã đối chiếu các báo cáo Phase 1–8, runbooks reconciliation/VOID/admin-scheduler và implementation thực tế. Không commit/push/merge/rebase/reset.

Phase 9 thêm frontend trong ứng dụng hiện có và API đọc tối thiểu. Không sửa Team Elo V1, write barriers, enrollment/baseline, finalize gate, snapshots, migration cũ hoặc secrets/appsettings. Không thêm/apply migration; vẫn **16 migrations**. Không truy cập clone Phase 7.

## 2. Routes và UI tái sử dụng

| Route | Nội dung |
|---|---|
| `/admin/rank-seasons` | Sport/category/status filters, tìm trong trang hiện tại, server pagination, enrollment count, create dialog |
| `/admin/rank-seasons/:id` | Chi tiết, UTC render local, version/proof/terminal timestamps, audit paging, activate/close/VOID confirmation, readiness theo yêu cầu |
| `/admin/rank-seasons/readiness` | Readiness toàn hệ thống, paged Sports/findings; không polling |
| `/admin/rank-seasons/scheduler` | Enabled/interval/batch/instance/last tick/outcomes; chỉ GET và refresh |
| `/leaderboard` | Chọn Sport/mùa, paged current hoặc CLOSED leaderboard |
| `/profile` | Thêm phần xếp hạng và lịch sử mùa của chính tài khoản, server pagination |

Tái sử dụng AdminShell, UserLayout, Card/CardContent, Button, Input, Label, Textarea, Badge, Base UI Dialog và `showToast`. Các bảng dùng semantic HTML, caption/header cells, overflow ngang trong container. Bộ lọc có label; lỗi dùng alert, loading/status và retry. Form/confirmation dùng submit và cơ chế focus/keyboard của Dialog hiện có. Grid co về một cột ở mobile; menu user chuyển vào drawer dưới xl để đủ chỗ cho mục BXH mới, giảm khoảng cách action trên mobile. Chưa chứng nhận visual/keyboard E2E trên browser thật; xem phần 10.

Sidebar Admin kiểm tra riêng strictPermission cho mùa: ADMIN không bỏ qua permission này. User menu/mobile drawer có link quản lý mùa khi token có grant, kể cả actor không mang role ADMIN. Các module khác giữ convention quyền hiện hành.

## 3. Hợp đồng API đọc mới

Các route dưới `/api/season-rankings` được khai báo trong `SeasonRankingsController`, service `SeasonRankingReader`:

| GET | Authorization / response |
|---|---|
| `/sports/{sportId}/seasons?page&size` | Public như leaderboard cũ; `{total,page,size,items}` season metadata, order SeasonNumber DESC |
| `/sports/{sportId}/current?page&size` | Public; current là ACTIVE hoặc CLOSING; không chọn tùy tiện nếu legacy ambiguous |
| `/seasons/{seasonId}/leaderboard?page&size` | Public; `{season,dataStatus,sort,total,page,size,items}` |
| `/me?sportId&page&size` | `[Authorize]`; actor duy nhất từ positive NameIdentifier; không có tham số arbitrary userId; `{total,page,size,items:[{season,dataStatus,current,final}]}` |

`PublicRankSeason`: id, sportId, sportName, seasonNumber, name, status, startAt, endAt, closedAt. `SeasonStanding`: userId, position, ratingPoints, rankTier, rankedMatches, wins, losses, draws, nullable nextSeasonInitialRating. Trong `final`, ratingPoints/rankTier/position được map từ **FinalRating/FinalTier/FinalPosition** bất biến. Current không có nextSeasonInitialRating. Không xuất account entity, email/password/token, raw enrollment hay receipt.

Pagination 1-based, size 1–100, page tối đa 1,000,000; SQL `Count/OrderBy/Skip/Take` trước khi trả page. Không top-50 truncate. Tất cả read actions dùng MySQL **READ ONLY / REPEATABLE READ**, NoTracking và rollback/restore session theo helper sẵn có. Các route không ghi rank/enrollment/season/result.

Current order mới: **RatingPoints DESC, UserId ASC**, vị trí liên tiếp 1..N. CLOSED order: **stored FinalPosition ASC**. Legacy `/api/user-sport-ranks` và sort/cap của nó không thay đổi.

Trước khi gán vị trí current, service kiểm tra toàn bộ tập rank/enrollment của Sport trong cùng snapshot: proof, Season/Sport/User/rank identity, activation version, enrollment source/time/tier, counter sums và mọi counter >= baseline (`UserSeasonEnrollment.Matches`). Chỉ sau đó mới trả hiệu của bốn cumulative counters và baseline tương ứng. Không trừ ở React. Nếu một baseline không hợp lệ, không xuất một BXH thiếu người với vị trí gây hiểu nhầm.

Đây là kiểm chứng enrollment/counter provenance cho **read model**, không thay thế full Match receipt diagnostics hoặc candidate finalize gate. Readiness tiếp tục dùng inspector Phase 6; API đọc mới không cấp quyền finalize. Việc validate population đọc toàn bộ rank/enrollment server-side trước khi query page là giới hạn hiệu năng cần benchmark ở quy mô production.

Các dataStatus fail-safe: NO_CURRENT_SEASON, AMBIGUOUS_CURRENT_SEASON, MISSING_ACTIVATION_PROOF, BASELINE_OR_PROVENANCE_UNAVAILABLE, SNAPSHOT_UNAVAILABLE, NO_SNAPSHOT_FOR_USER, NOT_ENROLLED. UI hiển thị chưa có/chưa xác minh dữ liệu, không dựng counters 0 hoặc thành tích giả. Sport/Season không tồn tại trả 404; page sai trả 400.

## 4. Bổ sung nhỏ vào Admin read DTO

- List trả thêm enrollmentCount bằng count subquery theo Season trong page.
- Readiness chi tiết trả enrollmentCount, boundMatchCount, observedUnboundWalkovers, pendingMatchCount, completedMatchCount.
- `emptyVoidReviewEligible` là **hint chỉ đọc**: CLOSING đã qua EndAt, có proof, activity A/B/C, không có blocker ngoài EMPTY_SEASON và toàn bộ rank findings không chặn evidence. Đánh giá toàn bộ findings trước khi phân trang.
- EMPTY_SEASON vẫn là blocker của finalize readiness. UI không dùng `candidateGateEligible` hoặc `evidenceConsistent` để cấp VOID. Nút chỉ xuất khi hint cùng version với detail; service VOID luôn đánh giá lại dưới barrier. Không thêm mutation endpoint.

## 5. Permission, authentication và lỗi

Route/sidebar mùa chỉ dùng explicit MANAGE_RANK_SEASONS; role ADMIN/OWNER không mở rộng quyền. Token decoding là hint UI. Backend giữ policy strict, CurrentAccountJwtEvents và current-DB service recheck. API 403 làm trang ẩn mutation controls; retry phải gọi backend lại. 401 dùng shared interceptor xóa session và chuyển login. Không cấp grant cho user thật.

Read leaderboard theo public policy hiện hành; own profile yêu cầu JWT/current active account và NameIdentifier hợp lệ. Thử query `userId` của người khác trên `/me` không đổi actor. Test HTTP dùng khóa ký riêng trong RAM, không đọc/sửa khóa ứng dụng hoặc log token.

UI phân biệt 400/401/403/404/409 và network/server error, hiển thị backend message/code như text React. Không toast thành công cho business outcome chưa được nhận diện. Không tự retry POST.

## 6. UTC và optimistic concurrency

Form dùng datetime-local theo múi giờ trình duyệt; `new Date(local).toISOString()` đúng **một lần**, gửi UTC `Z`. Kiểm tra format, calendar roundtrip, invalid/nonexistent local time, interval, integer positive và name 1–150 ký tự. UTC ISO đã có Z bị từ chối nếu đưa lại vào converter local. Không cộng offset thủ công. Display dates dùng `toLocaleString('vi-VN')` và ghi múi giờ local.

Activate chỉ hiện trong [StartAt,EndAt) của UPCOMING; close chỉ ACTIVE sau EndAt. Đồng hồ client chỉ là UX; backend là authority. Có refresh detail chủ động để xem time/state/version mới. Confirmation gửi expectedVersion từ detail, dùng ref khóa chống double submission. Sau mọi command response hoặc failure đều yêu cầu detail mới; 409 đóng confirmation, hiển thị lý do, cập nhật state/version và mở/làm mới readiness. Back về list sẽ fetch lại page, không dùng stale cache. Không ép transition hoặc tự nâng expectedVersion rồi retry.

Create phân biệt HTTP 201 Created / 200 AlreadyExists. VOID trim reason 1–500, xác nhận tên mùa và Sport, terminal/no-reset/no-achievement; body chỉ reason. Voided/AlreadyVoided được xử lý theo code, audit được đọc lại. Khi đã VOIDED không còn nút gửi VOID.

## 7. Semantics lịch sử

- **ACTIVE**: Elo/tier live và season-only counters đã được server xác minh; thứ hạng provisional theo sort mới.
- **CLOSING**: “Đang đối soát kết quả”, current/provisional, không Final/NextSeasonInitialRating. Close dùng đúng nhãn **“Ngừng nhận trận ranked mới”**; giải thích in-flight results có thể hoàn tất, chưa snapshot/reset.
- **CLOSED**: chỉ đọc immutable snapshots, FinalPosition lưu sẵn; profile có next initial rating và ClosedAt. Không tính lại từ live ranks.
- **VOIDED**: không final/current achievement row, không FinalPosition/next initial rating; ghi rõ không reset Elo.
- **UPCOMING**: lịch dự kiến, chưa có thành tích.

Own history liệt kê các mùa của Sport user có rank hoặc có snapshot; mùa không có snapshot riêng trả NO_SNAPSHOT_FOR_USER, không giả định user đã tham gia. Không có finalize/force/repair/reset/scheduler toggle/tick controls.

## 8. Frontend tests và production build

`npm.cmd test`: **66 passed, 0 failed**. Giữ Node test runner hiện có, không thêm package hay sửa lockfile. Tests mới dùng shared Axios adapter, Vite SSR components và deterministic hook adapter như tests Team có sẵn; chạy actual event handlers. Không tuyên bố đây là browser E2E.

Coverage: strict route/sidebar permission, anonymous/expired JWT, create validation/UTC/201-vs-200, duplicate submit, filter/page/API mapping, detail/audit actors, activate expectedVersion/409 refresh, close không gọi finalize, VOID reason/evidence/terminal audit, 403 ẩn actions, readiness blockers, scheduler GET-only, current server counters, immutable position #61, profile năm lifecycle states, loading/empty/error/retry, 401 session cleanup. Router SSR smoke cho Auth/User/Sport/Team/Tournament và các route mới; Auth session/Team tests cũ đều pass. Real HTTP smoke module Auth/User/Sport/Team/Tournament được giữ trong source-only regressions dưới đây; không chạy destructive ModuleTests runner.

`npm.cmd run build`: **PASS**, Vite 8.3.0, 2,886 modules; JS khoảng 1,591.91 kB (gzip 449.50 kB), CSS 200.42 kB (gzip 31.01 kB). Có cảnh báo chunk >500 kB; chưa tối ưu bundle trong Phase 9. Project không có lint script nên không khai báo LINT_PASS. Test runner hiện có còn warning typeless ESM và Vite websocket port khi nhiều SSR servers chạy song song; exit code 0, không sửa dependency/config toàn ứng dụng để che warning.

Logs gitignored: `.local-database/rank-seasons-phase9/frontend-tests.log`, `frontend-build.log`.

## 9. Backend, MySQL và cleanup

- Official `dotnet restore SportHub.sln`: PASS. Release solution build: **0 warnings, 0 errors**.
- xUnit: **214 passed, 0 failed, 1 skipped / 215**. Thêm 6 tests baseline/identity/counter/tier/CLOSING/VOIDED/snapshot/private actor contract. Skip vẫn là legacy Module2 external-DB test; không bật môi trường DB ngoài scope.
- Full `scripts/verify-rank-seasons-phase8.ps1 -Verify`: exit 0; chạy Phase 8, backend unit và source-only Phase 2–7. Final bổ sung test HTTP expired signed JWT và arbitrary userId, rồi chạy lại riêng suite Phase 8/9 sau thay đổi cuối.
- Suite cuối: **19/19 groups, 99 assertions**, gồm 18 nhóm Phase 8 gốc + 1 nhóm Phase 9 (19 assertions), HTTP group 25 assertions. Current 65-player paging/tie order, nonzero carry baseline, CLOSED snapshot page 4/#61, profile isolation, CLOSING provisional, missing proof/counter mismatch, UPCOMING/VOIDED semantics và empty VOID hint đều pass trên MySQL thật.
- Real HTTP: anonymous/invalid/expired/inactive JWT, normal user/forged OWNER thiếu grant, authorized manager, grant bị thu hồi, public read, own profile isolation, bounded page và 404. Không gọi application startup seeder.
- Hồi quy: Phase 2 **7/7**, Phase 3 **7/7**, Phase 4 **7/7**, Phase 5 **17/17**, Phase 6 **16/16**, Phase 7 **12/12**; mọi Failures rỗng, FixturesCleaned true.
- `dotnet ef migrations has-pending-model-changes`: **không có thay đổi model**. `git diff --check`: exit 0 (chỉ cảnh báo LF/CRLF hiện hành).

Chỉ **localhost:3306/sporthub**, MySQL **8.0.46**. Trước/sau suite cuối: **33 tables**, trong đó **32 business tables đều 0 rows**, history nguyên **16 migrations**. Schema hash trước/sau:

```text
614ED718655EE16B80D788047679055CC1ABAF9B2938165D3060F4938E1974C8
```

Exact-ID registry suite cuối:

```text
.local-database/rank-seasons-phase8/20261116-092848_da69e7fbd8cd4e4397f4f516bb466a67/
  results.json, before.json, after.json, run-result.json, fixtures.json, parents.json
Prefix: rs_p8_4ebafaf53b5f41f788f5faefbc2a901a
162 users, 63 sports, 65 seasons, 268 ranks, 79 snapshots recorded/cleaned
```

Phase 9 tái sử dụng harness/registry Phase 8; không nới ownership guard hay thêm clone path. Gate permissive tạo CLOSED cho snapshot fixture chỉ có trong verification executable và kiểm tra exact fixture ownership. Các reset/grants trong test chỉ áp dụng fixture được journal; runtime gate vẫn Unavailable. Cleanup xác minh exact identities/dependencies rồi xóa đúng IDs trong finally; before/after content và schema bằng nhau. Không DROP/TRUNCATE/reset AUTO_INCREMENT.

Full regression log: `.local-database/rank-seasons-phase8/validation-20261116-162330-547.log`. Evidence từng phase:

| Phase | Directory dưới `.local-database/rank-seasons-phaseN/` |
|---|---|
| 2 | `20261116-092721_a79523c4f7634d90b87e6de9d335c317` |
| 3 | `20261116-092707_382cc5b72a614e12ab71bb44e796e49a` |
| 4 | `20261116-092623_da1b77348e71442782c4a8ee378a1d69` |
| 5 | `20261116-092545_ff75985185de4e07b5ceb74143e419d3` |
| 6 | `20261116-092458_70b0b1684996419eac7964bd1b4ad79d` |
| 7 | `20261116-092357_9ad0671f6c5545c08f0126d577b41786/source-fixtures` |
| 8 full run | `20261116-092336_8da7206b6d91458597167a72375de4f7` |

Lần đầu sandbox không đọc được NuGet.Config cá nhân; chạy lại qua scoped escalation được chấp nhận, không sửa config. Một lượt MySQL mới fail vì fixture helper mặc định CLOSING trong khi test cần ACTIVE; sửa rõ initialStatus của fixture, giữ evidence failed tại `20261116-091945_0c00ed4122bc4395808d0f6d56cf27b6`, cleanup đã pass. Không thay expectation để che lỗi implementation. Hai assertion SSR ban đầu cần loại React hydration comment khỏi text comparison; full route smoke bổ sung document adapter vì layout hiện có dùng DOM theme initializer. Runtime không bị thay để vượt tests.

## 10. Visual verification — chưa hoàn tất

Đã khởi động được isolated local visual fixture server bằng `node tests/rank-seasons.visual.mjs` tại `http://localhost:5179`, chỉ bind loopback. Server inject fake JWT riêng origin test, mock API qua `/__fixture/api`, **không database hoặc real API**; file test không được import vào production bundle. Server đã dừng khi kết thúc kiểm chứng.

Đã thử skill computer-use và công cụ browser/computer: browser inventory trả **“The browser access host is unavailable”**. Khi chọn Brave, công cụ dừng do **“could not determine the current browser URL on Windows with enough confidence to enforce policy”**. Đã dừng input và kết thúc CUA; không tìm cách vượt chặn.

Vì vậy **không có screenshot và chưa xác minh desktop/mobile layout, focus trap, keyboard hoặc tương tác end-to-end bằng browser thật**. Không lấy SSR/component test làm bằng chứng visual PASS. Có thể tái lập manual QA bằng server fixture trên khi browser control hoạt động, hoặc frontend/backend local với account được cấp quyền theo quy trình hợp lệ. Không dùng fake visual JWT trên API thật.

## 11. Files Phase 9

Frontend mới:

```text
src/admin/pages/rank-seasons.jsx
src/components/auth/SeasonAdminRoute.jsx
src/components/shared/season-ui.jsx
src/services/season-contract.js
src/services/seasonService.js
src/user/pages/leaderboard.jsx
src/user/components/profile-season-history.jsx
tests/rank-seasons.test.mjs
tests/rank-season-interactions.test.mjs
tests/rank-seasons.visual.mjs
```

Các đường dẫn trên thuộc `frontend/sporthub-user/`. Frontend sửa App.jsx, AdminShell, UserLayout, profile.jsx để tích hợp navigation/routes/history. Không sửa package.json, lockfiles hoặc tạo frontend khác.

Backend mới: Controllers/SeasonRankingsController.cs, Services/SeasonRankingReader.cs; sửa RankingServiceCollectionExtensions để DI và RankSeasonAdminReader để bổ sung fields chỉ đọc. Test mới `backend/SportHub.API.Tests/SeasonRankingReadTests.cs`, `tests/SportHub.RankSeasons.Phase8.Verify/Phase9ReadChecks.cs`; mở rộng Phase8Suite/Phase8HttpChecks. Báo cáo này là artifact Phase 9; các file Phase 8 đang uncommitted vẫn được giữ.

## 12. Trạng thái và bước tiếp theo

| Trạng thái | Kết quả / phạm vi |
|---|---|
| PHASE9_CODE_COMPLETE | YES |
| ADMIN_FRONTEND_VERIFIED | PARTIAL — component handlers/SSR/contracts pass; browser visual E2E bị chặn |
| USER_LEADERBOARD_VERIFIED | PARTIAL — component + real backend read/pagination pass; browser QA chưa thực hiện |
| PROFILE_HISTORY_VERIFIED | PARTIAL — state semantics/own authorization/snapshot pass; browser QA chưa thực hiện |
| BACKEND_READ_API_VERIFIED | YES — MySQL + signed JWT HTTP |
| AUTHORIZATION_VERIFIED | YES — automated frontend guards + current DB HTTP matrix |
| FRONTEND_TESTS_PASS | YES — 66/66 |
| FRONTEND_BUILD_PASS | YES |
| BACKEND_REGRESSION_PASS | YES — 214 pass/1 skip và Phase 2–8 source-only |
| FIXTURES_CLEANED | YES — exact registry + unchanged content/schema |
| SCHEDULER_ENABLED_BY_DEFAULT | NO |
| PRODUCTION_FINALIZE_ENABLED | NO |

Remaining blocker: browser visual/E2E verification nêu trên. Chưa benchmark read population/inspector trên production volume; chưa tối ưu bundle. Coverage hồi quy module là smoke/contract, không thay thế full application browser E2E. Dữ liệu local rỗng không chứng nhận deployment khác sẵn sàng.

Trước rollout: hoàn tất QA desktop/mobile/keyboard, kiểm tra performance/data-readiness của deployment, review việc cấp MANAGE_RANK_SEASONS qua quy trình vận hành và account thật, review public numeric user IDs phù hợp chính sách hiện hành. Giữ scheduler disabled và production finalize unavailable cho tới scope vận hành được duyệt riêng. Không có bước tự bật các tính năng đó trong frontend hoặc verifier này.
