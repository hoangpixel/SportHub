# Rank Seasons Phase 13 — Evidence query scaling

17/11/2026, Asia/Bangkok. Branch `feat/rank-seasons`, baseline HEAD `eb74127f99f36ce2569efd7634a138b6d9e842fc`, working tree ban đầu sạch. Đọc lại source/report Phase 11/12, runbook/checklist, repositories, validators, diagnostics, enrollment, engine và verification harness. Không commit/push/merge/rebase/reset.

```text
PHASE13_CODE_COMPLETE=YES
MYSQL_TESTED=YES
EVIDENCE_QUERY_OPTIMIZATION_VERIFIED=YES
PREVIEW_CONSISTENCY_VERIFIED=YES
CANDIDATE_GATE_REGRESSION_PASS=YES
FINALIZE_TRANSACTION_REGRESSION_PASS=YES
PERFORMANCE_MEASURED=YES
PRODUCTION_PERFORMANCE_PASS=NO
FRONTEND_CONTRACT_UNCHANGED=YES
FIXTURES_CLEANED=YES
REAL_LEGACY_REHEARSAL_VERIFIED=NO
SCHEDULER_ENABLED_BY_DEFAULT=NO
PRODUCTION_FINALIZE_ENABLED=NO
```

## Phân tích trước sửa

Không suy luận root cause chỉ từ Questions tổng. Đối chiếu call graph và SQL thực tế:

- Inspector: mỗi Match gọi Find, History, Roster để hash.
- Candidate: đọc lại current Season/ranks/enrollments, hai scope-ID queries; mỗi bound Match lại Find/History và EvidenceValid tải Roster. Unbound WALKOVER đọc Find/History, validator không tải roster.
- Diagnostics: mỗi Match Find/History; completed Match tải roster cho diagnostic rồi validator tải lại.
- Không có client-side SQL/receipt; Team Elo V1 tính thuần từ input, không query/receipt. Query roster có server-side EXISTS TeamMembers theo user; không phải round trip riêng/user.
- Per-user SELECT FOR UPDATE ở finalize là khóa có chủ ý, không batch lại hoặc đổi thứ tự để giảm count. RR/session setup/restore và permission reads cũng phải giữ.

Baseline thực chạy lại trước sửa, schema 17/34, source guard/cleanup: `.local-database/rank-seasons-phase13/before.log`, evidence `.local-database/rank-seasons-phase11/20261117-141616_58474a8dd4f544369008ff16b145c077/`. Session count xác nhận 24 với 1 bound Match, 57 với 4 bound + 3 explained WALKOVER. Dữ liệu mới qua domain/services thật, không fake receipts.

## Thay đổi

`MatchIntegrationRepository.EvidenceAsync`: hai parameterized SELECT/chunk (Match records + receipts), chunk 256 sorted/deduplicated IDs; receipt map keyed MatchId, history ORDER BY match_id,user_id. Mapper Find/History dùng chung với per-row methods nên UTC/null/identity fields không đổi. Roster giữ query/validator hiện hữu một lần/Match, nonlocking cho evidence capture. Mismatch/missing Match làm throw, không trả graph thiếu.

Inspector materialize một graph rồi tái sử dụng cho fingerprint và candidate trong cùng transaction; không re-read graph vừa hash. Gate dùng cùng core CapturedAsync cho direct gate/captured graph; direct call vẫn đọc fresh scoped graph, không dùng preview cũ. Receipt grouping theo UserId chỉ sau validate full Match scope/sequence. Enrollment, receipt chain/counters, full-population plan và Elo policy giữ nguyên. Không sửa snapshot/audit serialization hoặc rating calculator.

RankedMatchService có một evidence validation core, public writer/retry path vẫn dùng roster loader/locks cũ; captured path chỉ thay nguồn roster, không bỏ validation. Diagnostics cũng dùng graph/captured validator thay lặp I/O. Không cache cross-request, không memory semaphore chống duplicate, không frontend/API mutation/config bypass.

Internal reference loader chỉ truy cập từ friend verifier assembly, dùng original Find/History/Roster trong cùng consistency boundary. Nó không bỏ gate hoặc authorization ở runtime API. So graph JSON, projection, blockers, positions và fingerprint byte-for-byte với batch trên cùng IDs/snapshot; không sửa expected hash cho pass. History/frozen-roster ordering, UTC và null values giữ nguyên. Snapshot/audit historical hash code không thay đổi.

## Số đo before/after và giới hạn

Cùng Phase 12 workload definitions (14/34/54 players), fresh exact-owned fixtures mỗi lần; source schema/config không đổi. Bảng lấy size 20, một sample local, thời gian không phải median hoặc SLO:

| Players / bound / receipts | Preview queries trước→sau | Preview ms trước→sau | Finalize queries trước→sau | Finalize ms trước→sau |
|---|---|---|---|---|
| 14 / 1 / 4 | 24→16 | 11.5338→7.1925 | 128→120 | 133.0130→50.5282 |
| 34 / 4 / 10 | 57→22 | 21.8353→13.4032 | 276→232 | 83.9510→90.3990 |
| 54 / 4 / 10 | 57→22 | 29.6671→13.4550 | 376→332 | 129.2507→108.0085 |

After evidence `.local-database/rank-seasons-phase11/20261117-142024_4e9f87fa4f354bbbac93298613c55505/phase12-performance.json`. Query reduction có bằng chứng; không tuyên bố mọi latency đều cải thiện (34-player finalize sample chậm hơn). Cả hai gồm instrumentation/journal, IDs/cache/machine scheduling khác; không dùng so sánh sample để chứng nhận p95/p99.

Ma trận cuối tách population (14/214/514) × empty/pending/1 NORMAL/7 NORMAL, ba samples mỗi page size 1/20/100; cùng-snapshot reference/batch thêm ba samples/loader/target. Phase 12 mixed bracket giữ NORMAL/DRAW/tie-break/FORFEIT/WALKOVER, concurrent preview và deterministic preview-read vs Match Result commit. Roster/receipt tạo qua actual registration/start/result services; không seed fake history. Read-only preview không trộn state trước/sau commit.

EF fingerprints là SHA-256 normalized command template và ReaderExecuted duration, không parameter/token/PII. EF count không gồm raw ADO; session Questions dùng làm tổng round trips. Handler_read delta là logical handler operations, không physical I/O pages. Process allocations gồm instrumentation/probes/concurrent work, không isolated request heap. Payload measured UTF-8 JSON bytes. Capture reference/batch latency nằm trong cùng snapshot đã mở; service preview gồm auth/transaction setup/restore; real loopback HTTP gồm JWT/current DB auth/MVC/serialization; controlled finalize còn có commit journal. Không trộn các loại latency.

EXPLAIN read-only cho bound sequence và receipt point/batch access. Quan sát index `uq_season_result_sequence` và `uq_match_participants_1`, access ref/covering cho point shape; không có bằng chứng yêu cầu migration/index mới. Giữ **17 migrations**, model/schema/triggers không đổi. Roster vẫn N queries, graph memory vẫn proportional toàn evidence, diagnostics scope vẫn read graph như trước; Phase 13 không tuyên bố đã loại toàn bộ N+1 hay đạt production capacity. Không flush caches để giả lập server-cold hoặc đổi DB settings. First-in-run/warm samples được phân biệt với true cold cache (NOT_EXECUTED).

### Ma trận cuối

108 service preview samples (12 targets × 3 page sizes × 3 samples), 72 same-snapshot loader samples, 48 concurrent preview samples, 12 finalize attempts. Target matrix có 2,968 synthetic users, 36 owned Sports/Seasons kể cả đối chứng, 8,036 total ranks. Có 63 tournament Match rows: 24 completed bound results, 3 pending và 36 chưa hoạt động; 60 completed receipts cộng 12 pending participant rows. Mixed administrative/DRAW workload được giữ trong Phase 12 case riêng. Không gộp pending participant rows thành valid result receipts.

Median service preview size 20 (3 samples mỗi ô):

| Players | Empty ms / queries | Pending ms / queries | 1 NORMAL ms / queries | 7 NORMAL ms / queries |
|---|---|---|---|---|
| 14 | 7.8883 / 13 | 8.7873 / 16 | 8.1389 / 16 | 15.7205 / 22 |
| 214 | 10.4767 / 13 | 10.0542 / 16 | 9.1076 / 16 | 11.9680 / 22 |
| 514 | 10.4758 / 13 | 11.7841 / 16 | 13.7544 / 16 | 15.9608 / 22 |

Page-size 1/20/100 không thay query count theo target; full-population validation vẫn chạy. Size-20 payload khoảng 925–3,980 bytes. Logical Handler_read_next ở sample size-20 đầu của 7 NORMAL tăng 52→483→1,111 khi population tăng; SQL round trips cố định không có nghĩa database reads/CPU cố định. JSON giữ Handler_read_key/next/rnd… đầy đủ, EF execute durations/fingerprints và allocations (có overhead probes/instrumentation).

Cùng snapshot, 514 players/7 NORMAL: reference loader median 15.8541 ms/24 queries, batch median 13.8193 ms/12 queries. Đây là Capture-only trong RR đã mở, khác service latency phía trên. Projection/fingerprint không đổi. Full optimization trước→sau còn loại việc candidate đọc lại graph; reference loader chỉ dùng so riêng cách materialize, không giả làm toàn bộ runtime baseline cũ.

Controlled finalize 1/7 NORMAL: 14 players 118.4137/87.6815 ms (~118/160 snapshots/s); 214 players 185.6399/196.1641 ms (~1,153/1,091/s); 514 players 468.2636/493.3013 ms (~1,098/1,042/s). Bao gồm journal và helper scope/clock reads; empty/pending bị chặn, không snapshot/audit/reset, throughput 0. Concurrent preview ở cả 12 targets cùng fingerprint/candidate outcome với fresh preview.

Real loopback HTTP samples nằm trong full-suite artifact `phase13-http-latency.json`, không phải mock: successful preview 10.6608–200.7672 ms, bao gồm first-in-host/JIT/auth/serialization và các terminal retry trạng thái khác; không lấy range đó làm p95/p99 hoặc so ngang population matrix. 401/403/400 samples được giữ status riêng, không gộp làm successful latency.

EXPLAIN batch receipt dùng `uq_match_participants_1`, access range, `Using where; Using index`; bound sequence và point receipt là ref/covering. SQL shape SHA-256 được ghi cùng plan, không ghi values. Trong Phase 12 mixed after window, row_lock_waits 79→79 và row_lock_time 4,202→4,202 ms, current_waits 0 ở hai mốc. Không có deadlock/timeout làm fail các ca đã PASS; chưa có production contention budget và chưa đo physical buffer/page reads. Không coi session handler counters là physical I/O.

## Correctness và regression

Giữ toàn bộ 15 nhóm Phase 11 và case Phase 12. Regression kiểm carry-forward, missing proof/enrollment/sequence, sequence ordering, receipt/counter mismatch, wrong Sport/Season, frozen roster tampering, pending/unbound, empty A/B/C, NORMAL/DRAW/FORFEIT/WALKOVER, negative/overflow/rounding, ties/no top50, stable page fingerprint, concurrent result, revoke/auth, finalize faults/idempotency và CLOSED immutable compatibility. Validators và expected business outcomes không đổi.

Lượt development đầu dừng ở build của verifier do thiếu namespace import trong HTTP timing helper; đã sửa, không xóa/skip test và các fixtures trước đó cleanup thành công. Giữ `verification.log` để không che lỗi. Lượt focused đầu cũng phát hiện registry chưa có key matches khi chạy empty workload trước mọi tournament; đổi sang empty collection, giữ empty test và recovery scope. Lượt fail đó cleanup/hash comparison thành công (`final-matrix.log`), sau đó chạy lại.

Final full wrapper **exit 0**: official restore, Release 0 warnings/errors, backend **231 pass/1 skip** hiện hữu, Phase 11/12/13 **17 nhóm PASS** (397 assertions ghi trong full log), Phase 8→2 regression và Phase 9/10.2 backend reads PASS, EF no pending changes, schema/triggers và diff check PASS. Sau wrapper, chỉ thêm metrics và sửa empty-registry lookup trong verifier, không thay runtime; focused matrix cuối **171 assertions PASS**, final build 0 warnings/errors. Không xóa/skip test cũ. Frontend/API contract không đổi nên không chạy lại frontend/browser theo phạm vi được yêu cầu.

Artifacts:

- `.local-database/rank-seasons-phase13/final-verification.log`, `final-build.log`, `matrix-complete.log` (exit 0), baseline `before.log`; development failures được giữ riêng.
- Full `.local-database/rank-seasons-phase11/20261117-142521_b8650a64358d4b438c7fa5d928fec750/`: mixed before/after comparator, HTTP timing, full case results, reference matrix và cleanup. Transcript `validation-20261117-212517-265.log`; regression artifacts Phase 2–8 được ghi tại dòng Evidence trong log.
- Matrix cuối `.local-database/rank-seasons-phase11/20261117-143929_56122efbfbcc413c8b54f6f381c88351/`: `phase13-population.json`, 12 EXPLAIN files, `case-results.json`, `cleanup-comparison.json`, journals, before/after, pre/post diagnostics. `Results=108`, `SameSnapshotComparisons=72`, `Concurrent=48`, `Finalizations=12`; failures=[].

## Safety và rollout

Chỉ localhost:3306/sporthub; registry/recovery Phase 11 exact IDs, FK/dependency ownership guard, audit trước parents, before/after content + canonical schema. Không DROP/TRUNCATE, replay migrations, quyền/user/Elo ngoài fixture, legacy apply hoặc clone mới/clone Phase 7. Production finalize và scheduler vẫn tắt.

Matrix cuối prefix `rs_p11_e949d1a813664238af7fdfa5743aac4b`: cleanup 2,968 users, 36 Sports/36 Seasons, 8,036 ranks, 1,484 snapshots theo exact IDs; fixtures Cleaned=true và cleanup Verified=true. Source sau cleanup giữ 17 migrations/34 tables, toàn bộ 33 business tables 0 rows; diagnostics NOT_ESTABLISHED_NO_DATA, không đổi thành CLEAN. Không reset AUTO_INCREMENT. Git HEAD giữ baseline, không commit/push/merge.

[Performance/rollout checklist](../operations/rank-seasons-performance-and-rollout-readiness.md) ghi BLOCKED/NOT_EXECUTED cho actual deployment/legacy, DB principal DELETE privileges, backup/restore được duyệt, staging, SLO/budgets, monitoring, permission/audit retention và DI promotion. Local fixture pass không phải production approval.
