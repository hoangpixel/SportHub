# Rank Seasons — Reconciliation & rollout runbook

**Cập nhật Phase 7:** người dùng đã phê duyệt `EMPTY_SEASON_VOID_V1 = VOID_WITHOUT_ELO_RESET` và đúng clone `sporthub_rs_phase7_clone`. Quy trình VOID/API/audit và rehearsal hiện hành nằm trong [Phase 7 runbook](rank-seasons-void-and-clone-runbook.md). Các trạng thái “chưa duyệt/chưa cho phép clone” và so sánh phương án ở tài liệu Phase 6 bên dưới là bối cảnh tại thời điểm Phase 6; không thay thế quyết định Phase 7. Reconciliation legacy vẫn chỉ đọc/dry-run và production finalize tiếp tục khóa.

Áp dụng cho Phase 6, ngày 2026-11-16. Runtime tiếp tục dùng `UnavailableSeasonMatchCompletionGate`. Runbook và approval artifact không cấp quyền mở gate, sửa lịch sử hoặc reset điểm.

## 1. Chạy inventory và giữ evidence

Chạy từ repository root. Target hiện được verifier chấp nhận là **localhost/loopback:3306/sporthub**; cấu hình dùng factory hiện có, không truyền password qua command line. Không đổi appsettings để trỏ nhầm sang deployment khác.

```powershell
# Mặc định: kiểm tra schema và inventory/diagnostics read-only.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase6.ps1

# Hai tên mode rõ nghĩa; cùng tạo diagnostics và dry-run, không apply.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase6.ps1 -InspectOnly
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase6.ps1 -DryRun
```

Script restore/build chính thức, kiểm tra 14 migrations, V003–V005 và EF pending model changes. Phase 6 không chạy migration hoặc supplemental DDL. Nếu schema không đạt, giữ kết quả FAILED/unavailable; dùng quy trình upgrade đã review của phase sở hữu schema, không repair từ diagnostics.

Mỗi lượt tạo thư mục riêng dưới `.local-database/rank-seasons-phase6/<UTC>_<guid>/`:

| Artifact | Nội dung |
| --- | --- |
| `diagnostics.json` | Findings và readiness theo từng Sport/Season/Rank/Match; exact IDs, baseline/counters, scope và fingerprint |
| `readiness.md` | Bản đọc cho reviewer, blockers và hai phương án mùa rỗng |
| `dry-run.json` | Đề xuất theo exact IDs, `PROPOSED_NOT_APPROVED`, `DatabaseMutationAuthorized=false` |
| `approval-required.json` | Template chưa duyệt, các trường clone/policy/reviewer để NULL, `ApplyEnabled=false` |
| `audit-manifest.json` | SHA256 của các artifact, thời điểm UTC, read consistency, scope |
| `results.json` | Before/after row counts, migration list, schema fingerprint, failures và trạng thái kiểm chứng |

Không sửa đè evidence của lượt trước. `EvidenceFingerprint` không phụ thuộc thời điểm capture; `PlanFingerprint` liên kết findings với đề xuất. Hash phát hiện thay đổi artifact, không phải chữ ký hay bằng chứng người có thẩm quyền đã duyệt. Approval phải được lưu riêng và tham chiếu đúng artifact hash. Công cụ không đọc approval template để bật bất kỳ chức năng ghi nào.

Diagnostics chỉ xuất numeric IDs và thông tin xếp hạng cần thiết; không xuất tên, email, password hash, connection string hoặc nội dung lý do quản trị. IDs vẫn có khả năng liên kết tới người dùng: giữ artifact trong vùng hạn chế truy cập. Full SQL backup có thể chứa PII trên database có dữ liệu; không commit/upload dump vào repository hoặc đính kèm báo cáo công khai.

## 2. Ý nghĩa và giới hạn của snapshot đọc

`RankSeasonDiagnosticsService` dùng transaction **MySQL READ ONLY, REPEATABLE READ**, AsNoTracking và SELECT không `FOR UPDATE`/`FOR SHARE`. Kết thúc bằng rollback, phục hồi đặc tính session trước khi trả connection. Context phải sạch và không có transaction sẵn. MySQL thực sự từ chối UPDATE trong transaction này; không chỉ dựa vào quy ước không gọi SaveChanges.

Snapshot quan sát trạng thái đã commit; writer còn uncommitted không được coi là corruption. Báo cáo không giữ Sport barrier và không cấp quyền finalize từ snapshot cũ. Finalize engine luôn cần transaction và đọc lại sau Sport/Season locks. Khi DDL hoặc ghi dữ liệu đang diễn ra, một lượt đọc không thay thế maintenance window và việc kiểm tra lại ngay trước apply.

Component hỗ trợ chọn danh sách Sport IDs dương; CLI hiện scan toàn database. `EntireDatabaseScope=false` không thể dùng để chứng nhận toàn database. Công cụ hiện load evidence toàn bộ vào bộ nhớ và đọc history/roster từng Match; cần đánh giá dung lượng/thời gian trên clone được duyệt trước khi dùng ở deployment lớn. Không triển khai scheduler để tự quét.

## 3. Phân loại và hành động quản trị

| Finding | Cần kiểm tra | Hành động Phase 6 |
| --- | --- | --- |
| `CLEAN` | Proof, identities, sequence, receipts, counters và lifecycle nhất quán tại snapshot | Giữ evidence; không tự promote runtime |
| `LEGACY_BASELINE_OBSERVED` | `LEGACY_CARRY_FORWARD` capture hợp lệ tại activation | Chấp nhận baseline quan sát; không suy diễn receipts trước activation |
| `MISSING_ACTIVATION_PROOF` | Activation không có marker hoàn thành | Hold; tìm bằng chứng gốc, không điền proof bằng SQL |
| `MISSING_ENROLLMENT` | Rank set/enrollment set, composite identity | Hold; không INSERT baseline giả hay sửa enrollment frozen |
| `MISSING_SEASON_PROVENANCE` | SeasonId, Sport, start version và timestamp | Hold; không gán Match vào Season theo ngày gần nhất |
| `MISSING_RESULT_SEQUENCE` | Completed results phải là tập 1..N và khớp allocator | Hold; không tự đánh lại sequence lịch sử |
| `RECEIPT_CHAIN_MISMATCH` | InitialRating → receipts theo sequence → rating quan sát; tier | Hold; không khôi phục Elo bằng phỏng đoán |
| `COUNTER_BASELINE_MISMATCH` | Live/snapshot counters và baseline; WIN/LOSS/DRAW receipts | Hold; không reset counters để ép khớp |
| `WRONG_SPORT_OR_ROSTER` | Sport/Season identity, roster hash/count/freeze time, selected users | Hold; không tái freeze hoặc sửa historical roster |
| `EMPTY_SEASON` | Các trường hợp A/B/C dưới đây | So sánh hai phương án; chờ quyết định policy |
| `PENDING_MATCH` | Ranked activity chưa hoàn tất, bao gồm unbound legacy pending | Resolve bằng workflow Match được phép; chưa finalize |
| `NOT_YET_ACTIVATED` | UPCOMING chưa capture baseline | Review prerequisites trước activation bình thường |
| `SNAPSHOT_MISMATCH` | CLOSED snapshots/order/time/reset/counters không khớp | Hold; không rewrite immutable snapshots |
| `UNKNOWN_OR_UNVERIFIABLE` | Audit/policy/identity không đủ hoặc metadata mâu thuẫn | Giữ nguyên, yêu cầu evidence; không đổi thành CLEAN bằng migration success |

Match `SCHEDULED` có Season/start/result metadata dở dang bị hold; score mặc định 0 của schema không tự được coi là activity. Pending Match bình thường chưa có ResultSequence không phải completed result thiếu sequence.

Với CLOSED, đánh giá rating cuối mùa và counters từ immutable snapshot + enrollment baseline; không so FinalRating trực tiếp với live rating đã reset. Live rank ngoài ACTIVE/CLOSING được đối chiếu snapshot reset mới nhất; nếu không có baseline để giải thích thì UNKNOWN. Không có rank/Season/Match được báo `NO_DATA_OBSERVED`/`NOT_ESTABLISHED_NO_DATA`, không phải xác nhận fresh deployment đã sẵn sàng.

## 4. Empty Season: contract đang chờ phê duyệt

| Case | Quan sát | Quyết định hiện tại |
| --- | --- | --- |
| A | Có enrollment, không có ranked Match đã start | EMPTY; không tự close/reset |
| B | Không enrollment, không ranked Match | EMPTY; không tự close/reset |
| C | Chỉ WALKOVER, không ranked Match đã start | EMPTY; không tự close/reset |
| D | Có ranked Match pending, kể cả legacy chưa bind | Không rỗng; chặn finalize |
| E | Chỉ FORFEIT sau start, có binding và audited no-rating receipts hợp lệ | Có evidence; kiểm tra đầy đủ như ranked Season, không gộp với zero-bound |

WALKOVER không có Season binding được đếm theo khoảng thời gian **chỉ để nêu quan sát**, không xác nhận nó thuộc Season đó. FORFEIT-only được phân loại theo shape; chỉ khi receipts/proof/roster/sequence/counters đều hợp lệ mới là candidate đủ evidence. DRAW giữ Elo outcome DRAW và yêu cầu tie-break winner cho mọi trận Single Elimination, kể cả chung kết.

| Phương án cần người dùng quyết định | Điểm và counters | Điều kiện/ảnh hưởng cần công bố |
| --- | --- | --- |
| Void/cancel without reset | Giữ nguyên Elo và counters; không giả lập một mùa có thành tích | Cần contract lifecycle/cancellation mới, audit reason, xử lý enrollment/season numbering/activation sau đó; trạng thái void chưa được triển khai |
| Close theo published 50% reset | Snapshot có thành tích riêng mùa bằng 0; `NextSeasonInitialRating=floor(FinalRating/2)`, kể cả rating âm; giữ cumulative counters | Cần xác nhận chính sách đã công bố áp dụng cả mùa không hoạt động, đối tượng chịu reset, thời điểm hiệu lực và thông báo; không tạo receipt giả để vượt zero-bound guard |

**Không chọn mặc định. `EMPTY_SEASON_POLICY_APPROVED=NO`.** Việc review một phương án không tự cấp quyền apply. Contract được duyệt cần exact Sport/Season IDs, định nghĩa A/B/C và cut-off, policy/version, bằng chứng công bố, tác động điểm cụ thể từng rank, người quyết định, approval/time UTC, điều kiện retry/rollback và bảo toàn immutable evidence. Nếu chọn void, cần triển khai riêng; nếu chọn reset, cần reviewed empty-season gate riêng. Runtime hiện vẫn từ chối cả hai.

## 5. Quy trình reconciliation có audit

1. **Inventory:** xác minh host/port/database, schema owner, migration list, trigger/FK/index/check metadata; giữ snapshot JSON/Markdown và hashes. Xác định writers/DDL đang hoạt động.
2. **Classification:** review từng Sport/Season/Rank/Match; tách valid carry-forward, thiếu proof, pending, empty và unknown. Ghi rõ phạm vi chưa kiểm chứng.
3. **Proposal:** ghi exact IDs, preconditions, evidence gốc, expected before/after, policy impact và ownership. Không có bằng chứng thì đề xuất HOLD, không tự dựng receipts/Season binding.
4. **Dry-run:** chạy mode đọc, so fingerprint, đối chiếu từng đề xuất với evidence. Dry-run hiện không có SQL apply hoặc mô phỏng kết quả Elo đoán.
5. **Review/approval:** reviewer độc lập xác nhận proposal hash và policy. Quyền clone phải ghi rõ tên, host, account/grants và thao tác được phép. Quyền tạo clone không tự bao gồm xóa clone hoặc sửa nguồn.
6. **Backup/restore rehearsal:** làm theo mục 6, trên clone được cho phép riêng. Chưa restore/verify thật thì trạng thái vẫn NO.
7. **Controlled apply:** thuộc phase/đợt được phê duyệt riêng; cần code/SQL đã review, maintenance window, original evidence, transaction/barriers, idempotency và recovery plan. Phase 6 không có chức năng apply; không disable triggers hay sửa migration history để thực hiện proposal.
8. **Verification:** đọc lại bằng target adapter được duyệt; kiểm tra inventories, immutable evidence, sequence/counters/roster và expected diff chính xác. Có discrepancy thì giữ runtime khóa, không sửa tiếp để ép pass.
9. **Audit trail:** lưu run ID, baseline commit, scope, hashes, reviewer/approval reference, sanitized commands, before/after, errors, fixture registries và quyết định cuối. Mọi amendment phải là hồ sơ bổ sung được duyệt; không rewrite event/receipt cũ.

## 6. Source backup và rehearsal trên clone tách biệt

### Source-only command được triển khai

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase6.ps1 -BackupSource
```

Mode này không tạo/xóa database và không restore. `mysqldump` dùng TCP, `--single-transaction --routines --triggers --events --no-tablespaces --set-gtid-purged=OFF`; password chỉ nằm trong environment của child process. Dump đích là `source-backup/sporthub-before.sql` dưới artifact folder. Trước/sau kiểm tra row counts, migrations và schema fingerprint; dump phải có CREATE TABLE và các protective objects kỳ vọng, sau đó ghi bytes/SHA256 vào `backup-manifest.json`.

Structural/checksum verification không chứng minh restore thành công. Row counts không chứng minh toàn bộ nội dung bằng nhau khi có writer; dùng maintenance window/snapshot coordination trong rehearsal thật. Metadata fingerprint không chứa AUTO_INCREMENT, vì fixture cấp ID làm giá trị này tăng hợp lệ; không reset nó để làm inventory giống nhau. Không chạy backup đồng thời với fixture verifier.

### Trạng thái và hướng dẫn chưa thực thi

**Clone restore: NOT EXECUTED.** Chưa có tên clone và phạm vi quyền được người dùng cho phép rõ ràng. Không tạo, xóa hoặc restore bất kỳ clone nào trong Phase 6 này. `BACKUP_RESTORE_REHEARSAL_VERIFIED=NO` cho đến khi toàn bộ bước dưới có evidence thật.

| Bước cho đợt rehearsal được duyệt riêng | Evidence bắt buộc |
| --- | --- |
| Chốt nguồn và đích | Exact source/clone host:port/name, clone khác `sporthub`, isolated application access; approval của owner về create/restore và cleanup nếu có |
| Chốt quyền | Account nguồn đọc/dump; account clone chỉ đúng phạm vi đã duyệt; không grant quyền toàn server ngoài approval |
| Capture backup | Window/cut-off, mysqldump version và sanitized arguments, exit code, SHA256/bytes; kiểm chứng dump không đổi từ khi review |
| Review dump trước restore | Kiểm tra `USE`, database-qualified object names, DEFINER/events/routines và mọi statement có thể chạm nguồn; xử lý bằng quy trình artifact transformation có hash/review riêng nếu cần |
| Tạo/restore clone | Chỉ dùng exact approved name và kết nối đích xác minh độc lập; nguồn `sporthub` không bao giờ là restore destination; ghi command/exit code thực tế |
| Xác minh clone | Chính xác row counts ở cut-off, 14 migration IDs, trigger bodies, FK/check/index/columns fingerprint; lưu SQL metadata và content/evidence discrepancies |
| Diagnostics/dry-run clone | Dùng explicit clone target adapter được review riêng; cùng read-only component và contract, lưu JSON/Markdown/hashes, compare source-cut-off evidence; không tự apply proposal |
| Kiểm tra nguồn | Nguồn còn nguyên, application writers/permissions không thay đổi; kiểm tra counts/schema và dữ liệu tại cùng cut-off thích hợp |
| Kết thúc | Reviewer ký kết quả; giữ artifact theo retention policy. Chỉ xóa clone nếu approval có ghi thao tác đó; không dùng blanket DROP/TRUNCATE |

CLI Phase 6 cố ý chỉ chấp nhận nguồn `sporthub`; không sửa guard, đổi secrets hoặc gọi mode migration để ép chạy clone. Adapter/command target clone phải được chuẩn bị và review trong phạm vi tên/quyền đã được cấp. Runbook hiện không chứa lệnh tạo/drop/restore có thể vô tình chạy lên nguồn. Nếu nguồn chỉ là empty local development database, rehearsal schema trên clone trong tương lai vẫn chưa chứng minh reconciliation dữ liệu legacy thật.

## 7. Readiness theo installation và production candidate

Fresh/explained deployment cần schema EF + V003–V005 hợp lệ, activation proof, enrollment đủ, receipts chính xác theo sequence, frozen roster/Team Elo V1 identity và counters nhất quán. `LEGACY_CARRY_FORWARD` hợp lệ không bị đánh lỗi chỉ vì counters ban đầu khác 0. Deployment legacy thiếu bằng chứng giữ trạng thái BLOCKED/UNKNOWN cho đến quy trình được duyệt riêng. Database local trống không chứng minh deployment khác không có legacy.

`EVIDENCE_CONSISTENT` chỉ là đánh giá dữ liệu tại snapshot. `CandidateGateEligible` chỉ true cho CLOSING có evidence đầy đủ và candidate gate đồng ý; không có thao tác finalize trong diagnostics. Global readiness tổng hợp từ chi tiết, không thay thế từng Sport/Season.

Trước đề xuất production promotion, review lại: đúng Sport/Season, proof, đủ enrollment/rank set, completed sequence 1..N, initial→receipt→live chain, season counters=live−baseline, frozen roster/policy identity, WALKOVER/FORFEIT/DRAW semantics, không pending/unbound evidence, tất cả writers dùng Sport barrier, retry idempotent và snapshot/reset/CLOSED atomic. Cần thêm policy mùa rỗng, rehearsal thật trên deployment clone, permissions và ownership/recovery review. Bất kỳ mục nào chưa đủ thì runtime tiếp tục `UnavailableSeasonMatchCompletionGate`. Không thêm finalize API, scheduler hoặc config bypass từ báo cáo readiness.

## 8. Verification fixtures và cleanup recovery

```powershell
# Mode ghi chỉ dành cho fixture sở hữu rs_p6_, rồi chạy regression Phase 2–5.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase6.ps1 -Verify

# Recovery: thay bằng exact registry của một lượt Phase 6 trong workspace.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase6.ps1 -RecoverRegistryFile '.local-database/rank-seasons-phase6/<run-id>/fixtures.json'
```

Không bật `SPORTHUB_TEST_MYSQL` legacy external-DB test. Verifier journal exact IDs trước commit, validate prefix/parent identities và incoming FKs, cleanup đúng FK order, kiểm tra inventories/schema trước và sau. Registry có thể chứa ID đã rollback nên không mặc định mọi ID còn tồn tại. Cleanup không xóa theo shared Sport hoặc wildcard prefix; không DROP/TRUNCATE/reset AUTO_INCREMENT. Unknown dependency/ownership conflict thì abort, giữ registry và audit failure.

Recovery từ registry đã cleaned được kiểm thử idempotent; đây không phải bằng chứng đã mô phỏng mất máy trong mọi thời điểm commit response. Nếu cần recovery sau sự cố thật, giữ nguyên `parents.json`/`fixtures.json`, review exact ownership rồi chạy cùng command; không sửa legacy rows ngoài registry.
