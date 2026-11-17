# Rank Seasons Phase 10 — QA, accessibility, performance và integration hardening

Kiểm chứng **2026-11-16, Asia/Bangkok**, nhánh `feat/rank-seasons`. Baseline HEAD **17b329926b56688bf6ce5160c9d79f0d5ae71433**, working tree sạch khi bắt đầu: các thay đổi Phase 8/9 đã được đưa vào baseline này sau báo cáo Phase 9. Không ghi đè thay đổi người dùng, không commit/push/merge/rebase/reset.

## 1. Phạm vi và baseline

Đã đọc report Phase 9, runbook Admin/scheduler, frontend routes/layouts/components/tests/visual server, SeasonRankingsController/SeasonRankingReader và Admin readiness/diagnostics. Baseline thực tế: frontend build JS 1,591,913 bytes; 66 frontend tests; backend 214 pass/1 skip; 16 migrations. Bổ sung QA và tối ưu read/bundle; không thêm nghiệp vụ Season/Elo mới.

Giữ nguyên Team Elo V1, baseline/proof/population validation, current-DB authorization, immutable snapshot/VOID/audit, write barriers, V003–V005 và UnavailableSeasonMatchCompletionGate. Không sửa appsettings/secrets, migrations, package versions hoặc lockfile của ứng dụng. Không truy cập clone Phase 7. Scheduler/finalize không được bật.

## 2. Browser capability và origin

CUA inventory vẫn báo **browser access host unavailable**; không thử điều khiển Brave qua host đó. Import Playwright qua node_repl bị lỗi module export. Đã dùng phương án E2E runner được yêu cầu cho phép: cài **Playwright 1.65.1 + @axe-core/playwright 4.14.0** từ npm vào thư mục QA gitignored, rồi mở **Microsoft Edge headless 157.0.4341.60**, context/profile riêng, qua terminal. Không gắn vào browser/profile của người dùng và không bypass safety checks của Brave/CUA.

Playwright xác minh `page.url()` có origin **http://localhost:5179** trước thao tác/capture; context chặn request ra origin khác. Browser timezone Asia/Bangkok, locale vi-VN. Fixture server chỉ bind loopback; fake JWT chỉ dùng origin test, API mock `/__fixture/api`, không database/real API. Metadata không ghi Authorization header/token. Screenshot chỉ có người chơi tổng hợp `example.test`, lưu gitignored, không đưa vào repository.

## 3. Visual responsive QA thực tế

Chạy **48 matrix configurations**: sáu route × bốn viewport × light/dark. Routes: admin list, `/admin/rank-seasons/8`, readiness, scheduler, leaderboard, profile. Viewports **1440×900, 768×1024, 390×844, 320×700**. Mỗi cấu hình có URL/viewport/theme/screenshot, page errors, document width và controls ngoài màn hình. Desktop còn kiểm tra bảng không bị đẩy ra ngoài container bởi tên dài. Kết quả cuối: **48/48 pass, không page overflow/control ngoài viewport/JS page error**.

Đã trực tiếp xem các screenshot đại diện desktop light/dark list, tablet detail, small-mobile leaderboard, mobile dark readiness, dialog activate có tên 150 ký tự, VOID pending và profile CLOSED. Screenshot khác được lưu và kiểm tra layout bằng browser; không tuyên bố đã đọc thủ công từng pixel của mọi ảnh. Mobile tables dùng overflow ngang có chủ đích, không giãn body; đã kiểm tra ArrowRight cuộn thật.

Có thêm ảnh dialog create/activate/close/VOID và profile mobile ACTIVE/CLOSING/CLOSED/VOIDED/UPCOMING. Đã build một **variant QA riêng** có API base trỏ fixture, rồi serve static assets đó: **6/6 route smoke + scan pass** trên bundle đã compile, không chỉ Vite development. Main production build giữ API config thường; không chứa fake JWT/seeding code. QA variant không dùng để deploy.

## 4. Keyboard/accessibility đã thực nghiệm

- Tab/Shift+Tab nhiều vòng trong create/activate dialog và cả hai drawer; kiểm tra focus sau khi focus manager hoàn thành frame, không nhầm focus guard tạm thời với nội dung ổn định.
- Enter/Space mở thao tác; Escape đóng khi idle; visible focus được kiểm tra qua computed style.
- Create trả focus về opener. Sau VOID terminal, opener đã mất nên focus chuyển về **Làm mới trạng thái mùa** còn tồn tại.
- Khi submit, buttons disabled; Enter lặp không phát sinh POST thứ hai. VOID pending vẫn mở khi Escape/click backdrop.
- Native datetime-local được nhập bằng browser, gửi 09:30 Bangkok thành 02:30Z đúng một lần. Reason trắng có validation alert.
- Labels profile gắn với controls. Vùng cuộn bảng/audit nhận Tab và có accessible name. Lifecycle phân biệt bằng chữ.
- Drawer đóng không còn control offscreen nhận Tab; drawer mở trap focus, có Escape/restore focus, background inert và scroll lock. Resize sang desktop gỡ lock/inert.
- **24 route scans** theo WCAG 2/2.1 A/AA tags ở 1440 và 320, cả hai theme: **0 violations** cuối; có scan bổ sung trong create dialog/drawers. Không tắt rule để vượt scan.

Đây là review/code + keyboard + scanner trong các trạng thái đã chạy, không phải tuyên bố đầy đủ WCAG conformance. Narrator/NVDA, thiết bị touch thật, browser engines khác và zoom/high contrast toàn ứng dụng còn checklist manual.

## 5. Lỗi phát hiện và thay đổi

| Bằng chứng trước sửa | Thay đổi |
|---|---|
| Body rộng 351 px tại viewport 320; hamburger ngoài màn hình | Thu gọn brand icon dưới 360 px, giữ wordmark/navigation |
| Sidebar Admin đóng còn buttons Tab-focusable ngoài màn hình | Inert theo breakpoint; shared drawer focus/keyboard hook; đồng bộ ngưỡng lg |
| Drawer user có thể giữ background inert khi resize lên desktop | Đóng theo matchMedia, restore scroll/focus tới control còn hiển thị |
| Axe báo contrast primary/white 3.76, dark primary/white 2.53 và muted/opacity thiếu contrast | Điều chỉnh các tokens có sẵn, dark primary foreground, bỏ opacity label và làm đậm link amber; giữ palette/design system |
| Profile inputs/selects thiếu liên kết label, camera không có tên rõ | IDs/htmlFor và aria-label; không thay profile write flows |
| Bảng/audit cuộn không nhận keyboard | Named region/tabIndex/focus indicator; hướng dẫn cuộn trên mobile |
| Tên mùa không có khoảng trắng chiếm gần hết bảng desktop và cắt dialog | Giới hạn/wrap cột tên; popup max-height/scroll và overflow-wrap |
| VOID terminal trả focus tới nút đã bị gỡ | Explicit finalFocus và fallback refresh; create dùng opener ref |
| Hai pager cùng tên gây nhầm, chọn mùa bị mất nhãn khi lật trang selector | Tên navigation riêng cho season list/BXH; giữ option đang chọn |
| StrictMode dev gửi hai GET do callback vẫn chạy sau effect cleanup | Kiểm tra active trước khi bắt đầu read; không bỏ validation hoặc cache dữ liệu cũ |
| Request bị treo có thể giữ loading/dialog vô hạn | Timeout riêng module 30s; readiness 60s; alert rõ và không auto retry POST; refresh đóng confirmation khi state đã đạt target/terminal |
| Mọi page tải cùng initial bundle | Route-level React.lazy/Suspense, loading/error boundary, giữ toàn bộ routes/guards |
| Own history 8 mùa dùng 26 EF queries | Batch Sport names và snapshots của đúng actor/page, còn 14 queries |
| CLOSED pagination filesort vì thêm UserId sau unique FinalPosition | Order theo FinalPosition bất biến; EXPLAIN dùng unique index mà không filesort |

Màu/theme và Dialog vẫn dùng components/tokens hiện hành, không tạo design system khác. Scheduler count còn nhận OVERDUE_REQUIRES_REVIEW như một blocked outcome để khớp monitor backend.

## 6. Flows và failure UX

**28 unique browser flows pass** qua suite chính và các targeted follow-ups; replay lấy thêm screenshot không tính như test mới. Bao gồm list/filter/server paging, create + UTC + double submit, detail/audit, activate, close-only-CLOSING, stale 409 refresh/no retry, readiness/VOID conditions, reason validation, terminal audit/focus, scheduler GET-only, current/historical paging #61, own profile lifecycle states, horizontal table keyboard, drawer keyboard/resize, route loading/chunk failure và error retry.

Auth/failure coverage: anonymous/expired → login, USER và ADMIN thiếu grant bị chặn, manager được dùng, revoked 403 ẩn controls và không toast thành công, 400 create validation, 401/404/500/network, retry GET chủ động. Timeout thật được giữ request pending: **31,110 ms tính từ navigation**, trong đó cấu hình request timeout 30,000 ms; chỉ một request. Không suy ra timeout nghĩa là mutation chưa commit: code vẫn đọc lại state trước khi hiển thị lại action.

Các flow dùng mock API, kiểm tra browser/React/request contract. Chúng không thay thế kiểm chứng transactions/permissions hiện hành trên MySQL thật ở phần 10.

## 7. Đo performance — phương pháp

Mở mode kiểm chứng mới `--measure` trong verifier Phase 8 hiện có. Mode này giữ guard **localhost:3306/sporthub**, yêu cầu quan sát source business-empty trước workload global, tạo registry exact-ID `rs_p8_...`, setup/cleanup trong finally. Không chạy song song với verifier khác.

Fixture: **512 users, 2 Sports, 1,024 live ranks, 8 Seasons, 3,072 snapshots**; 6 CLOSED + 2 ACTIVE trong own history. Setup dùng domain/services và gate permissive **chỉ có trong verification executable**, kiểm tra đúng fixture ownership; controlled clocks dựng lịch sử. Runtime finalize không được mở. Đây là synthetic read workload, không chứng nhận eligibility finalize hoặc legacy rollout.

Mỗi workload warm-up một lần rồi **5 samples**, page size 20. Đo elapsed service/read DTO, `GC.GetTotalAllocatedBytes` process delta (allocations tạm, không phải retained/peak memory), EF reader command count, session Questions delta gồm raw SQL và transaction control, JSON UTF-8 payload bytes. EXPLAIN được lưu riêng, không tính vào samples. Năm warm samples và local caches không đủ để kết luận p95/cold-load/SLO.

Thêm Kestrel loopback host riêng với current-account JWT/current-DB grant của **fixture actor**, GET sáu endpoints, scheduler force disabled. Private signing key chỉ trong RAM. Đo time-to-response-headers và total body receive, không gọi đây là production/Internet TTFB. Không có performance budget được duyệt nên chỉ ghi **MEASURED**, không PERFORMANCE_PASS.

## 8. Kết quả đo và query/index findings

Median ms; EF count baseline → cuối. Payload là JSON body, không tính toàn bộ protocol overhead.

| Workload | Service trước → sau (ms) | EF queries | Warm HTTP headers (ms) | Payload bytes |
|---|---:|---:|---:|---:|
| Current leaderboard 512 | 15.64 → 12.24 | 7 → 7 | 16.25 | 3,287 |
| CLOSED page 4 | 4.71 → 3.93 | 4 → 4 | 7.52 | 3,392 |
| Own history 8 Seasons | 35.52 → 22.10 | 26 → 14 | 25.79 | 4,073 |
| Admin list | 3.57 → 3.99 | 2 → 2 | 9.38 | 2,533 |
| Readiness Sport | 125.93 → 64.59 | 6 → 6 | 77.85 | 448 |
| Readiness global | 112.59 → 65.95 | 6 → 6 | 81.21 | 624 |

Timing biến động giữa lượt. **Không quy mức giảm readiness cho code**, vì inspector không được sửa. Cải thiện có bằng chứng chắc là giảm query N+1 của profile và bỏ filesort dư ở CLOSED.

Allocations cuối: current khoảng **7.04 MB**, CLOSED **0.31 MB**, profile **13.79 MB**, list **0.19 MB**, readiness Sport/global **59.30/60.37 MB** mỗi sample. Profile vẫn validate population của hai current Sports; không bỏ kiểm tra để giảm allocations.

EXPLAIN: current dùng Sport index nhưng vẫn filesort RatingPoints DESC/UserId ASC. CLOSED dùng `IX_UserSeasonRankResults_SeasonId_FinalPosition`, sau sửa không filesort. List dùng Sport/SeasonNumber backward index và enrollment count index. Batched snapshots theo actor/page dùng existing UserId index; không thêm index/migration chỉ vì có một fixture nhỏ.

Readiness theo Sport hiện vẫn tải cả graph database trước scope/pagination: 6 EF full/index scans, raw Match IDs/database query và transaction control (**16 session statements** trong fixture này). Payload nhỏ không phản ánh lượng đọc/allocations. Code có per-Match evidence/receipt/roster queries; workload benchmark này có **0 Matches**, nên chưa đo đường N+1 theo Match ở production. Không cắt graph hoặc bỏ provenance checks để tối ưu thiếu bằng chứng tương đương. Tiếp tục on-demand/no polling; cần benchmark workload Match/receipt đại diện trước rollout lớn.

API đọc giữ **READ ONLY/REPEATABLE READ**, full-population validation trước page, missing/mismatched enrollment fail-safe, stable ordering, own actor filtering và stored snapshot position. Thay đổi query chỉ nằm trong SeasonRankingReader; không có write-flow changes.

## 9. Bundle analysis

Từ main production build và Vite manifest; gzip tính từng file, không phải wire measurement.

| Metric | Trước | Sau |
|---|---:|---:|
| Initial shell JS, gồm static dependencies | 1,591,913 B | **427,270 B** |
| Initial gzip | 446,461 B | **139,969 B** |
| Shell + leaderboard route | cùng monolith | **439,409 B / gzip 145,213 B** |
| Shell + profile route | cùng monolith | **651,258 B / gzip 213,766 B** |
| Tổng JS mọi chunks | 1,591,913 B | 1,634,587 B |
| CSS | 200,420 B | 200,852 B |

Giảm initial JS khoảng **73%**, gzip khoảng **69%**. Tổng JS tăng khoảng 2.7% do splitting/chunk overhead; không tuyên bố code/dependencies đã bị loại bỏ. Dashboard/chart code nằm ở chunk khoảng **415.6 kB**, không còn tải ngay cùng User routes. Largest chunks dưới 500 kB, build không còn cảnh báo cũ; không đổi warning limit, package versions hay lockfile để che warning.

Suspense có status; lỗi dynamic import có retry/reload boundary. SSR router regression dùng `renderToPipeableStream/onAllReady` để chờ lazy content thật, không thay test page bằng việc chỉ kiểm tra fallback.

## 10. Regression và database safety

- `dotnet restore SportHub.sln` / Release solution build: PASS, **0 warnings/errors**.
- Backend xUnit: **214 pass, 0 fail, 1 skip / 215**; skip vẫn là external-DB Module2 legacy test, không bật.
- Frontend: **67/67 tests pass**, gồm 66 baseline và timeout contract mới; Auth/Team tests không bị bỏ. Production build `--manifest` PASS, 2,888 modules. Không có lint script.
- MySQL Phase 8/9: **19/19 groups, 99 assertions**. Current baseline/tie/pagination, immutable #61, own authorization, missing proof/counter mismatch, VOID/CLOSING semantics và physical constraints đều pass.
- Hồi quy source-only Phase 2 **7/7**, Phase 3 **7/7**, Phase 4 **7/7**, Phase 5 **17/17**, Phase 6 **16/16**, Phase 7 **12/12**; tất cả cleanup true, failures rỗng.
- EF pending model changes: none. `git diff --check`: pass (cảnh báo line endings hiện hành không phải whitespace errors).

Sau performance và regression: **33 tables**, **32 business tables đều 0 rows**, history nguyên **16 migrations**, schema/content khớp trước. Không DROP/TRUNCATE/reset AUTO_INCREMENT, DDL/migration replay, grant/reset user thật hoặc clone access. Không chạy application seeders/destructive module runner.

Schema hash:

```text
614ED718655EE16B80D788047679055CC1ABAF9B2938165D3060F4938E1974C8
```

## 11. Evidence và tái lập

Artifact root `.local-database/rank-seasons-phase10/` (gitignored):

```text
baseline/                         initial screenshots + findings, gồm lỗi test-init đã được sửa
iteration-1/, flows-iteration-2/   failures giữ lại cho audit
final-verified/                   48 matrix + 25 flows, failures=[]
resize-verified-final/            resize flow, failures=[]
dialogs-and-profile-verified/     dialog + 5 profile-state captures, 5 flows pass
route-loading-verified/           route Suspense loading, pass
production-artifact-smoke/        6 compiled-route screenshots/scans, pass
baseline-bundle.json, after-bundle.json, performance-summary.json
frontend-tests-final.log, frontend-build-final.log, backend-tests.log
tools/                           QA dependencies riêng, không thuộc app package
preview-dist/                    QA build variant, không deploy
```

Mỗi browser-results.json lưu verified URL, browser version, viewport/theme/state, screenshot filename, failures. Không có manual reviewer sign-off giả. Lỗi init script `documentElement` chưa tồn tại ban đầu thuộc harness, được bỏ thao tác DOM trước document creation; test focus dùng chờ frame/React state ổn định, vẫn xác minh focus không thoát. Một flow pager ban đầu click nhầm selector pager trong lúc board loading; đã đặt navigation labels riêng và test đúng control. Không giảm tests/disable axe rules để che application bugs.

Raw MySQL performance evidence dưới `.local-database/rank-seasons-phase8/`:

| Lượt | Directory |
|---|---|
| Baseline | `20261116-124527_a99af62e8ee34de4a7913f0d3962ba38` |
| Sau batch/order tối ưu | `20261116-125444_0b06470fc8ca4f3aaa5ddbaadb261d41` |
| Cuối, gồm real HTTP | `20261116-131144_ad9aabb16e73442dbba0637f097db72d` |
| Full regression Phase 8/9 | `20261116-130500_40f26de65b8e43fea5b5fec1d400918c` |

`performance.json`, exact `fixtures.json`/`parents.json`, before/after và run-result được giữ ở mỗi lượt. Prefix cuối **rs_p8_13850add2ddd4d4b9922d8165460d4bf**, 512 users/2 Sports/8 Seasons/1,024 ranks/3,072 snapshots được cleanup; fixture grant cũng journal/cleanup. Full regression log: `.local-database/rank-seasons-phase8/validation-20261116-200446-505.log`, cùng logs từng phase.

```powershell
# Repository root: build/fixtures/HTTP/unit/regression Phase 2–9, source sporthub only.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase8.ps1 -Verify

# Sau khi suite khác đã cleanup và source được quan sát rỗng:
dotnet run --project tests/SportHub.RankSeasons.Phase8.Verify -c Release -- --measure
```

Browser/manual instructions nằm ở [checklist](../qa/rank-seasons-visual-keyboard-checklist.md). Npm download bị sandbox mạng cản ở lượt đầu; scoped escalation cài QA tools thành công, không thay sandbox/credentials. Không có auto-review rejection còn tồn đọng.

## 12. Files thay đổi

Frontend: App.jsx lazy routes; AdminShell/UserLayout drawer/brand/accessibility; rank-seasons page wrap/focus/paging/uncertain-response; season-ui keyboard regions/read-effect guard; Dialog popup wrap/height; profile labels; index.css existing contrast tokens; scoped seasonService timeout/error mapping; leaderboard pager/selected option. Mới `hooks/use-drawer-focus.js`, `components/shared/route-loading.jsx`, browser runner/flow files. Mở rộng tests SSR và visual fixture server, gồm chế độ serve compiled QA assets.

Backend: chỉ `Services/SeasonRankingReader.cs` để batch own metadata/snapshots và bỏ sort phụ của unique snapshot position. Verifier thêm `Phase10Performance.cs`, `Phase10HttpPerformance.cs`, mode `--measure` trong Program.cs. Không đổi API routes/write contracts, model/migration/supplemental schema/Team Elo.

## 13. Trạng thái và production blockers

| Trạng thái | Kết quả |
|---|---|
| PHASE10_CODE_COMPLETE | YES |
| BROWSER_QA_EXECUTED | YES — owned Edge, verified fixture origin |
| DESKTOP_VISUAL_VERIFIED | YES — phạm vi matrix và ảnh đại diện đã xem |
| MOBILE_VISUAL_VERIFIED | YES — viewport emulation, không phải thiết bị vật lý |
| KEYBOARD_QA_VERIFIED | YES — actual browser flows |
| ACCESSIBILITY_REVIEW_COMPLETE | YES — scoped code/keyboard/scanner; không certification |
| LEADERBOARD_PERFORMANCE_MEASURED | YES — synthetic warm DB + HTTP |
| READINESS_PERFORMANCE_MEASURED | YES — synthetic 0-Match graph, không production SLO |
| FRONTEND_TESTS_PASS | YES — 67/67 |
| FRONTEND_BUILD_PASS | YES |
| BACKEND_REGRESSION_PASS | YES |
| MYSQL_TESTED | YES |
| FIXTURES_CLEANED | YES |
| SCHEDULER_ENABLED_BY_DEFAULT | NO |
| PRODUCTION_FINALIZE_ENABLED | NO |

Không còn browser-environment blocker cho phạm vi Edge QA này. Các bước trước production: chốt performance budget và đo workload Match/receipt/volume thật ở staging; review inspector full-graph allocations, current-sort index khi có bằng chứng tải; reviewer screen-reader/touch/engine support matrix theo checklist; staging E2E với account disposable và quyền được review riêng. Local empty source và fixture benchmark không chứng nhận deployment khác sẵn sàng. Scheduler/finalize tiếp tục giữ disabled/unavailable, không có rollout toggle trong UI.
