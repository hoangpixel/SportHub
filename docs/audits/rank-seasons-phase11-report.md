# Rank Seasons Phase 11 — Controlled finalization, audit và readiness

Kiểm chứng **17/11/2026, Asia/Bangkok**, nhánh `feat/rank-seasons`. Baseline HEAD **467ef00d0cf37cf5fe03c8a8d63d56b5c886203c**, working tree sạch khi bắt đầu. Phase 10.2/10.3 đã nằm trong baseline; không triển khai lại hoặc ghi đè thay đổi đó. Không commit/push/merge/reset Git.

```text
PHASE11_CODE_COMPLETE=YES
MYSQL_TESTED=YES
PREVIEW_READ_ONLY_VERIFIED=YES
CANDIDATE_GATE_VERIFIED=YES
CONTROLLED_FINALIZE_VERIFIED=YES
FINALIZATION_AUDIT_VERIFIED=YES
ELO_RESET_VERIFIED=YES
COUNTERS_PRESERVED=YES
FINALIZE_IDEMPOTENCY_VERIFIED=YES
FINALIZE_AUTHORIZATION_VERIFIED=YES
FIXTURES_CLEANED=YES
REAL_LEGACY_REHEARSAL_VERIFIED=NO
PRODUCTION_FINALIZE_ENABLED=NO
SCHEDULER_ENABLED_BY_DEFAULT=NO
PRODUCTION_PERFORMANCE_PASS=NO
CLONE_ACCESSED=NO
```

## 1. Source, baseline và gap analysis

Đã đối chiếu báo cáo Phase 1–10.3 với engine/plan/gates, enrollment/baseline, Match result/roster/Team Elo V1, diagnostics, lifecycle/VOID, permission/controller/DI, EF model, schema và verifier hiện hữu. `RankSeasonFinalizeService` đã có transaction, Sport → Season → ranks locks, snapshot-before-reset, reset 50% và counter preservation qua enrollment overload. `MatchEvidenceCompletionGate` đã kiểm activation, contiguous sequence, immutable receipts, frozen roster/policy và rank/baseline chain. Tái sử dụng các phần này, không có engine hoặc Elo calculator thứ hai.

Khoảng thiếu: preview read-only, command có intent/version/evidence, permission finalize riêng và durable finalization decision/hash. Lifecycle audit chỉ ghi đến CLOSING; VOID audit phục vụ empty policy, không thể thay cho finalize audit. Vì vậy thêm một bảng audit riêng; không thêm audit giả cho CLOSED legacy.

Preflight source ngày này xác nhận **localhost:3306/sporthub**, MySQL **8.0.46**, **16 migrations, 33 tables**, 32 business tables đều 0 rows. V003/V004/V005, activation/enrollment/snapshot/VOID/lifecycle guards còn nguyên. Preflight artifact: `.local-database/rank-seasons-phase11/preflight.log`, baseline Git tại `baseline-head.txt`, `baseline-status.txt` cùng thư mục. Không truy cập clone Phase 7, không dùng bằng chứng clone cũ để chứng nhận deployment hiện tại.

Không đổi frontend, Team Elo V1, threshold/enum/tier order, cumulative counters, immutable ranking/read APIs, scheduler config, secrets hoặc package versions. Frontend test/build/browser không cần chạy lại vì không có frontend diff; backend regression bao phủ read contracts Phase 9/10.2. Không chạy legacy ModuleTests runner tạo/xóa database khác hoặc test external-DB được opt-in bằng `SPORTHUB_TEST_MYSQL`.

## 2. Preview và fingerprint

GET `/api/rank-seasons/{id}/finalize-preview?page=1&size=20` cần `MANAGE_RANK_SEASONS` cùng current active DB actor/grant. `SeasonFinalizationInspector` chạy trong **server-enforced REPEATABLE READ READ ONLY** transaction; toàn bộ reads có chung snapshot. Không SaveChanges, snapshot INSERT, reset, version increment, state change hoặc approval.

Response gồm ID/name/Sport/status/version, player/completed/pending counts, candidate blockers, snapshot count/tổng Elo trước-sau, season-only per-player projections, policy/fingerprint/capture UTC, total/page/size/items. Không username/email/password/token/raw receipts. Page size 1..100; full evidence/full population được đánh giá trước khi cắt trang, không chỉ top 50. Notice đúng yêu cầu: “Đây là bản xem trước. Điều kiện chốt mùa sẽ được kiểm tra lại khi thực hiện.” `ProductionFinalizeEnabled=false` và operational prerequisites hiện rõ, kể cả candidate đã pass.

Evidence hash SHA-256 bao gồm current Season state/version/period/proof/sequence, toàn bộ ranks/counters/UpdatedAt, enrollment identity/baseline/source/time, Match records/receipts và frozen-roster facts theo thứ tự ổn định. Không đưa capture time/page vào hash; hai page/capture không có write trả cùng fingerprint. Projection dùng `SeasonFinalizationPlan.Create` hiện hành; không gọi ApplyResets trong preview.

Blockers gồm NOT_CLOSING, END_NOT_REACHED, MISSING_ACTIVATION_PROOF, PENDING_MATCH, EMPTY_SEASON_REQUIRES_VOID, ENROLLMENT_UNVERIFIED, CANDIDATE_EVIDENCE_REJECTED, SNAPSHOT_PLAN_INVALID. Candidate rejection chi tiết được điều tra bằng diagnostics Phase 6 hiện hữu, không expose receipt/PII qua preview. Preview không approval và không bỏ qua lần kiểm tra lại trong write transaction.

## 3. Command, authorization và production boundary

POST `/api/rank-seasons/{id}/finalize` chỉ nhận `expectedVersion`, `expectedEvidenceFingerprint` (64 hex) và `confirmation="FINALIZE_SEASON_V1"`. Actor lấy từ JWT đã validate, time từ TimeProvider; rating/snapshot/actor/approval client không được sử dụng.

Quyền riêng `FINALIZE_RANK_SEASONS` trong catalog; strict authenticated permission policy, không fallback ADMIN/OWNER. Program generic fallback loop và PermissionSeeder auto-grant ADMIN loại trừ cả hai quyền Season. Không grant user thật. CurrentAccountJwtEvents thay claims quyền cũ bằng current DB, engine kiểm lại current active/grant và dùng FOR SHARE trên account/grants trước mutation, giữ đến COMMIT. MANAGE chỉ đủ preview, không đủ reset.

401 cho missing/invalid/expired JWT hoặc inactive account; 403 thiếu/thu hồi permission; 400 invalid body/page; 404 unknown Season; 409 stale version/fingerprint hoặc blocked/inconsistent state ở controlled host. Không tự cập nhật expectedVersion/fingerprint rồi retry mutation.

**Production DI vẫn `UnavailableSeasonMatchCompletionGate`**. Actor hợp lệ có grant vẫn nhận 503 với `PRODUCTION_FINALIZE_UNAVAILABLE`, không reset/snapshot/audit. Không có boolean/config/header/query bypass. Test host cố đặt EnableFinalize/config/header/query vẫn bị từ chối. Concrete candidate chỉ đăng ký để preview/diagnostics; successful command dùng `OwnedCandidateGate` nằm riêng trong verifier assembly, kiểm exact registry `rs_p11_`, Season/Sport rồi delegate **candidate thật**, không gate trả true giả.

## 4. Transaction, snapshots và reset

Controlled command tái sử dụng cùng engine: Sport → Season lock, current version, capture evidence/candidate lại trong READ COMMITTED transaction, fingerprint check, ranks lock theo UserId, final authorization lock, immutable snapshot INSERT, Elo reset + CLOSED, audit INSERT, COMMIT. Những thay đổi ở giữa đều uncommitted. API/service không có mutation path bỏ qua gate. Legacy id-only adapter được giữ để chạy tests các phase cũ; production vẫn blocked, controlled API mới luôn đòi audit.

Sorting toàn bộ population Rating DESC/UserId ASC; snapshot giữ final rating/tier/position và **season-only** counters. Reset dùng calculator hiện hành `floor(rating * 0.50m)`, tính tier từ calculator cũ, giữ cumulative counters. Bắt buộc example thực thi qua Match service thật với Team Elo V1: team averages 600 và 430 cho winner delta +9. Player baseline 600/30/20/10/0 → match 609/31/21/10/0 → snapshot 609, 1 trận/1 thắng → live 304/31/21/10/0. Không seed receipt hoặc tự sửa delta để đạt ví dụ.

FORFEIT bắt đầu hợp lệ có receipt và sequence nhưng giữ policy **không đổi Elo/counters**; vẫn đủ evidence để finalize. WALKOVER chưa start không có season-bound ranked activity, không giúp empty season pass gate. DRAW giữ DRAW/counters/Team Elo V1; tie-break chỉ bracket, kể cả chung kết Single Elimination. Empty no-enrollment, enrolled zero-activity, carry-forward zero-activity và WALKOVER-only đều bị chặn, yêu cầu VOID theo policy đã có.

## 5. Durable audit và migration

Thêm `RankSeasonFinalizationAudit`: unique SeasonId; Sport/actor, previous/new version, policy `RANK_SEASON_FINALIZATION_V1`, outcome FINALIZED, evidence hash, snapshot hash, snapshot count, FinalizedAt UTC datetime(6). Snapshot hash gồm toàn bộ immutable values/position/time, bỏ surrogate ID. Audit cùng COMMIT với snapshots/reset/CLOSED; không INSERT khi rollback.

EF chặn UPDATE/DELETE audit; DB trigger chặn UPDATE và INSERT không khớp CLOSED/version/time/count/reset/counter-baseline. Composite Season/Sport FK và actor FK RESTRICT; CHECK policy/outcome/version/count/hashes; unique SeasonId. DB DELETE theo contract các audit cũ vẫn do privilege boundary: **production principal phải bị deny DELETE trên immutable tables**. Local verifier dùng principal có quyền quản trị để cleanup đúng exact IDs; Phase 11 không sửa quyền DB thật và không tuyên bố privilege rollout đã được chứng nhận.

Migration mới duy nhất **20261117102249_AddRankSeasonFinalizationAudit**; tổng thực tế **17 EF migrations, 34 tables (33 business tables)**. Không sửa migration cũ hoặc supplemental SQL. Up additive CREATE audit/index/FK/CHECK/triggers; không DML business/backfill/reset. Down ném NotSupportedException để tránh xóa durable decisions; chỉ reviewed forward recovery. MySQL DDL implicit commit được ghi rõ trong runbook.

Trong quá trình review trước apply đã phát hiện draft migration thiếu explicit model configuration; sửa đăng ký config và tái sinh **migration chưa áp dụng**, rồi review SQL có đầy đủ FK/CHECK. Không remove/replay migration đã áp dụng. Generated SQL review: `.local-database/rank-seasons-phase11/phase11-review.sql`.

Áp dụng sau guarded preflight/quiescence check và backup kiểm structure/SHA/source unchanged. Evidence `.local-database/rank-seasons-phase11/20261117-103838_876f3f4983d940ffbf6b6362c8b6be3e/`: SQL review, before/after, migration-result, backup manifest. Dump **81,271 bytes**, SHA-256 `7BD07C1F624056A148BB032455A0DA2410CBC1264AD8BD8E757FA877ABC57CFB`. Existing business content hashes không đổi, audit table mới 0 rows sau DDL. **Không restore/rehearse clone**; backup structural verification không được ghi thành restore verification.

## 6. Idempotency, concurrency và fault injection

CLOSED controlled retry kiểm current grant, audit policy/outcome/version/time, snapshot count và hash, original expected version/evidence trước trả decision gốc. Không so live Elo với snapshot mùa cũ, vì mùa sau có thể đã chơi. Hai Admin finalize dùng nhiều DbContexts/transactions thật: một Finalized, một AlreadyFinalized, cùng audit ID/time, không double-reset/duplicate. Xóa một snapshot owned để mô phỏng privileged corruption khiến retry trả AuditConflict, không “sửa” history.

Real MySQL race coverage: pending result settle trong CLOSING, finalize vs result/start/VOID/lifecycle/NEW_RANK, concurrent permission revocation theo cả hai thứ tự, khác Sport độc lập khi một Sport đang bị giữ FOR UPDATE. Không dùng in-memory semaphore chống duplicate. Có task completion source trong fault harness để định vị race; quyền serialization vẫn do DB locks.

Fault sau snapshot INSERT, sau Elo update/CLOSED, trước audit INSERT và trước COMMIT: so state trước/sau, rollback snapshot/audit/rating/status/version hoàn toàn, tracker clear; retry thành công. Fault từ interceptor sau COMMIT mô phỏng mất response: state đã durable, retry trả decision gốc không reset lại. Không retry engine mutation tự động.

Mùa sau activation lấy post-reset Elo/cumulative baseline (304/31/21/10); một Match thật trong mùa sau đổi live Elo, retry mùa trước vẫn trả audit cũ và không thay live state.

## 7. Verification và bằng chứng

Đã có các lượt MySQL thử nghiệm được giữ log; lượt đầu phát hiện lỗi **verifier**: tên bảng receipt không tồn tại, WALKOVER body sai, kỳ vọng FORFEIT counters sai và catch-message EF guard sai. Sửa test theo source contract, không đổi Team Elo/administrative policy, không bỏ assertion/test cũ. Mọi lượt, kể cả fail, cleanup được exact registry và so content/schema.

`scripts/verify-rank-seasons-phase11.ps1` có default inspect, PrepareSchema (chỉ baseline 16; không replay), Verify, RecoverRegistryFile (chỉ Phase 11 workspace registry). Official restore/Release build, xUnit, Phase 11 real MySQL, Phase 8→2 source-only regressions, EF pending và diff check. Inventory guards cũ được mở rộng đúng migration mới và table tương ứng; giữ FK/CHECK/trigger/provenance assertions. Không chạy Initialize/Migrate/Clone modes của runner cũ.

| Kiểm tra | Kết quả thực thi |
|---|---|
| Official restore / Release solution build | PASS, 0 warnings/errors ở build cuối hiện có |
| Backend xUnit | 231 pass, 1 skip external MySQL test theo guard hiện có |
| Phase 11 MySQL | PASS 15 nhóm, **182 assertions**, gồm actual ACTIVE→CLOSING race, MANAGE-only HTTP và permission revocation theo hai thứ tự |
| Phase 8 + Phase 9/10.2 backend reads | PASS 20 nhóm, 119 assertions |
| Phase 7 source-only | PASS 12 nhóm, 82 assertions; không clone access |
| Phase 6 / 5 / 4 / 3 / 2 | PASS lần lượt **16 / 17 / 7 / 7 / 7** nhóm; fixtures cleaned ở mọi suite |
| EF pending/schema/trigger | PASS no pending model changes; 17 migrations/34 tables và physical audit FK/CHECK/unique/trigger definitions verified |
| `git diff --check` | PASS; Git có advisory LF→CRLF theo cấu hình workspace, không whitespace error |

Evidence full wrapper: `.local-database/rank-seasons-phase11/full-verification.log`, transcript `validation-20261117-174213-715.log` (exit 0). Sau khi wrapper hoàn tất, build lại và chạy Phase 11 lần cuối cho các test bổ sung; không sửa backend runtime sau chuỗi regressions. Final build 0 warnings/errors tại `final-build.log`; final MySQL log `mysql-final.log`, exit 0.

Lượt Phase 11 cuối: `.local-database/rank-seasons-phase11/20261117-104816_55a85bc933ef4cb88a71b955caaa2135/`, có `case-results.json` (182 assertions, failures=[]), `pre-fixture-diagnostics.json`, `fixture-diagnostics.json`, `post-cleanup-diagnostics.json`, `cleanup-comparison.json` (Verified=true), `performance.json`, `parents.json`, `fixtures.json` (Cleaned=true), `before.json`, `after.json`, `run-result.json`. Lượt trước `20261117-104217_832cb8573b2f4edc9102226cd91fa4b0` vẫn được giữ, không ghi đè evidence.

Các artifact regression tương ứng dưới `.local-database/`: Phase 8 `rank-seasons-phase8/20261117-104320_57f0cd368aae446f8c966fbc87c07f39`; Phase 7 `rank-seasons-phase7/20261117-104339_04da589127bb4156b0175c2b558f0115/source-fixtures`; Phase 6 `rank-seasons-phase6/20261117-104435_4ceec61a4a9d46788b90113ed26194d0`; Phase 5 `rank-seasons-phase5/20261117-104513_0ac2731e64c643fe8b10dc15c061127f`; Phase 4 `rank-seasons-phase4/20261117-104546_4c199f9a65ec41389738c1e82355e021`; Phase 3 `rank-seasons-phase3/20261117-104624_071971496a104b009d0e119e949e58a9`; Phase 2 `rank-seasons-phase2/20261117-104637_7665dc84804f4f44a8aa53c190e0dc7f`. Inspect-only runs có 0 cases/MYSQL_TESTED=NO được phân biệt với verify runs, không tính chúng là test pass.

## 8. Performance, cleanup và giới hạn

Đã đo workload 66 players, 1 completed real Match, 4 receipts: preview **10.0679 ms**, controlled finalize **84.7639 ms** ở lượt cuối. Có fixture journal interceptor cùng transaction nên thời gian gồm instrumentation; đây là một sample local, không p95 hoặc capacity proof. Full-population testcase riêng có 76 ranks, tie ordering, Elo âm/int.Min/int.Max, floor rounding và reset tiers. **MEASURED/PARTIAL**, không PRODUCTION_PERFORMANCE_PASS; cần workload nhiều matches/receipts, production cardinality, lock wait/deadlock/timeout budgets trước rollout.

Owned fixtures `rs_p11_` có registry IDs trước COMMIT (kể cả service-generated audits/response loss). Lượt cuối prefix `rs_p11_78ec26d9f0564748b576cc768e31582a`: 513 synthetic users, 68 Sports, 69 Seasons, 1,132 ranks; cleanup quan sát 393 persisted snapshots (registry còn giữ cả allocated/rolled-back IDs để recovery an toàn). Cleanup kiểm users/sports/seasons/permission roles, dependencies/FKs, audit trước parents; không DELETE rộng theo prefix, DROP/TRUNCATE, reset dữ liệu thật hoặc cấp quyền user thật. So trước/sau tất cả table row/content hashes + canonical schema đều khớp; AUTO_INCREMENT allocation không phải business content và không bị reset. Source sau cleanup: 17 migrations, 34 tables, toàn bộ 33 business tables 0 rows; diagnostics **NOT_ESTABLISHED_NO_DATA**, không đổi thành CLEAN.

Runbook: [rank-seasons-finalization-runbook.md](../operations/rank-seasons-finalization-runbook.md). Production còn bị chặn bởi deployment-specific data/legacy review, actual writer/privilege validation, full backup/restore, staging rehearsal, high-risk permission/approval/audit retention, capacity/monitoring và review thay đổi DI riêng. Real legacy rehearsal chưa thực hiện. Local empty/source fixture evidence không chứng nhận deployment khác. **Scheduler Disabled; Production Finalize Unavailable.**
