# Rank Seasons Phase 12 — Admin preview và staging readiness

Ngày 17/11/2026, Asia/Bangkok. Nhánh `feat/rank-seasons`, baseline HEAD `2a70dcf134b70eaf58fc15823dd999512e9d6d32`, working tree ban đầu sạch. Kế thừa Phase 1–11; không viết lại engine, sửa migration cũ hoặc commit/push/merge/rebase/reset. Preflight thực tế: localhost:3306/sporthub, 17 migrations, 34 tables; không truy cập clone Phase 7.

```text
PHASE12_CODE_COMPLETE=YES
ADMIN_PREVIEW_UI_VERIFIED=YES
PREVIEW_READ_ONLY_VERIFIED=YES
PERFORMANCE_MEASURED=YES
PRODUCTION_PERFORMANCE_PASS=NO
FRONTEND_TESTS_PASS=YES
BACKEND_REGRESSION_PASS=YES
MYSQL_TESTED=YES
FIXTURES_CLEANED=YES
REAL_LEGACY_REHEARSAL_VERIFIED=NO
SCHEDULER_ENABLED_BY_DEFAULT=NO
PRODUCTION_FINALIZE_ENABLED=NO
```

## Implementation

Thêm `SeasonFinalizationPreview` vào chi tiết mùa trong AdminShell hiện hữu. API client chỉ thêm GET `/rank-seasons/{id}/finalize-preview?page=…&size=20` với timeout 60s. Không có client finalize method, nút hoặc POST finalize, kể cả actor có quyền rủi ro cao. Không sửa runtime backend, UnavailableSeasonMatchCompletionGate, scheduler config, secrets, permission grants thật hoặc schema; giữ 17 migrations.

Section hiển thị tên/môn, trạng thái/version, player/completed/pending counts, candidate readiness/blockers, snapshot count, Elo totals, thời điểm capture và bảng projection. RankTierBadge/EloValue tái sử dụng Phase 10.3; next-season Elo là giá trị backend, không suy ra tier từ điểm mới trên React. FinalPosition, finalRating/tier và counters đều dùng nguyên response. Dấu 0 giữ nguyên, null là “Chưa xác định”. Fingerprint/policy chỉ trong details “Thông tin kỹ thuật”.

Phân biệt dữ liệu chưa đủ điều kiện, candidate pass nhưng production chưa được phép, empty cần VOID, pending, CLOSED, VOIDED. Terminal states không hiển thị projection chờ finalize. Nội dung mới và blockers dùng tiếng Việt; thông báo bắt buộc: “Chức năng chốt mùa chưa được kích hoạt trên hệ thống này.” Parent detail prose cũng không còn nói chưa có snapshot đối với CLOSED.

Preview không tham gia điều kiện activate/close/VOID; các thao tác đó vẫn dùng readiness/version hiện hữu. MANAGE_RANK_SEASONS qua SeasonAdminRoute + backend current DB checks. Error/403 xóa projection cũ và cho retry; không giữ data như approval. `useSeasonRead` hiện hữu ẩn data trước khi effect request mới chạy, bỏ late responses sau đổi page/id/revision. Refresh preview reset page 1; refresh/lifecycle update parent đổi revision hoặc remount theo version. Không truyền fingerprint sang mutation khác.

## Frontend và browser QA

Frontend **91 tests pass, 0 fail/skip**, production build PASS. Thêm 8 tests cho GET client/page contract, exact server values, distinct states/terminal rows và Vietnamese blockers. Không giảm test cũ. Backend auth/read-only tests Phase 11 giữ nguyên.

Microsoft Edge headless **157.0.4341.60**, Playwright/axe Phase 10 hiện có, context riêng vi-VN/Asia/Bangkok, chỉ origin localhost:5184. Fixture JWT/mock API không truy cập database hoặc API thật. 32 screenshots: light/dark × 390/1440px × valid/empty/pending/missing-proof/CLOSED/VOIDED/500/403. Axe main WCAG2A/AA/2.1AA 0 violations, document không overflow. Kiểm pagination #1→#21, refresh về #1/version mới, details bằng Enter, retry sau lỗi, không request mutation. Đã xem trực tiếp screenshot desktop light và mobile dark; bảng hẹp cuộn ngang trong vùng có focus/label. Thêm hướng dẫn cuộn ngang trên mobile.

Artifacts: `.local-database/rank-seasons-phase12/{frontend-tests.log,frontend-build.log,browser.log,browser/results.json,browser/*.png}`. Browser assertions không thay thế manual screen-reader certification; chưa tuyên bố đã kiểm với NVDA/JAWS.

## Read-only và regression

Giữ nguyên transaction server READ ONLY/REPEATABLE READ, candidate receipt/baseline validation và Sport barrier. Source preflight không mutate; full Phase 11 suite kiểm content hashes trước/sau preview, stable fingerprint qua page, permission revocation, stale evidence, missing enrollment/proof, pending/unbound/legacy, empty, CLOSED retry, audit/snapshot integrity và rollback. Các tests cũ Phase 2–8 cùng Phase 9/10.2 read contracts chạy lại qua wrapper Phase 11.

Backend Release PASS (0 warnings/errors) và xUnit **231 pass/1 skip** hiện hữu (external MySQL test bị guard, không thêm skip). Full wrapper Phase 11 exit 0: **16 nhóm/237 assertions** gồm benchmark đầu, toàn bộ Phase 11 cũ và hồi quy Phase 8→2; Phase 8 bao phủ Phase 9/10.2 read contracts. EF no pending model changes; `git diff --check` và kiểm whitespace các file mới PASS. Sau đó build lại và chạy benchmark riêng phiên bản cuối có deterministic snapshot pause: **57 assertions PASS**, không thay runtime backend hoặc bỏ tests chuẩn.

## Performance methodology và findings

Thêm case Phase 12 trong verifier Phase 11 (không thay/xóa 15 case cũ); test-only partial suite, dùng exact registry/recovery/cleanup `rs_p11_` đã được phép. Benchmark riêng cũng gọi preflight, diagnostics và content/schema cleanup như full suite. Không production DI switch hoặc config bypass.

Ba workload trên ba Sport khác nhau: 14/34/54 players, mỗi Sport có một Season chính; helpers có thêm Sport/Season đối chứng. Mỗi tournament 8 frozen-roster teams, bracket 7 matches. Baseline một NORMAL match (4 receipts). Hai workload lớn hoàn tất bracket với 3 WALKOVER chưa start, 2 FORFEIT đã start và 1 DRAW có tie-break: 4 bound matches, 10 receipts mỗi bracket, ngoài 3 unbound explained WALKOVER. Tổng measured targets: 3 Seasons, 102 ranks, 21 tournament matches, 9 bound results, 24 receipts. Không dùng tên/tài khoản thật hoặc seed fake receipts.

Đo mỗi target ở page size 1/20/100 và bốn concurrent previews, rồi controlled finalize. Stopwatch wall latency; MySQL session `Questions` delta bao gồm EF + raw ADO, trừ probe cuối; `GC.GetTotalAllocatedBytes(true)` là allocations toàn process, đặc biệt concurrent samples không phải isolated per-request allocation. Global Innodb_row_lock counters trước/sau chỉ là cửa sổ local, có thể chịu ảnh hưởng session khác. Finalize timing gồm fixture commit journal, không phải production engine thuần. Throughput snapshot được tính từ player count / finalize elapsed; không suy ra SLO từ một sample.

Phép thử bổ sung giữ một preview sau SELECT Season trong READ ONLY snapshot, cho Match Result khác context commit rồi thả reader. Preview cũ vẫn thấy pending, fresh preview có hash mới và pass; không trộn receipt/state của hai thời điểm. Không dùng semaphore trong runtime, chỉ interceptor định vị test.

SQL validation vẫn quét toàn evidence; page size không giảm query work. Session query count tăng từ 24 (1 match) lên 57 (4 matches), phù hợp N+1 per-match roster/history/candidate checks. Finalize thêm per-user locks theo thứ tự UserId và journal queries. Không bỏ validation/baseline/barrier, không thêm index hoặc thay SQL runtime. Physical schema/index/FK/trigger checks kế thừa verifier; không tuyên bố đã có EXPLAIN/production query-plan tuning. Cần profile deployment cardinality và nhiều matches hơn trước tối ưu. Corrupt fixtures vẫn fail gate trong case C, clean fixtures pass, không “tăng tốc” bằng giảm chứng cứ.

Số đo cuối (một sample mỗi size; bảng dưới lấy size 20, không bao gồm concurrent samples):

| Players / bound matches / receipts | Preview ms / session queries | Process allocation preview | Finalize ms / queries | Snapshot throughput |
|---|---|---|---|---|
| 14 / 1 / 4 | 13.5855 / 24 | 1,282,928 bytes | 138.4403 / 128 | ~101 records/s |
| 34 / 4 / 10 | 45.1860 / 57 | 3,941,744 bytes | 148.1555 / 276 | ~229 records/s |
| 54 / 4 / 10 | 64.9674 / 57 | 4,499,112 bytes | 323.0659 / 376 | ~167 records/s |

Finalize process allocations lần lượt 6,598,104 / 11,887,640 / 16,176,888 bytes. Page size 1/20/100 đều cùng query count ở mỗi target; latency dao động, không suy ra page 1 nhanh hơn vì vẫn full evidence scan. JSON có đủ 24 samples (3 × (3 sizes + 4 concurrent + finalize)). Global row_lock_waits 45→45 và row_lock_time 2,099→2,099 ms, current_waits 0 ở hai mốc; không ghi nhận tăng trong cửa sổ đo. Deadlock/timeout là lỗi làm case fail; không quan sát lỗi đó, chưa đo được production budgets hay lock contention stress.

**MEASURED/PARTIAL**, không p95/p99, không approved SLO, không production performance PASS. Cardinality còn nhỏ; receipt-heavy production workload, independent scaling theo match count/player count, load dài hạn và query-plan tuning vẫn cần rehearsal được phép. Các sample trước được giữ riêng, không cherry-pick để tuyên bố PASS hiệu năng.

## Safety, handoff và giới hạn

Cleanup exact owned IDs theo FK, durable IDs ghi trước COMMIT kể cả response-loss; so toàn bộ row/content hashes và canonical schema trước–sau, không reset AUTO_INCREMENT. Không DROP/TRUNCATE, replay migration, sửa audit bất biến, backfill legacy, grant real user, staging clone mới hoặc truy cập clone Phase 7. Final benchmark prefix `rs_p11_c183006a7aaa44348993227f4e8e14e9`: 102 synthetic users, 10 owned Sports/10 Seasons (bao gồm đối chứng), 264 total ranks, 102 snapshots; cleanup Verified=true, fixtures Cleaned=true, failures=[]. Source cuối: 17 migrations, 34 tables, 33 business tables đều 0 rows, diagnostics NOT_ESTABLISHED_NO_DATA.

Evidence chính:

- `.local-database/rank-seasons-phase12/preflight.log`, `backend-regression.log` (wrapper exit 0), `final-build.log`, `final-benchmark.log` (exit 0), frontend/browser logs như trên.
- Full suite `.local-database/rank-seasons-phase11/20261117-135934_678d47091eaa4ff68e1983b3f8950d59/` (16 nhóm/237 assertions, benchmark ban đầu, cleanup).
- Final benchmark `.local-database/rank-seasons-phase11/20261117-140636_573254d3f6634019963c424f71458962/`: `phase12-performance.json`, `case-results.json`, `cleanup-comparison.json`, exact journals, before/after và pre/post diagnostics. Field Seasons=1 xác nhận đúng số Season chính mỗi measured Sport; helpers đối chứng được liệt kê riêng ở cleanup inventory.
- Full regression transcript `.local-database/rank-seasons-phase11/validation-20261117-205927-655.log`. Các regression artifacts Phase 2–8 được link theo đường dẫn Evidence trong log, không chạy clone modes.

[Checklist QA/staging](../qa/rank-seasons-finalization-preview-checklist.md) ghi rõ phần đã kiểm và phần chưa được chứng nhận. [Runbook Phase 11](../operations/rank-seasons-finalization-runbook.md) tiếp tục áp dụng: production principal phải deny DELETE immutable tables; actual deployment legacy evidence, backup/restore được duyệt, staging rehearsal, FINALIZE_RANK_SEASONS approval, lock/deadlock/timeout budgets, monitoring/audit retention và mất response sau commit đều là rollout prerequisites. Phase 12 không tự thực hiện các bước vận hành ngoài phạm vi; production finalize và scheduler tiếp tục tắt.
