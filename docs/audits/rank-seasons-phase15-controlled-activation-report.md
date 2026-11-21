# Phase 15 — Controlled finalization và scheduler activation

Ngày 18/11/2026, branch `feat/rank-seasons`. Tiếp tục code/harness Phase 14.3B và Final E2E Hardening; không tạo engine, database hoặc migration mới. Không commit/push/merge. **Production chưa được phép kích hoạt.**

**Kết quả cuối: PASS trong phạm vi ControlledE2E, production readiness vẫn NO.** Lượt re-verification sau bản sửa cấu hình cuối cùng PASS tại `20261118-082526_23806c393e644105bd2f2afacce8223f`; negative regression riêng PASS tại `20261118-082135_ba8aa10e20ee4596ac678521d418a8ab`. Không lấy các lượt lỗi làm PASS.

## Phân loại và nguyên nhân

| Loại | Hiện trạng và xử lý |
| --- | --- |
| Chức năng bị khóa chủ đích | Runtime DI dùng Unavailable gate; preview chỉ đọc; scheduler mặc định Disabled. Bổ sung policy E2E riêng, không biến candidate PASS thành production approval. |
| P1 bảo mật | Azure credential từng có trong appsettings và develop/history. Chuyển Azure/JWT local defaults sang `.env` ignored, loại khỏi build/publish, thêm `.env.example` và tests. Owner xác nhận key Azure cũ **đã rotate/revoke** trong hội thoại; không gọi Azure và không xác minh độc lập. Git history chưa scrub. |
| P2 chức năng | UI chưa có confirmation/finalize; thêm intent từ server, typed Season name, cảnh báo giảm 50%, kết quả/audit và xử lý unknown commit. |
| P2 vận hành | Worker chưa có owned Season scope cho activation E2E; thêm scope bắt buộc khi bật tại startup. |
| P3 bản dịch | Bổ sung thông báo tiếng Việt cho activation giới hạn, xác nhận, mất response, retry và audit. Machine values/API giữ nguyên. |
| Hạn chế kiểm thử | Real JWT trước đây chỉ có signed-expiry test host. Thêm TTL override có guard chỉ trong process E2E; mặc định production vẫn 2 giờ. |
| Hiệu năng/triển khai | Evidence graph, roster queries, diagnostics và lock contention cần workload đại diện. Workload E2E nhỏ không thay SLO, staging, least-privilege hoặc restore rehearsal. Không tối ưu suy đoán. |

## Runtime và security boundary

`RankSeasonRuntimePolicy`: mode mặc định `Disabled`; chỉ nhận `Disabled` hoặc `ControlledE2E`, mode sai fail startup. Controlled yêu cầu **Development + loopback:3306/sporthub_rs_e2e_phase143b + danh sách unique positive owned Season IDs**. Program kiểm trước seeders; `ControlledSeasonCompletionGate` kiểm lại effective `SELECT DATABASE()` trong engine transaction và delegate `MatchEvidenceCompletionGate` thật. Không dùng test-only `OwnedCandidateGate`, endpoint, header hoặc query để mở khóa.

DI giữ engine `RankSeasonFinalizeService`; production/out-of-scope tiếp tục 503. Adapter không có command bị từ chối trong controlled runtime. Current ACTIVE account/DB grant FINALIZE, expectedVersion, fingerprint, confirmation, state/time, enrollment/baseline, roster/receipts/sequence, Sport/Season/rank locks, immutable history và transaction snapshot/reset/audit giữ nguyên. Team Elo V1 và `floor(rating * 0.50m)` không thay đổi; cumulative counters giữ nguyên. Empty season vẫn workflow VOID riêng.

Preview bổ sung `controlledFinalizeEnabled`, `canFinalize`, `hasFinalizePermission`, `runtimeMode`; `productionFinalizeEnabled` vẫn false. Detail trả finalization audit để UI đọc lại sau mutation. Không thay `version`/`expectedVersion` hoặc semantics 409.

`.env` chỉ cung cấp AzureStorage/Jwt whitelist với priority thấp hơn appsettings/user-secrets/process/CLI; blank process Azure config vẫn vô hiệu hóa Azure trong E2E. Không đưa activation hay TTL keys vào loader. Không in secret/token/password, không sử dụng key cũ gọi Azure. Owner confirmation không thay review credential/history/secret-store deployment. Không tự rotate/revoke ngoài quyền.

Lượt resume phát hiện JSON còn chứa placeholder rỗng `AzureStorage:ConnectionString`/`Jwt:Key` và issuer/audience defaults, che local defaults do thứ tự provider. Đã bỏ các entry Azure/JWT đó khỏi JSON (không sửa `.env` hoặc secret value), thêm test load **appsettings thật + synthetic .env** để bảo đảm cấu hình local thực sự được dùng. Environment/user-secrets/CLI vẫn ưu tiên cao hơn. Key bí mật trên deployment lấy qua secret/environment configuration; Issuer/Audience đọc từ local/provider cấu hình và giữ existing code defaults khi thiếu. `.env.example` liệt kê các tên biến, không chứa credential.

JWT `Jwt:E2ETtlSeconds` chỉ 5..300 giây trên exact isolated Development target; mặc định 2 giờ. Startup từ chối override ngoài phạm vi. Signing, issuer/audience, lifetime validation và ClockSkew=0 không nới lỏng; không đổi clock hệ thống.

## Admin và scheduler

UI dùng `canFinalize` do server trả, yêu cầu nhập đúng tên mùa, gửi nguyên version/fingerprint/confirmation đã xem. Không tính Elo/fingerprint ở React. Chặn double submit. Thành công đọc lại detail/preview/audit; 400/401/403/409/503 hiển thị lỗi, không tự retry mutation. Timeout/unknown response giữ intent gốc qua refresh/version update; chỉ cho đọc trạng thái hoặc gửi lại cùng intent khi runtime/quyền hiện tại cho phép. Không tự lấy fingerprint mới để retry.

Scheduler process configuration độc lập, bắt buộc exact DB/Development/owned IDs khi Enabled. Worker chỉ UPCOMING → ACTIVE → CLOSING, giữ barrier/version/audit; không finalize/reset/VOID, không Admin toggle. Monitor phân biệt controlled runtime với production. Default settings vẫn Disabled. Runbook: [controlled activation](../operations/rank-seasons-finalization-runbook.md).

## Verification và bằng chứng

**Controlled real application E2E PASS** tại `.local-database/rank-seasons-phase11/20261118-080706_fff17903a75a4849ac1f615fb8805edb/`. `run-result.json` failures=[], 219 harness checks, 185 harness HTTP calls. Không dùng các lần runner thất bại làm bằng chứng PASS. Các lỗi runner trước đó gồm Playwright route bị xử lý hai lần, CDP bắt CORS OPTIONS thay POST, race đọc file proxy trước commit, dialog tự đóng trong khi runner bấm Hủy và Chromium tự gửi lại POST khi socket bị đóng. Giữ artifacts lỗi; mỗi run có cleanup và protected comparison. Sửa thêm UI để không hiện unknown-outcome banner khi request vẫn đang chạy.

Real browser dùng Vite/Edge, Program.cs/AuthService/MySQL thật. Proxy loopback 5192 → API 5190 chỉ là transport fault cho đúng một POST finalize của owned Season: chuyển request thật, sau upstream 200 Finalized giữ response cho tới client timeout và lưu metadata an toàn. Đóng socket ngay khiến Chromium transparently retry POST và nhận AlreadyFinalized, nên không kiểm được unknown-commit UI; lần cuối giữ response thay vì đóng socket. Không mock response, không fault endpoint production, không sửa global network. Retry thủ công tiếp theo đi API thật bình thường.

## Files và trạng thái kế thừa

- Backend runtime: `RankSeasonRuntimePolicy`, DI, Program startup guards, finalize engine adapter/scope checks, inspector, admin reader/controller, scheduler scope. Không sửa calculator, candidate policy, plan/hash serialization hoặc migrations.
- Local config: `LocalDotEnvConfiguration`, `JwtConfiguration`/`JwtHelper`, csproj exclusions và `.env.example`. `.env` đã có từ yêu cầu trước, ignored và không in nội dung; lượt resume không sửa secret.
- Frontend: `season-finalization-preview.jsx`, `season-monitoring.jsx`, SeasonDetail trong `rank-seasons.jsx`, `seasonService.js`, preview client/projection tests.
- Tests: runtime/TTL/scheduler guard tests, local dotenv precedence tests; hai assertions DI cũ đổi sang resolve service vì registration dùng factory, không xóa tests cũ. Verifier `ApplicationE2E*`, `Phase15Scenario`, CLI và real browser/transport runner mở rộng harness hiện có.
- Docs: báo cáo này, finalization runbook và chú thích giới hạn source-write trong performance/rollout guide. Các reports Phase 14.2/14.3/14.3B/Final Hardening chưa tracked là kế thừa, giữ nguyên phạm vi lịch sử.

Resume kiểm branch/status/diff/new files và registry trước mutation; read-only inspect tại `20261118-080702_7c38df4726b248228eb00f0372914855` xác nhận baseline, 17 migrations/34 tables và model/schema hợp lệ. Các run lỗi đã có cleanup Verified=true và protected before/after bằng nhau. Không finalization lại Season cũ; mỗi run có registry exact IDs riêng sau preflight.

## Regression đã chạy trong lượt resume

| Kiểm tra | Kết quả | Evidence |
| --- | --- | --- |
| Backend Release build | PASS, 0 warnings/errors | `.local-database/phase15-build.log` (build trước E2E mới nhất, code backend không đổi sau đó) |
| Backend xUnit | PASS 258, SKIP 1, FAIL 0 | `.local-database/phase15-tests-resume.log`; gồm actual-JSON dotenv precedence regression; skipped Module2 reservation MySQL không được tính PASS |
| Frontend tests | PASS 97, FAIL 0 | `.local-database/phase15-frontend-tests.log` |
| Frontend production build | PASS | `.local-database/phase15-frontend-build.log` |
| git diff --check | PASS, exit 0 | `.local-database/rank-seasons-phase15/diff-check-result.json`; chỉ cảnh báo LF/CRLF |

Không chạy lại source-write wrappers Phase 2–13 do hai protected database chỉ được đọc. Giữ kết quả lịch sử riêng; xUnit và workflow MySQL E2E mới kiểm tra phần bị ảnh hưởng. Không tự diễn giải test skipped hoặc history PASS thành lượt regression mới.

Static review metadata: branch đúng, không staged files/unmerged files/conflict markers, không migration thay đổi trong working tree, không `.env`/dump/backup/screenshots nằm trong changed/untracked Git paths. Diff với develop vẫn có migrations của các phase trước; Phase 15 không thêm/sửa migration. `.env` ignored, appsettings không chứa Azure AccountKey/JWT key. Artifact `security-review.json` chỉ lưu metadata, không credential. Chưa thực hiện merge thử, push hoặc PR.

## Real frontend negative regression

Rerun existing harness (không viết lại framework) PASS tại `20261118-082135_ba8aa10e20ee4596ac678521d418a8ab`: 158 harness checks, 131 harness HTTP calls, 10 browser check groups, 48 browser API response entries, 18 screenshots. Negative và post-restart failures=[]; cleanup Verified=true, protected content/schema before/after bằng nhau.

| Case | Kết quả |
| --- | --- |
| Anonymous / invalid JWT | PASS — API thật 401, protected UI/login/session behavior |
| Current DB revoke | PASS — 403; detail projection/actions và list rows/create action biến mất; restore chỉ owned role |
| Validation / missing resource | PASS — real 400/404, thông báo tiếng Việt, role alert |
| Stale version | PASS — actor khác activate/close thật, dialog cũ POST nhận 409; lỗi hiển thị trên detail sau dialog đóng |
| Timeout/retry | PASS — context giữ request đến axios timeout thật 30 giây, loading/error rồi keyboard Enter retry nhận API 200 |
| Rapid Sport/Season | PASS — giữ response 24-player thật, đổi sang Sport 0-player; response muộn 200 không ghi đè state mới; đổi lại khôi phục 24 players |
| Searchable combobox | PASS — ArrowDown/Enter cho Sport và Season với API thật |
| Error accessibility | PASS giới hạn — axe WCAG2/2.1 A/AA trên alert nodes của 400/403/404/timeout, không violations; không full-page certification |
| Preview / Disabled finalize | PASS — browser preview chỉ GET; authorized harness POST 503, không mutation; scheduler Disabled |
| Restart | PASS — login lại thật, đọc đúng Elo/season và mobile-dark pages |

Các lỗi harness bổ sung đã sửa: navigation budget 15 giây quá ngắn cho cold Vite; assertion tìm 409 trong dialog đã đóng; Windows EPERM rename handshake khi verifier giữ file mở. Chỉ tăng navigation timeout và bounded retry cho transient EPERM/EACCES/EBUSY của IPC file; không retry mutation/network tự động, không mock response. Các run lỗi vẫn lưu riêng và đã cleanup. `negative-summary.json` và `all-run-cleanup.json` chứa metadata kiểm chứng.

Giới hạn UI error coverage: các mã lỗi trên được kiểm với Admin read/lifecycle/create workflow và HTTP finalize; không tuyên bố đã fault-inject mọi mã 400/401/403/409/503 trực tiếp tại từng bước của dialog finalize. Real JWT expiration có scope application riêng nêu dưới; test-host expiration trong legacy hardening không thay thế nó.

## Controlled application E2E results

Lượt cuối **sau sửa actual-JSON dotenv precedence**: `.local-database/rank-seasons-phase11/20261118-082526_23806c393e644105bd2f2afacce8223f/`, failures=[], 219 checks, 183 harness HTTP calls, 34 screenshots; controlled/scheduler browser failures=[] với 132/31 API response entries. Season 41/audit 17 có 24 snapshots/version 3→4; concurrency mùa 42 trả Finalized + AlreadyFinalized cùng audit 18. SameIntent/SameAudit/ServerCommitted đều true. Scheduler/VOID và real JWT expiry tiếp tục PASS (ExpiresAtUtc 2026-11-18T08:32:15Z, 200→401→new login 200). Cleanup Verified=true, protected content/schema bằng nhau. `evidence-summary.json` trỏ tới lượt cuối này.

Bảng bên dưới mô tả chi tiết lần ControlledE2E PASS đầu tiên (IDs khác do mỗi run tạo owned fixtures mới); lượt cuối lặp lại toàn workflow trên build/cấu hình cuối cùng. Negative browser regression chạy ngay trước bản sửa JSON; frontend code không đổi sau negative run, actual application login/JWT/startup đã được re-verify trong lượt ControlledE2E cuối.

| Case | Kết quả và bằng chứng đúng phạm vi |
| --- | --- |
| Disabled | Real authorized POST 503, không snapshots/audits; scheduler false trước activation. |
| Candidate/version/grant | Preview thật cho canFinalize=true khi đủ điều kiện; expectedVersion sai và stale fingerprint 409; current FINALIZE grant bị thu hồi 403. Empty candidate vẫn 409 khi runtime Enabled. |
| UI finalize | Nhập đúng tên mùa, submit thật, COMMIT thành công trước transport timeout; đọc lại CLOSED/version 4/audit. `transport-fault-result.json`, browser lostResponse fields đều true. |
| Snapshots/Elo/audit | Season 28: 24 snapshots, audit 14, version 3→4; final ratings 16/0/−16, next ratings 8/0/−8. Từng player được so snapshot/live reset và cumulative counters không đổi. `phase15-primary-finalization.json`, `checks.json`. |
| Idempotency/restart | UI retry bằng Enter gửi hai bodies giống hệt, AlreadyFinalized cùng audit; HTTP retry và application restart retry cũng 200. Không tạo audit/snapshot/reset lần hai. |
| Rollback | Bốn fault boundaries after-snapshots, after-reset, before-audit, before-commit đều rollback; không snapshots/audit, state/version giữ CLOSING/3, ratings/counters/UpdatedAt khôi phục. **MySQL engine integration với test-assembly interceptors**, không phải fault endpoint trong Program.cs. `phase15-rollback.json`. |
| Next season | API activate mùa 29 ghi 24 enrollments theo Elo sau reset/cumulative baseline; result Match thứ hai qua API thật, không SQL-set rating/receipt/snapshot. |
| Concurrent Admins | Hai real login actors gọi HTTP đồng thời: Finalized + AlreadyFinalized, audit 15, snapshotCount 24, cùng fingerprint/time. `phase15-concurrent.json`. |
| Scheduler | Process thật Enabled, scope duy nhất Season 30, poll 10 giây; UPCOMING→ACTIVE→CLOSING, đúng 2 lifecycle audits source SCHEDULER, không duplicate sau tick tiếp và không finalization audit. Monitor và browser Enabled thật; sau đó restart Disabled. |
| Empty/VOID | Empty candidate không được finalize; manual API VOID có reason, VOIDED và đúng 1 VOID audit; scheduler không thực hiện VOID. |
| JWT expiry | **REAL_APPLICATION_E2E**: cùng Program/AuthService phát hành token TTL 7 giây, 200 trước hạn, chờ 8.5 giây rồi chính token đó 401; real login lại 200. `phase15-real-jwt-expiry.json`. Không dùng token test host/malformed làm bằng chứng này. |
| Cleanup/protected | `cleanup.json Verified=true`, final ID sets bằng startup baseline. `protected-before.json` và `protected-after.json` bằng nhau cho toàn content/schema của sporthub và sporthub_rs_e2e. Không clone/migrations/DDL/real grants. |

## Browser QA và measurements

Edge headless + Vite/API/MySQL thật: light/dark × 1440×900 và 390×844, confirmation/timeout/read-state/same-intent retry/CLOSED/reload/Leaderboard/Profile/readiness/scheduler. Controlled browser failures=[] (132 API response metadata entries), scheduler browser failures=[] (31). Tổng **34 screenshots**, gồm Disabled mobile-dark (6), Controlled matrix (23) và Enabled scheduler mobile-dark (5).

Ảnh đã xem trực tiếp: `phase15-controlled-finalize-light-1440-lost-response-committed.png` và `phase15-controlled-finalize-dark-390-closed.png`. Nội dung đọc được, không tràn ngang viewport ở mobile, audit và trạng thái rõ ràng. Confirmation label/dialog role và keyboard Enter retry được runner kiểm; không tuyên bố full-page WCAG hay screen-reader certification. Ảnh và logs giữ local ignored, không upload.

Workload bị giới hạn: 24 players, 1 completed ranked Match/mùa, 2 mùa có result, 2 concurrent finalize actors, 1 empty scheduler Season. Bốn preview HTTP samples 19.2942–309.054 ms; first/warm mixed, không phải p95/p99. Hai idempotent POST samples 2044.0503 và 275.2851 ms, gồm restart/warm-up khác nhau; không dùng làm finalize capacity SLO. `phase15-measurements.json` elapsed 225332.8957 ms gồm browser/wall-clock waits/fault drills, **không phải service latency benchmark**.

EXPLAIN bounded Match lookup: access `ref`, key `uq_season_result_sequence`, rows estimate 1, `Using index` (`phase15-explain.json`). Không thêm index hoặc giảm validation. Per-Match roster reads, full graph allocations/diagnostics scans và production lock contention vẫn cần workload đại diện/profiler; Phase 13 matrix lịch sử không được rerun trên source trong lượt này. Production performance approval vẫn NO.

## Final cleanup và độc lập kiểm tra lại

Sau khi tất cả app/browser processes do harness tạo đã dừng, chạy read-only `--e2e143b-inspect` tại `20261118-083232_efff6bc0074241cc8c600c2f3cd388a1`: PASS schema/model/baseline, 17 migrations/34 tables; baseline giữ Roles 4, Permissions 43, RolePermissions 85, Users/UserProfiles 4, UserRoles 7, Sports 6, EF history 17. Scenario Seasons/matches/ranks/enrollments/snapshots/audits không còn. Không reset AUTO_INCREMENT.

Mọi Phase 15 run có cleanup artifact đều Verified=true và protected comparisons=true (`all-run-cleanup.json`), gồm các run runner lỗi. Exact IDs được ghi trong registry kể cả API-generated snapshots/audits sau COMMIT. Không để lại owned Admin grants. Không xóa startup baseline; không DROP/TRUNCATE/clone/schema replay hoặc sửa protected database. Azure credential-pattern scan chỉ báo metadata không có match trong scoped source/docs/tests/scripts; đây không thay comprehensive secret/history review. Không có `.env` trong Release output đã kiểm.

## Production prerequisites và giới hạn

- Staging workload/legacy review, backup + restore rehearsal chưa thực hiện trong Phase 15.
- DB account hiện có chưa được chứng nhận least privilege; harness có target guards không thay DB privilege separation.
- Owner chưa phê duyệt p95/p99 SLO, production capacity/lock budgets, monitoring/alerting, operator grants hoặc release window.
- Security review deployment/history/secret-store chưa hoàn tất. Azure rotation là owner-confirmed, không independent verification; JWT local migration không chứng minh lịch sử credential đã an toàn.
- Không mở production bằng một flag; policy hiện tại chủ động từ chối production/source targets. Cần review thay đổi deployment/policy riêng cùng toàn bộ prerequisites.

## Flags

YES bên dưới chỉ áp dụng exact isolated E2E run đã nêu, không cấp quyền production.

| Flag | Giá trị / phạm vi |
| --- | --- |
| FINALIZATION_RUNTIME_IMPLEMENTED | YES — guarded runtime, default Disabled |
| CONTROLLED_E2E_FINALIZATION_PASS | YES — REAL_APPLICATION_E2E |
| SNAPSHOT_AND_ELO_RESET_PASS | YES — 24 players, exact checks |
| IDEMPOTENCY_PASS | YES — identical intent, retry/restart |
| CONCURRENT_FINALIZE_PASS | YES — 2 real actors, 1 audit |
| SCHEDULER_E2E_ENABLED_VERIFIED | YES — scoped worker, 2 transitions |
| VOID_ADMIN_VERIFIED | YES — manual API + audit |
| REAL_APPLICATION_JWT_EXPIRY_VERIFIED | YES — real AuthService, process-only TTL |
| SECURITY_REVIEW_PASS | NO — review local có giới hạn; deployment/history/least privilege chưa được phê duyệt |
| PROTECTED_DATABASES_UNCHANGED | YES — content/schema comparisons |
| E2E_FIXTURES_CLEANED | YES — exact ID registry, baseline preserved |
| STAGING_REHEARSAL_VERIFIED | NO — chưa thực hiện |
| PRODUCTION_FINALIZE_ENABLED | NO |
| PRODUCTION_SCHEDULER_ENABLED | NO |
| PRODUCTION_READY | NO |
