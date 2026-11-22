# Rank Seasons Phase 7 — Empty Season VOID, Admin audit & clone rehearsal

Ngày kiểm chứng: **2026-11-16**, Asia/Bangkok. Branch **feat/rank-seasons**, baseline **f07b38083e09f3f958fdf40e693af236235ddbdb**; working tree ban đầu sạch.

```text
PHASE7_CODE_COMPLETE: YES
MYSQL_TESTED: YES
EMPTY_SEASON_POLICY_APPROVED: YES
VOID_LIFECYCLE_VERIFIED: YES
VOID_ADMIN_AUTH_VERIFIED: YES
VOID_IDEMPOTENCY_VERIFIED: YES
VOID_AUDIT_VERIFIED: YES
CLONE_RESTORE_EXECUTED: YES
CLONE_RESTORE_VERIFIED: YES
SYNTHETIC_LEGACY_REHEARSAL_VERIFIED: YES
REAL_LEGACY_REHEARSAL_VERIFIED: NO
FIXTURES_CLEANED: YES
PRODUCTION_FINALIZE_ENABLED: NO
```

Policy được người dùng chốt trong yêu cầu Phase 7: **EMPTY_SEASON_VOID_V1 = VOID_WITHOUT_ELO_RESET**. Restore đã thực sự chạy vào **sporthub_rs_phase7_clone** với exit code **0**, rồi kiểm chứng baseline, upgrade và chức năng trên clone. Nguồn là local empty database; legacy fixtures là synthetic, không tuyên bố rehearsal dữ liệu production legacy.

## 1. Preflight, quyền và phạm vi

Đã đọc lại reports Phase 1–6, reconciliation runbook, domain/rules/repositories, enrollment/finalize/diagnostics, Match/Team Elo/registration, migrations, V003–V005 và fixture/recovery code. Preflight thực tế xác nhận **localhost:3306/sporthub**, MySQL **8.0.46**, **14 migrations**, **23 EF business + 7 supplemental = 30 business tables**, history tổng **31 tables**; mọi business table **0 rows**. Không giả định trạng thái từ báo cáo cũ.

Baseline inspection log:

```text
.local-database/rank-seasons-phase6/validation-20261116-130048-802.log
.local-database/rank-seasons-phase6/20261116-060125_c78d69e6e4264603a8f25431f0074517/results.json
```

Nguồn và clone được kiểm soát bằng exact loopback/port/database guard. Không chạm sporthub_db, sporthub_integrated hoặc database khác; không sửa password/JWT/Azure secrets, appsettings, package versions cũ; không commit/push/merge/rebase/reset. Không DROP database, overwrite source/clone, TRUNCATE hoặc reset AUTO_INCREMENT. Không tự cấp quyền cho user thật.

## 2. Lifecycle và invariant

Giữ UPCOMING → ACTIVE → CLOSING → CLOSED. Bổ sung **CLOSING → VOIDED**, chỉ sau EndAt UTC và activation proof hợp lệ. VOIDED terminal. Repository transition chung từ chối persist CLOSED/VOIDED, yêu cầu dedicated service.

VOID lưu `VoidedAt`, tăng Version đúng một lần, `ClosedAt=NULL`. Không gọi `RankSeasonFinalizeService` hoặc reset calculator. RatingPoints/RankTier/cumulative counters/rank UpdatedAt không đổi; không snapshot/NextSeasonInitialRating/receipt; giữ enrollment, Match/WALKOVER/tournament history và SeasonNumber/period.

`OccupiedSportId` vẫn dùng generated expression chỉ ACTIVE/CLOSING nên VOIDED giải phóng slot. Unique SportId/SeasonNumber và temporal overlap validation vẫn xét lịch sử VOIDED. Không tái sử dụng number hoặc sửa period cũ để chồng lấn.

Continuation MySQL: rank **600 Elo / 30 matches (20W/10L)** được capture LEGACY_CARRY_FORWARD, VOID giữ nguyên 600/30; Season 2 activation capture InitialRating=600, BaselineRankedMatches=30. Enrollment Season 1 còn nguyên, không phantom reset/snapshot. Historical VOID đọc được khi Season 2 ACTIVE.

## 3. Schema/migration thực tế

Migration mới **20261116060712_AddRankSeasonVoidLifecycle** đã được sinh và thực thi bằng Oracle MySql.EntityFrameworkCore thực tế, rehearsal trên clone trước source.

Sau migration: **15 EF migrations**, **24 EF business + 7 supplemental = 31 business tables**, tổng **32 tables** gồm history. Không sửa migration cũ hoặc V003/V004/V005; không replay supplemental SQL.

Thay đổi:

- RankSeasons.VoidedAt nullable datetime(6)/UTC; status CHECK nhận VOIDED, VoidedAt CHECK gắn đúng status/end/proof. ClosedAt CHECK cũ giữ nguyên.
- RankSeasonVoidAudits, unique SeasonId, composite FK (SeasonId,SportId) → Season, ActorUserId → Users; cả hai RESTRICT.
- Audit fields: Id/SeasonId/SportId/actor, PreviousStatus/PreviousVersion, PolicyId, EmptyClassification A/B/C, Reason 1–500, VoidedAt/CreatedAt UTC, EvidenceFingerprint SHA256.
- CHECK bảo vệ decision/policy/classification, reason, time equality, 64 hex fingerprint; không tạo audit thứ hai khi retry.
- `TR_VoidAudit_Immutable`: cấm UPDATE decision.
- `TR_VoidAudit_Insert`: yêu cầu ended empty CLOSING parent/version/proof, không bound Match/snapshot/processed sequence.
- `TR_RankSeasons_VoidDecision`: matching audit trước VOID và terminal immutability sau VOID.
- `TR_RankSeasons_NoInitialVoid`: không INSERT thẳng một VOIDED Season.
- `TR_Snapshots_NoVoid`: không INSERT achievement snapshot cho VOIDED.

Snapshot/enrollment/result-sequence triggers cũ giữ nguyên. Phase 7 verifier kiểm tra actual trigger bodies với migration, FK/check metadata và schema fingerprints. Physical SQL tests pass: FK **1452**, CHECK **3819**, unique **1062**, protective triggers **1644**. EF model không pending changes.

`Down` cố ý ném NotSupportedException trước mọi DDL: không tự drop audit table/VOID history. Downgrade hoặc recovery dữ liệu thật cần forward plan được review riêng. Migration Up không backfill, không sửa Elo/counters/enrollment/migration history hoặc takeover supplemental tables.

## 4. Admin permission, API và audit ownership

Permission mới **MANAGE_RANK_SEASONS** có dedicated policy RequireAuthenticatedUser + exact permission claim; generic ADMIN/OWNER fallback không áp dụng. Seeder có catalog entry nhưng **không auto-grant**, kể cả ADMIN role mới. Không gán permission cho user thật trong lượt này.

Endpoint:

```http
POST /api/rank-seasons/{seasonId}/void
{"reason":"Lý do quản trị"}
```

Reason bắt buộc/trim/1–500; actor chỉ lấy từ valid NameIdentifier, không fallback UserId hoặc tin actor/role/permission từ body. Runtime dùng TimeProvider.System; caller không truyền thời gian/policy. `CurrentAccountJwtEvents` xác minh account/credential version, refresh permissions từ DB; service recheck ACTIVE và current DB grant sau Sport/Season barrier, giữ account/grant locks trước decision commit.

`GET /api/rank-seasons/{seasonId}` có cùng permission/current-DB check, trả status, ClosedAt/VoidedAt/version và audit cho Admin. Diagnostics không xuất audit reason, tên/email hoặc credentials.

HTTP test chạy thật qua Kestrel/JwtBearer/current-account events/controller/service/MySQL, key sinh riêng trong process; không chạy production startup seed hoặc đổi secret thật. Kết quả:

- Anonymous và JWT sai: **401**.
- Ordinary user, kể cả JWT chứa forged OWNER/permission snapshot: **403** sau DB refresh.
- Inactive actor: **401**; permission bị thu hồi sau khi cấp JWT: **403**.
- Blank reason: **400**.
- Manager có current DB permission: **200 Voided**; retry **200 AlreadyVoided**; GET trả VOIDED/audit, chỉ một audit tồn tại.

Unit policy tests riêng xác nhận OWNER/ADMIN/MANAGER + MANAGE_MATCHES không tự có quyền VOID. PermissionSeeder test xác nhận ADMIN mới không tự được grant quyền này.

Audit được insert một lần trong service transaction, EF chặn Modified/Deleted và DB trigger chặn UPDATE. Không có update/delete audit API. Privileged DELETE còn khả dụng cho exact-ID fixture maintenance như các phase trước; không tuyên bố bất khả thi trước DBA. DELETE audit không cho reinsert trên VOIDED parent; diagnostics báo VOID_AUDIT_MISMATCH và retry IntegrityConflict, không sửa chữa ngầm. Permissions của application/maintenance account là rollout review riêng.

## 5. Locked evidence và transaction

Clean UOW → resolve routing SportId → READ COMMITTED → Sport lock → lock/re-read Season. Authorization hiện hành được kiểm tra cả retry. Với decision mới: CLOSING/end/proof/version hợp lệ, không audit/snapshot/sequence cũ, rồi phân loại lại trực tiếp từ database.

Relevant Match rows được khóa theo ID; bound Match nào cũng chặn empty VOID. Unbound ranked activity, partial metadata, pending hoặc legacy thiếu evidence bị hold. WALKOVER phải hợp lệ về audit/no-start/no-receipt/policy và frozen roster; chỉ quan sát theo Sport/time window, không tạo binding. Ranks được khóa theo UserId; enrollment/rank sets phải đủ, source/tier/time/version hợp lệ; initial→current và counter differences với zero receipts phải khớp.

Sau evidence, account/grant shared locks → fingerprint → INSERT audit → update VOIDED/VoidedAt/Version+1 → commit. Không dùng readiness/dry-run cũ để quyết định. Lỗi trước commit rollback audit/status; context tracker clear. Không dùng in-memory semaphore.

Idempotency theo SeasonId/unique decision: VOIDED + matching audit trả AlreadyVoided với cùng ID/time/version, không đổi reason dù request retry khác. Outcome commit không rõ được xử lý bằng retry/read lại sau barrier. Không ghi audit thay thế nếu history bị hỏng.

## 6. A/B/C/D/E và integration

| Trường hợp | Kết quả MySQL |
| --- | --- |
| A, có enrollment và rank chưa phát sinh activity | VOID; Elo/tier/counters/enrollment giữ nguyên |
| B, zero rank/enrollment nhưng có activation proof | VOID; audit B, không snapshots |
| C, WALKOVER-only trước start | VOID; audit C; WALKOVER vẫn unbound và audit nguyên trạng |
| D, bound hoặc legacy/unbound pending | Reject |
| E, FORFEIT-only sau start | Reject; có activity dù no-rating receipts |
| NORMAL/DRAW | Reject; receipt/sequence/counters không bị sửa |
| Thiếu proof/enrollment hoặc baseline mismatch | Reject, không bootstrap/repair |
| UPCOMING/ACTIVE/CLOSED hoặc chưa EndAt | Reject |

Existing ACTIVE/CLOSING-only checks tiếp tục chặn Start/Result/enrollment/finalize trên VOIDED. Dedicated repository route chặn generic VOID transition; không thêm finalize API hoặc scheduler. Team Elo V1 và historical receipts không đổi.

Diagnostics nhận `VOIDED_WITHOUT_RESET` và `VOID_AUDIT_MISMATCH`; VOIDED đánh giá retained enrollment baseline/audit và zero snapshots, không yêu cầu CLOSED snapshot. Historical CLOSED logic giữ nguyên. Empty policy flag hiện YES, còn dry-run không có mutation authority và runtime finalize NO. Phase 6 verification assertions/artifacts được cập nhật theo quyết định policy mới; reports lịch sử Phase 6 giữ nguyên.

## 7. Backup, clone creation và restore đã thực thi

Source exact **localhost:3306/sporthub**; clone exact **localhost:3306/sporthub_rs_phase7_clone**. User đã cho phép create-if-absent/restore vào clone này; không cho overwrite/drop. Preflight xác nhận clone absent; CREATE literal name, không IF NOT EXISTS, không GRANT thêm quyền server.

Artifact gốc của rehearsal:

```text
.local-database/rank-seasons-phase7/20261116-062801_f895fdc3e29b4d7a906be140101684ba/
  dump-review.json
  sporthub-before.sql
  clone-reviewed-restore.sql
  clone-created.json
  restore-process.json
  restored-baseline-verified.json
  clone-upgrade-reviewed.sql
  clone-rehearsal-verified.json
```

Backup cut-off UTC **2026-11-16T06:28:02.2918726Z**; creation UTC **2026-11-16T06:28:02.3067205Z**. Backup **66707 bytes**, dump exit code **0**. Mysqldump dùng single-transaction/routines/triggers/events metadata; password chỉ ở child MYSQL_PWD, không command line/log.

```text
Original dump SHA256:
96972367F690E9D175630C62E4FF901DD0DD209ADDDAD9E48EF900025234CC23

Reviewed transformed dump SHA256:
15D3CDAE5E33F191BD9D467234C3EC565F60161B83B8D543AC3615C2C0B3D810
```

Dump review xác nhận không CREATE/DROP DATABASE, USE hoặc database-qualified names/routines/events cần review thêm. Có **31 unqualified DROP TABLE** statements chuẩn của mysqldump; chỉ restore lên clone vừa tạo trống. Transformation chỉ bỏ DEFINER clauses, giữ backup gốc, hash riêng. Explicit clone connection và SELECT DATABASE() xác nhận đích trước ghi.

Actual restore command đã sanitize, **exit code 0**:

```text
mysql --protocol=TCP --host=<validated-loopback> --port=3306 --user=<redacted> --database=sporthub_rs_phase7_clone --default-character-set=utf8mb4 --binary-mode=1 < clone-reviewed-restore.sql
```

Không restore lại, overwrite hoặc drop clone. Checkpoint đầu giữ pipeline khi raw metadata hash khác; đối chiếu read-only chứng minh content bằng nhau và khác biệt chỉ CR/LF trong trigger SQL. Tiếp tục verification trên **chính clone đã tạo** bằng owned creation/restore/checksum evidence, không tạo clone mới hoặc sửa nguồn để làm pass.

## 8. Schema/content comparison và migration rehearsal

Không chỉ so counts: per-table content fingerprints hash từng row với type/NULL/binary/date canonicalization và sort row hashes; source/clone migration IDs/product versions và nội dung khớp. Schema fingerprint gồm columns/defaults, indexes, FK mappings/rules, checks, trigger bodies; retained raw hashes và CR/LF-only canonical hashes.

| Giai đoạn | Source raw hash | Clone raw hash |
| --- | --- | --- |
| Baseline 14 | BCDB3961D30FEC3EB16A82F905905F4B7C3B27B074A64DD445D95739893E3C2A | D2E4C42F318E4DB629B8D91B4961DD13CD5B170B0FF8F1B6A570937D24BB8435 |
| Sau Phase 7 | 7F2B8CBEF519ADF332F68743EC1ED963C421284D11EE6E91D5182BAD5183551B | BCE9ED9F6D1DBD6E89B6F750759050D58119B32EDC595984DBEC5C83AD161B25 |

Raw differences do line endings, không bị che khỏi audit. Baseline canonical hash hai bên **D2E4C42F318E4DB629B8D91B4961DD13CD5B170B0FF8F1B6A570937D24BB8435**; sau upgrade hai bên:

```text
1B4E508237ACC3D82FA873FC0C453A073A8526068D2A841E79EFD3F41D5EE0CE
```

Rehearsal đúng thứ tự: source baseline 14 backup → clone restore/compare baseline → clone migration 15 → MySQL VOID/API/security/concurrency + synthetic legacy tests → exact cleanup → source unchanged verification → source backup/migration. Source migration so script byte-for-byte với rehearsed script trước DDL, kiểm chứng canonical schema và existing business content sau DDL.

Final clone verification log:

```text
.local-database/rank-seasons-phase7/validation-20261116-133742-970.log
<rehearsal-root>/clone-fixtures-1db940ad063e4f68bf454bb422c27706/results.json
```

Source migration evidence:

```text
.local-database/rank-seasons-phase7/validation-20261116-134036-973.log
.local-database/rank-seasons-phase7/20261116-064042_574cca95d1ef4b5aa60de997c88c5253/source-migration-verified.json
Source pre-migration backup SHA256:
029842E73D10AFDE10396AA08D92E19FD236395D3943F0812C4EB3908FFCDBA3
```

Source content/migrations/raw schema trước/sau **clone operations** không đổi. Source migration sau đó chỉ thêm Phase 7 schema/history; mọi existing business content giữ nguyên. Final read-only comparison sau fixtures/recovery xác nhận source và clone cùng 15 migrations, 32 tables, business rows đều 0 và per-table contents/canonical schema khớp:

```text
.local-database/rank-seasons-phase7/20261116-064912_501533aa0a2e473f919ecced3242fad3/clone-comparison.json
ContentEqual=true; RawSchemaEqual=false; CanonicalSchemaEqual=true
```

Clone được giữ lại nguyên schema Phase 7. Không có dữ liệu legacy thật ở nguồn; synthetic tests không được nâng thành real legacy rehearsal.

## 9. MySQL Phase 7, xUnit và regression

Trên cả **clone và source: 12/12 nhóm PASS, 82 explicit assertions**, 0 failures. Nhóm K gọi riêng Phase 6 synthetic suite **16/16, 56 assertions**; không cộng lặp 56 vào 82.

| Nhóm | Nội dung | Assertions |
| --- | --- | ---: |
| A | A/B/C VOID, unchanged ranks/counters/other Sport, audit, enrollment/WALKOVER giữ nguyên | 10 |
| B | State/end/proof/enrollment/baseline/legacy rejects | 8 |
| C | Pending/NORMAL/DRAW/FORFEIT rejects | 15 |
| D | Real HTTP JWT/current DB permissions/401/403/400/success/retry/read | 10 |
| E | Hai Admin concurrent, một decision, retry giữ audit/time/version/reason | 2 |
| F | Start/Result/CLOSING/new-rank/finalize races và other Sport isolation | 7 |
| G | Fault sau INSERT audit và trước COMMIT, rollback toàn bộ, retry | 6 |
| H | 600/30 continuation, historical reads, không reuse number/overlap | 6 |
| I | Physical CHECK/FK/unique/audit update/terminal/snapshot triggers | 8 |
| J | VOID diagnostics, read-only dry-run, missing audit detected/no replacement | 4 |
| K | Synthetic Phase 6 regression với registry/prefix riêng | 1 |
| L | Default finalize fail-closed và exact target guard | 5 |

Unit: **195 passed / 1 skipped / 0 failed**. Tăng 23 cases so với Phase 6: transition matrix 16→25 (+9), 14 VOID tests mới. Skip giữ nguyên Module2MySqlTests external-DB test, không xóa/skip test cũ. InMemory chỉ dùng pure rules/EF save guards; không dùng làm bằng chứng DB locks/transactions/constraints.

Official restore, Release solution build **0 warnings/errors**, EF không pending model changes. Full command:

`git diff --check` sạch; new text files không trailing whitespace và documentation links hợp lệ. HEAD vẫn đúng baseline, không có commit hoặc thay đổi migration cũ/settings/versioned supplemental SQL.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase7.ps1 -Verify
```

Full log/source results:

```text
.local-database/rank-seasons-phase7/validation-20261116-134058-900.log
.local-database/rank-seasons-phase7/20261116-064102_db7c58857ed64f19a249a0b1359fd419/source-fixtures/results.json
```

Regressions pass, không giảm số nhóm:

| Phase | Pass | Artifact results.json |
| --- | ---: | --- |
| 6 | 16/16 | .local-database/rank-seasons-phase6/20261116-064214_6052a505545848fe9b58f2c30ee8019e/results.json |
| 5 | 17/17 | .local-database/rank-seasons-phase5/20261116-064256_aec76fe8ef014666a105296de4c95d80/results.json |
| 4 | 7/7 | .local-database/rank-seasons-phase4/20261116-064333_5b59a29a566d418a8d70df10398ad88f/results.json |
| 3 | 7/7 | .local-database/rank-seasons-phase3/20261116-064424_927d81e7f9bf46c99a6968d11205d174/results.json |
| 2 | 7/7 | .local-database/rank-seasons-phase2/20261116-064440_ae4f00fc088f4c03b1be757bc75116fd/results.json |

Verification compatibility nhận đúng lineage 15/new table, giữ source-only guard. Clone dùng adapter riêng, không sửa guard cũ để nhận database tùy ý. Team Elo V1, frozen roster/registration, DRAW tie-break mọi Single Elimination kể cả final và old snapshot/reset engine vẫn pass.

## 10. Fixture cleanup/recovery

Source prefix **rs_p7_599982d5300d428aa6b8cfd5d840f3b5**; clone prefix **rs_p7_9f528a72f4a0454bb765eb84d94bab31**. Mỗi main suite journal 134 Users, 54 Sports, 56 Seasons, 262 ranks và owned audit/role/tournament IDs; nested legacy suite có prefix/registry riêng. IDs journal trước commit, kể cả service-generated Season/audit IDs; rollback IDs có thể không còn row.

Registry ghi exact Database; create/cleanup/recover từ chối source↔clone mismatch. Ownership, incoming composite FKs và unknown dependencies được kiểm tra trước DELETE; audit cleanup chỉ exact owned IDs, rồi đúng FK order. Không xóa theo shared Sport/wildcard, không disable triggers hoặc sửa migration history.

Cleanup pass cả hai database và mọi regressions: **31 business tables đều 0 rows, EF history 15**. Recovery idempotent trên registry đã cleaned pass riêng:

```text
Source: .local-database/rank-seasons-phase7/validation-20261116-134607-945.log
        .local-database/rank-seasons-phase7/20261116-064612_57949cb52ea4477c8d5e6f9f45392f4d/recovery-verified.json
Clone:  .local-database/rank-seasons-phase7/validation-20261116-134632-193.log
        .local-database/rank-seasons-phase7/20261116-064635_0cb06af8ff92404098814c7a33af57c5/recovery-verified.json
```

Đây là recovery idempotency sau cleanup, không tuyên bố mô phỏng crash tại mọi commit-response boundary. AUTO_INCREMENT tăng do fixtures và không reset; clone được giữ lại. Private dumps/logs/registries nằm trong gitignored .local-database.

## 11. Handoff và production blockers

[VOID/clone runbook](../operations/rank-seasons-void-and-clone-runbook.md) có API contract, explicit permissions, migration order, backup/dump review/clone guards, continuation verification và recovery commands. [Phase 7 script](../../scripts/verify-rank-seasons-phase7.ps1) mặc định inspect-only, explicit Migrate/Verify/RehearseClone/RecoverRegistryFile và owned ResumeCloneVerification; không có drop/legacy apply/finalize mode. Phase 6 operations runbook được đánh dấu policy đã được Phase 7 thay thế; báo cáo lịch sử không sửa trạng thái cũ.

VOID Admin API có thể hoạt động khi deployment operator cấp đúng permission theo quy trình riêng; không tự grant trong task. Production finalize vẫn **UnavailableSeasonMatchCompletionGate**, không thêm scheduler/finalize API hoặc mở config bypass. Legacy backfill/reconciliation apply vẫn chưa được cấp phép. Deployment dữ liệu thật/writers/DB account permissions/retention/recovery cần review riêng; **REAL_LEGACY_REHEARSAL_VERIFIED=NO**.
