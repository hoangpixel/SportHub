# Rank Seasons Phase 6 — Legacy reconciliation, empty Season safety & rollout readiness

Kiểm chứng ngày **2026-11-16**, Asia/Bangkok, trên **localhost:3306/sporthub**, MySQL **8.0.46**.

```text
PHASE6_CODE_COMPLETE: YES
MYSQL_TESTED: YES
LEGACY_DIAGNOSTICS_VERIFIED: YES
EMPTY_SEASON_POLICY_APPROVED: NO
BACKUP_RESTORE_REHEARSAL_VERIFIED: NO
READINESS_ASSESSMENT_COMPLETE: YES
FIXTURES_CLEANED: YES
PRODUCTION_FINALIZE_ENABLED: NO
```

`LEGACY_DIAGNOSTICS_VERIFIED` xác nhận logic bằng **fixtures legacy sở hữu riêng**, không phải rehearsal dữ liệu legacy thật. Readiness assessment hoàn tất cho dữ liệu local đã quan sát; kết quả là **NOT_ESTABLISHED_NO_DATA** sau cleanup. Hai trạng thái này không chứng nhận một deployment khác đã sẵn sàng. Runtime vẫn dùng **UnavailableSeasonMatchCompletionGate**.

## 1. Baseline và phạm vi thực hiện

Nhánh **feat/rank-seasons**, baseline commit **65248b8412e89ed7dee2fb4dd3536cd108b9a4b5**; working tree ban đầu sạch. Đã đọc reports Phase 1–5, entities/enrollment, candidate gate/finalize engine, Match integration, Sport barrier, V003–V005, 14 migrations và fixture/recovery projects hiện có.

Phase 6 thêm diagnostics/dry-run/readiness, source-only backup verification, fixtures và runbook. Không thêm migration/audit table; audit ownership nằm ở artifact theo run ID với hashes, không tạo quyền sửa immutable history. **14 EF migrations giữ nguyên**, không sửa V003/V004/V005, secrets/appsettings hoặc package versions; không commit/push/merge/rebase/reset. Không gán legacy Match vào Season, dựng receipt, đoán Elo, reset legacy counters, sửa enrollment frozen hoặc đổi legacy ACTIVE/CLOSING thiếu proof sang CLOSED.

Không thêm finalize API, scheduler, config bypass hoặc frontend. TeamEloPolicyV1 và result semantics giữ nguyên. Một bổ sung fail-closed ở historical roster validation từ chối freeze time nằm sau thời điểm ghi WALKOVER.

## 2. Inventory và schema thực tế

Preflight và kiểm tra cuối xác nhận **23 EF business + 7 supplemental = 30 business tables**, cộng EF history là **31 tables**. Trước/sau fixtures, **mọi business table đều 0 rows**, history đúng **14 migrations**. Không có legacy data thật để rehearsal.

Schema preflight xác minh columns, keys/composite FKs, unique/check constraints, activation/enrollment immutability, V003 provenance, V004 roster/result audit và V005 result sequence triggers. Phase 6 chỉ gọi nhánh verify schema, không gọi apply. Fingerprint metadata trước/sau không đổi:

```text
BCDB3961D30FEC3EB16A82F905905F4B7C3B27B074A64DD445D95739893E3C2A
```

Fingerprint gồm migration IDs/version, columns/defaults, indexes, FK identities/rules, checks và trigger bodies. Không gồm AUTO_INCREMENT: cấp fixture IDs làm bộ đếm tăng bình thường, không reset lại. EF báo **không pending model changes**.

Schema hợp lệ không đủ để phân loại dữ liệu CLEAN. Diagnostics khi không có evidence trả `NOT_ESTABLISHED_NO_DATA`, không xác nhận fresh/legacy cho môi trường khác.

## 3. Diagnostics/readiness component

`RankSeasonDiagnosticsService.InspectAsync` trả chi tiết theo Sport → Season → UserSportRank và Match, cùng current ranks ngoài ACTIVE/CLOSING. Có thể chọn exact Sport IDs tại component; CLI mặc định scan toàn database. Report ghi scope để subset không bị dùng làm chứng nhận toàn cục.

`ReadOnlyInspectionTransaction` thiết lập **server-enforced READ ONLY + REPEATABLE READ**, không dùng write barrier, không nhận dirty context/transaction có sẵn. Data reads dùng AsNoTracking và SELECT, không `FOR UPDATE`/`FOR SHARE`. Dispose rollback và phục hồi đặc tính read/write/isolation của session trước khi tái sử dụng. Kiểm thử MySQL xác nhận UPDATE bị từ chối **error 1792**, rồi writable transaction của cùng connection hoạt động lại và rollback bình thường.

Roster reader có tùy chọn không khóa dành cho inspection; runtime callers mặc định vẫn giữ khóa eligibility. Diagnostics tái dùng result/policy verifier và pure `RankReceiptEvidence` dùng chung với candidate gate. Không có SaveChanges/apply/backfill trong inspector.

Các mã phân loại đã triển khai:

| Mã | Ý nghĩa |
| --- | --- |
| CLEAN | Evidence được quan sát đầy đủ, nhất quán |
| LEGACY_BASELINE_OBSERVED | Carry-forward baseline hợp lệ tại activation; informational, không block |
| MISSING_ACTIVATION_PROOF | Thiếu marker hoàn thành activation |
| MISSING_ENROLLMENT | Thiếu enrollment hoặc rank/enrollment sets khác nhau |
| MISSING_SEASON_PROVENANCE | Thiếu/sai binding, start time/version; không tự suy diễn từ thời gian |
| MISSING_RESULT_SEQUENCE | Completed sequence thiếu, không liên tục hoặc không khớp allocator |
| RECEIPT_CHAIN_MISMATCH | Baseline/receipts/rating/tier không nối được |
| COUNTER_BASELINE_MISMATCH | Counter contract hoặc live−baseline không khớp rated receipts |
| WRONG_SPORT_OR_ROSTER | Sai Sport/identity hoặc roster/freeze/count/hash không hợp lệ |
| EMPTY_SEASON | A/B/C cần policy riêng |
| UNKNOWN_OR_UNVERIFIABLE | Không đủ audit/policy/evidence hoặc metadata mâu thuẫn |
| PENDING_MATCH | Ranked activity chưa hoàn tất, không phải empty |
| NOT_YET_ACTIVATED | UPCOMING chưa establish baseline |
| SNAPSHOT_MISMATCH | CLOSED snapshot/order/time/reset không khớp contract |

Từng Match có classification; `SCHEDULED` còn Season/start/result metadata bị hold, không báo CLEAN. Score mặc định 0–0 của schema không tự là activity. Pending ranked Match bình thường chưa có ResultSequence không bị gọi là completed result thiếu sequence. Wrong-Sport binding được tính vào cả Sport chứa Tournament và Sport của Season bị tham chiếu.

Rank đang ACTIVE/CLOSING được đối chiếu InitialRating → receipts theo ResultSequence → live rating; counters riêng mùa là live−baseline. CLOSED dùng immutable snapshot dựng giá trị lịch sử và cộng baseline vào counters; không so FinalRating với live rating đã reset. Current rank ngoài active Season đối chiếu latest closed reset/cumulative counters, hoặc UNKNOWN nếu không có provenance để giải thích.

Readiness theo từng Sport là `EVIDENCE_CONSISTENT`, `BLOCKED_LEGACY_OR_INCONSISTENT`, `BLOCKED_PENDING_MATCH`, `BLOCKED_EMPTY_SEASON_POLICY`, `NOT_YET_READY` hoặc `NOT_ESTABLISHED_NO_DATA`. Installation profile tách no-data, legacy/unverifiable và fresh/explained carry-forward. Global aggregate giữ toàn bộ chi tiết; không dùng một flag thay thế evidence theo Season.

## 4. Dry-run và audit

Mỗi lượt lưu `diagnostics.json`, `readiness.md`, `dry-run.json`, `approval-required.json`, `audit-manifest.json` và `results.json` vào `.local-database/rank-seasons-phase6/<UTC>_<guid>/` đang được gitignore.

`ReconciliationDryRun` tạo đề xuất theo exact IDs/code, yêu cầu original evidence và review riêng; **READ_ONLY_DRY_RUN / PROPOSED_NOT_APPROVED / DatabaseMutationAuthorized=false**. Không sinh SQL sửa dữ liệu. Evidence fingerprint bỏ capture timestamp, plan fingerprint liên kết với đề xuất, manifest giữ SHA256 artifact. Test hai lần trên cùng snapshot chứng minh fingerprint/plan ổn định.

Approval artifact là template chưa duyệt, clone/policy/reviewer NULL và ApplyEnabled=false. Không có consumer dùng template này mở runtime. Audit hashes không được tuyên bố là digital signature/approval.

JSON chỉ giữ IDs và dữ liệu xếp hạng cần thiết; không xuất tên/email/password hash/connection string/admin reason. Test kiểm tra các trường PII/credential đặc trưng không xuất hiện. Full backup là artifact riêng có phạm vi truy cập hạn chế; không commit dump.

[Reconciliation runbook](../operations/rank-seasons-reconciliation-runbook.md) mô tả đủ 9 bước: inventory → classification → proposal → dry-run → review/approval → authorized clone rehearsal → separately authorized controlled apply → verification → audit trail. Phase 6 tự thực hiện đọc/phân tích và kiểm thử trên fixtures sở hữu; apply là công việc cần phê duyệt riêng.

## 5. Empty Season safety

| Case | Kiểm chứng | Runtime |
| --- | --- | --- |
| A: có enrollment, không started ranked Match | EMPTY, candidate không đủ evidence | Không tự close/reset |
| B: không enrollment, không ranked Match | EMPTY, activation marker có thể tồn tại dù zero ranks | Không tự close/reset |
| C: chỉ WALKOVER trước start | EMPTY, zero bound Match; temporal observation không tạo Season binding | Không tự close/reset |
| D: ranked pending, kể cả legacy unbound pending | Không EMPTY; PENDING_MATCH | Chặn finalize |
| E: FORFEIT-only sau start | Đúng binding/sequence và audited before=after, delta=0 receipts; counters không tăng | Có evidence cho candidate, vẫn không mở production |

Pure classifier phân biệt shape với evidence validity: chỉ gọi E không có nghĩa receipts đã hợp lệ; toàn bộ validator/gate vẫn phải pass.

Runbook so sánh hai phương án A/B/C:

- **Void/cancel without reset:** giữ Elo/counters, cần lifecycle cancellation/audit contract riêng; chưa có trạng thái void hay đường thao tác runtime.
- **Close theo published 50% reset:** snapshot thành tích riêng mùa bằng 0, next rating=floor(final/2), giữ cumulative counters; cần quyết định chính sách áp dụng cả mùa không hoạt động và bằng chứng công bố/tác động.

Không chọn thay người dùng. **EMPTY_SEASON_POLICY_APPROVED=NO**. Cả pure report và dry-run đều ghi không có default decision; candidate zero-bound guard và runtime unavailable giữ nguyên.

## 6. Candidate gate và enrollment-aware finalize assessment

| Điều kiện | Evidence/đánh giá |
| --- | --- |
| Đúng Sport/Season | Composite enrollment identity; Match binding, start version và interval; wrong-Sport fixture bị phát hiện |
| Activation proof/enrollment đầy đủ | Missing proof/enrollment bị hold; valid carry-forward 600 điểm/counters 30 được chấp nhận như baseline quan sát |
| Elo chain theo sequence | Completed sequence 1..N khớp allocator; pure shared validator nối initial→receipts→current, counter diffs bằng WIN/LOSS/DRAW receipts |
| Frozen roster/Team Elo V1 | Approved hash/count/freeze time, selected users và policy ID/recomputed deltas; tampered owned roster bị phát hiện |
| WALKOVER/FORFEIT/DRAW | WALKOVER unstarted/no Season/no rating; FORFEIT started/bound/no-rating receipts; DRAW vẫn DRAW Elo, tie-break winner cho mọi Single Elimination kể cả final qua Phase 4 regression |
| Không pending | Bound pending và unbound legacy activity hold; không dùng pending như empty policy |
| Sport barrier | Activation, rank creation/manual changes, Season transition, Match Start/Result, Tournament registration/bracket/scheduling và finalize paths đã review; Phase 5 races và Phase 4 transaction tests pass |
| Idempotency/atomicity | Finalize retry không lặp reset; actual result/CLOSING races serialize; lỗi sau snapshot rollback snapshot/reset/CLOSED và retry thành công |
| Read-only assessment | Snapshot không đợi Sport writer đang giữ lock, không đọc uncommitted rating; không dùng báo cáo cũ để thực thi finalize |

`MatchEvidenceCompletionGate` vẫn chỉ là candidate, cần transaction + Sport/Season barriers của finalize engine. Diagnostics có thể giữ chặt hơn với partial metadata không thuộc completed flow; không dùng một finding CLEAN để bỏ qua gate. `ValidSeason(includeClosed:true)` chỉ phục vụ historical inspection; default runtime vẫn ACTIVE/CLOSING.

Không tuyên bố bảo vệ trước DBA có quyền sửa trigger/DELETE hay writer bên ngoài source đã review. Deployment-specific writers/permissions, legacy evidence, empty policy và authorized real clone rehearsal còn phải review trước production. **Runtime DI không đổi: UnavailableSeasonMatchCompletionGate.**

## 7. MySQL fixtures Phase 6

Lượt cuối **16/16 nhóm PASS, 56 explicit assertions**, 0 failures. Assertions nội bộ của Phase 5 suite được gọi lại ở nhóm M không cộng vào con số 56.

| Nhóm | Nội dung | Assertions |
| --- | --- | ---: |
| A | Fresh CLOSING sạch; fixture candidate finalize; CLOSED đọc snapshot lịch sử | 5 |
| B | Valid legacy carry-forward informational, candidate đủ evidence | 3 |
| C | ACTIVE legacy thiếu activation proof | 1 |
| D | Thiếu enrollment | 3 |
| E | Unbound legacy Match; pending không empty; SCHEDULED có binding dở dang không CLEAN | 3 |
| F | Completed legacy Match thiếu sequence | 1 |
| G | Receipt/live Elo chain đứt | 3 |
| H | Counter baseline mismatch | 3 |
| I | Wrong Sport và frozen roster bị thay đổi | 4 |
| J | Empty A/B/C đều hold, WALKOVER không bị gán provenance | 5 |
| K | FORFEIT-only hợp lệ không empty | 3 |
| L | Pending không empty và không bị báo missing completed sequence | 2 |
| M | Retry/result/CLOSING/finalize races, rollback; reader dưới writer giữ lock | 6 |
| N | SELECT-only/nonlocking trace, ổn định fingerprint/schema, error 1792 và session được phục hồi | 7 |
| O | Dry-run deterministic/no mutation và không xuất PII không cần thiết | 3 |
| P | No-data/subset scope, operational approvals và runtime vẫn unavailable | 4 |

Prefix cuối: **rs_p6_4949670b97a64d5f9f4daffb50092cc0**. Registry gồm 285 Users, 49 Sports, 48 Seasons, 566 ranks và 42 committed snapshots; IDs có thể gồm cấp rồi rollback ở fault tests. Fixtures lỗi được tạo riêng hoặc sửa/xóa đúng rows fixture sở hữu; không disable triggers, không sửa existing legacy rows và không dựng receipt lịch sử để làm diagnostic pass.

Evidence chính:

```text
.local-database/rank-seasons-phase6/validation-20261116-115855-133.log
.local-database/rank-seasons-phase6/20261116-045904_a6a7d11c25d14bae846561521c8a2023/results.json
```

Thư mục đó giữ `clean-example`, `carry-example`, `empty-examples`, `dry-run-example` và `fixture-inventory` JSON/Markdown/plan/manifest trước cleanup để review cả dữ liệu sạch lẫn invalid cases sau khi fixtures đã xóa.

## 8. Build, unit, regression và cleanup

Command đầy đủ đã chạy thành công:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase6.ps1 -Verify
```

- Official solution restore thành công; Release build **0 warnings / 0 errors**.
- Backend xUnit **172 passed / 1 skipped / 0 failed**, tăng 12 cases từ Phase 5. Skip giữ nguyên external-DB Module2MySqlTests; không xóa/skip test cũ để làm pass.
- Phase 6 MySQL **16/16**; Phase 5 **17/17**; Phase 4 **7/7**; Phase 3 **7/7**; Phase 2 **7/7**. Regression gồm engine-only fixture gate và Auth/User/Sport/Team/Invitations/Venue/Support smoke hiện có; không coi fixture-only gate Phase 2 là production policy.
- EF pending model check không có thay đổi; schema/trigger/FK/index/check fingerprint không đổi.
- Exact-ID cleanup pass; tất cả 30 business tables về 0 rows, history giữ 14. Không DROP/TRUNCATE/reset AUTO_INCREMENT.

Regression artifacts của full run:

```text
Phase 5: .local-database/rank-seasons-phase5/20261116-045948_5d9141835d9d4610956d08e5f106039b/results.json
Phase 4: .local-database/rank-seasons-phase4/20261116-050030_85d78d69ec444b26b9045a2bdf41b627/results.json
Phase 3: .local-database/rank-seasons-phase3/20261116-050121_f0260b2d3262492eb78b205893e7190e/results.json
Phase 2: .local-database/rank-seasons-phase2/20261116-050135_432157f4426845709cf42825b66954d7/results.json
```

Registry guards được mở rộng nhận `rs_p6_` và workspace Phase 6; vẫn kiểm tra exact parent identity, owned Sport/actor/prefix khi recover commit response, incoming FKs kể cả composite và đúng cleanup order. Unknown dependency abort. Recovery idempotent được thực hiện lại trên exact registry cuối; xem evidence recovery bên dưới. Đây không phải mô phỏng mất máy/commit response ở mọi thời điểm.

```text
Recovery log: .local-database/rank-seasons-phase6/validation-20261116-120242-050.log
Recovery result: .local-database/rank-seasons-phase6/20261116-050251_1ccead8cb5944602af459fee0f8ca0ce/results.json
Failures: 0; FixturesCleaned: true; nonzero business tables: 0; EF history: 14
```

`git diff --check` sạch. Các mode inspect/backup/recovery báo `MYSQL_TESTED=NO` trong artifact của chính lượt đó vì không chạy test suite; kết quả MySQL 16/16 nằm trong full verification artifact riêng nêu trên.

## 9. Source backup và giới hạn restore rehearsal

Đã chạy thành công mode **-BackupSource** sau khi full regression/cleanup kết thúc. `mysqldump` chỉ đọc nguồn, dump structure/checksum verified; row counts/migrations/schema trước và sau không đổi.

```text
Backup log: .local-database/rank-seasons-phase6/validation-20261116-120215-416.log
Manifest: .local-database/rank-seasons-phase6/20261116-050220_243c0d6ed2314c89a107c7a6a9cb03f0/source-backup/backup-manifest.json
Dump bytes: 66707
Dump SHA256: 4EFDBB013D2318A3DD6A77C4CB9314ECED85A63F77C58BECAC782253ECBCA171
DataScope: EMPTY_LOCAL_DEVELOPMENT_DATABASE
CloneName: NULL
CloneAuthorized: false
RestoreExecuted: false
```

**Clone restore NOT EXECUTED**: chưa có tên clone/quyền/phạm vi thao tác được người dùng cho phép rõ ràng. Không tạo/xóa/restore database clone, không restore đè sporthub. Source-only checksum/structural pass không được nâng thành backup/restore rehearsal pass; **BACKUP_RESTORE_REHEARSAL_VERIFIED=NO**.

Runbook hướng dẫn đợt được duyệt riêng: xác minh exact source/clone/account/grants, checksum/inspect dump và source-qualified statements/DEFINER/events, restore isolated clone, so counts/cut-off/migrations/triggers/FKs/indexes/checks, chạy read-only diagnostics/dry-run trên clone qua target adapter được review, kiểm tra nguồn và giữ commands/evidence. CLI hiện intentionally source-only; không lách target guard hoặc sửa secrets để chạy clone.

## 10. Deliverables và công việc còn phụ thuộc quyết định

- [Runbook reconciliation](../operations/rank-seasons-reconciliation-runbook.md): classification/action matrix, 9 bước audit, empty alternatives, backup/clone procedure, readiness và recovery.
- [Verification script](../../scripts/verify-rank-seasons-phase6.ps1): mặc định read-only; explicit Verify/InspectOnly/DryRun/BackupSource/RecoverRegistryFile; không apply/migrate/clone mode.
- Backend: read-only transaction, diagnostics DTOs/service, pure receipt validator, empty classifier, dry-run và Markdown renderer; candidate gate dùng chung rank evidence; runtime gate giữ nguyên.
- Verification project Phase 6, source backup/schema/artifact evidence, 12 unit cases mới và fixture registry compatibility.

Code/verification của Phase 6 hoàn tất trong phạm vi được phép. Production promotion còn thiếu quyết định empty policy, authorized real clone restore/reconciliation rehearsal và deployment-specific writer/permissions/data review. Không có quyết định tự động hoặc thao tác apply nào được kích hoạt từ báo cáo này.
