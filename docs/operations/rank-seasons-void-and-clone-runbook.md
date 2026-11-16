# Rank Seasons Phase 7 — Admin VOID & clone rehearsal

Phase 8 bổ sung Admin lifecycle API, audit riêng và scheduler mặc định tắt; xem [Admin/scheduler runbook](rank-seasons-admin-and-scheduler-runbook.md). Source đã lên migration audit Phase 8; clone Phase 7 được giữ nguyên và không được truy cập/upgrade trong Phase 8. Không chạy lại restore hoặc dùng clone lịch sử với schema runtime mới mà chưa có scope được duyệt riêng.

Chính sách đã được người dùng phê duyệt: **EMPTY_SEASON_VOID_V1 = VOID_WITHOUT_ELO_RESET**. VOID là lifecycle riêng, không gọi finalize/reset. Runtime finalize thông thường tiếp tục dùng `UnavailableSeasonMatchCompletionGate`.

## 1. Contract trước khi Admin VOID

Chỉ xét **CLOSING → VOIDED**, sau `EndAt` theo UTC của server. Cần activation proof hợp lệ, đủ enrollment và rank baseline, không snapshots, `ResultSequence=0`, không started/bound ranked activity hoặc unbound legacy chưa giải thích.

| Case | Điều kiện | Xử lý |
| --- | --- | --- |
| A | Có enrollment, rank/counters vẫn đúng baseline; không ranked Match đã bắt đầu | Có thể VOID sau locked validation |
| B | Không rank/enrollment và không ranked activity; activation đã hoàn tất dù zero ranks | Có thể VOID; thiếu proof vẫn reject |
| C | Chỉ WALKOVER trước start, audit/frozen roster hợp lệ; không receipts | Có thể VOID; chỉ quan sát theo Sport/time, không gán WALKOVER vào Season |
| D | Ranked pending hoặc unbound legacy activity | Reject; giải quyết qua workflow Match được phép |
| E | FORFEIT sau start, có binding/no-rating receipts | Reject VOID; đây là ranked activity |
| NORMAL/DRAW | Có started Match, sequence, receipts hoặc counter/rating phát sinh | Reject VOID |

UPCOMING/ACTIVE/CLOSED không được VOID trực tiếp. VOIDED terminal; không chuyển lại ACTIVE/CLOSING/CLOSED. Kết thúc sớm chưa được duyệt.

Khi VOID, giữ nguyên RatingPoints, RankTier, cumulative counters và UpdatedAt của rank; giữ enrollment, SeasonNumber, period, tournament và Match/WALKOVER history. Không tạo UserSeasonRankResult, không tính NextSeasonInitialRating, không dựng receipts.

## 2. Quyền và API

Permission: **MANAGE_RANK_SEASONS**. JWT phải hợp lệ; current account phải ACTIVE. `CurrentAccountJwtEvents` thay role/permission claims cũ bằng dữ liệu DB hiện hành; service kiểm tra lại permission trong transaction. ADMIN/OWNER/MANAGE_MATCHES không phải fallback cho quyền này.

Permission catalog được khai báo trong source. Seeder không tự grant quyền VOID, kể cả khi tạo ADMIN role mới. Phase 7 không cấp quyền cho tài khoản thật. Owner deployment cần review actor/role và cấp quyền theo quy trình quản trị riêng trước khi sử dụng; không gọi SQL grant từ verifier.

```http
POST /api/rank-seasons/{seasonId}/void
Authorization: Bearer <current valid JWT>
Content-Type: application/json

{"reason":"Lý do quản trị đã được review"}
```

Reason bắt buộc, trim, 1–500 ký tự. Actor lấy duy nhất từ `ClaimTypes.NameIdentifier` hợp lệ; body không cấp actor/role/permission/clock/policy. Không có fallback UserId. Không gửi secrets hoặc PII không cần thiết trong reason.

| Kết quả | HTTP/code |
| --- | --- |
| JWT thiếu/sai/inactive account tại authentication | 401 |
| Thiếu permission hiện hành | 403 |
| Reason không hợp lệ | 400 |
| Season không tồn tại | 404 / NotFound |
| State/time/evidence không đủ | 409 / InvalidState, SeasonNotEnded, MissingActivationProof, BoundMatchPreventsVoid, UnboundLegacyOrPendingActivity, EnrollmentRatingOrCounterMismatch… |
| Commit mới | 200 / Voided, audit ID, VoidedAt, Version |
| Retry Season đã VOIDED với audit nhất quán | 200 / AlreadyVoided, cùng audit/time/version |
| VOIDED thiếu/sai audit | 409 / IntegrityConflict; không tạo audit thay thế |

Idempotency dùng unique SeasonId và terminal state; không cần client idempotency key. Retry khác reason/actor không sửa decision đầu tiên. Nếu commit response không rõ, retry cùng SeasonId bằng actor còn permission.

`GET /api/rank-seasons/{seasonId}` dùng cùng permission và current-DB check, trả status/time/version cùng audit cho Admin. Reason chỉ xuất qua read API có quyền; diagnostics công khai trong artifact không xuất reason, email/name hoặc credentials.

## 3. Transaction và audit

Service dùng clean unit of work, resolve Sport chỉ để định tuyến, READ COMMITTED, Sport lock rồi lock/re-read Season. Evidence đọc lại trực tiếp trong transaction; không nhận readiness JSON làm đầu vào. Relevant Match rows được khóa theo ID; ranks theo UserId; account/grant rows được khóa trước khi ghi audit. Writers hiện hữu tiếp tục đi qua Sport barrier.

Sau khi chứng minh empty:

1. Tính SHA256 fingerprint của evidence tại decision, gồm Season/version, baseline/rank và WALKOVER observations.
2. INSERT `RankSeasonVoidAudits` với actor/reason/UTC/classification/policy/previous version.
3. Chuyển Season VOIDED, VoidedAt, Version+1; ClosedAt vẫn NULL.
4. Commit một lần. Lỗi ở bất kỳ bước trước commit rollback cả audit/status; không đụng Elo/counters.

Audit có unique SeasonId; composite FK SeasonId/SportId tới Season, actor FK tới Users, RESTRICT. CHECK bảo vệ policy/classification/reason/time/fingerprint; trigger chặn UPDATE audit. Trigger parent yêu cầu matching decision khi chuyển VOIDED; VOIDED không được UPDATE hoặc tạo trực tiếp qua INSERT. Snapshot INSERT cho VOIDED bị từ chối. EF chặn cả audit Modified và Deleted; không có update/delete audit API.

Privileged SQL maintenance vẫn có khả năng DELETE như cleanup fixture của các phase trước. DELETE audit không cho phép reinsert trên parent VOIDED; diagnostics phát hiện missing audit và retry trả IntegrityConflict. Không dùng quyền maintenance đó cho application workflows; review DB permissions riêng khi rollout. Không tự disable triggers, sửa migration history hoặc delete/reinsert decision để sửa lỗi.

## 4. Season tiếp theo và diagnostics

VOIDED giải phóng `OccupiedSportId` vì generated column chỉ chiếm slot ACTIVE/CLOSING. SeasonNumber lịch sử vẫn unique; half-open temporal overlap check vẫn xét cả VOIDED. Tạo Season mới với number/period mới hợp lệ; activation capture điểm/counters hiện hành.

Ví dụ đã kiểm thử: 600 Elo, 30 ranked matches trước mùa rỗng → sau VOID vẫn 600/30 → Season sau capture InitialRating=600 và BaselineRankedMatches=30. Enrollment VOIDED còn nguyên, không có phantom snapshot/reset.

Diagnostics dùng `VOIDED_WITHOUT_RESET` và `VOID_AUDIT_MISMATCH`; VOIDED được đọc từ audit và retained enrollment baseline, không cần CLOSED achievement snapshot. Live ranks sau terminal VOID dùng baseline không reset để đối chiếu. Khi có Season ACTIVE tiếp theo, lịch sử VOID vẫn độc lập với live rank mới. CLOSED vẫn dùng immutable snapshots đúng contract cũ.

Readiness ghi policy đã duyệt, nhưng không tự áp dụng VOID hoặc mở production finalize. Reconciliation legacy vẫn chỉ đọc/dry-run. Template approval cho legacy apply chưa được duyệt không phải quyền gọi VOID.

## 5. Migration và các mode vận hành

Migration mới: **20261116060712_AddRankSeasonVoidLifecycle**, tổng **15 migrations / 24 EF business + 7 supplemental = 31 business tables**. V003–V005 không replay hoặc sửa; snapshot/enrollment/result-sequence triggers cũ giữ nguyên.

Migration thêm VoidedAt/audit/constraints/triggers và thay status CHECK nhận VOIDED; không backfill data/rating/counters. Generated occupied slot không cần đổi biểu thức. `Down` cố ý fail trước mọi DDL để không xóa audit/VOID history; recovery/downgrade cần kế hoạch forward được review riêng.

Từ repository root:

```powershell
# Mặc định hoặc -InspectOnly: đọc, không migration/fixture/clone mutation.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase7.ps1 -InspectOnly

# Chỉ khi source ở baseline 14 và clone ĐÚNG TÊN CHƯA TỒN TẠI.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase7.ps1 -RehearseClone

# Chỉ sau clone proof pass và source cut-off vẫn khớp; backup trước source DDL.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase7.ps1 -Migrate

# Explicit source fixture tests + xUnit + Phase 2–6 regression.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase7.ps1 -Verify

# Exact registry: có thể là source hoặc clone, nhưng target phải khớp registry.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase7.ps1 -RecoverRegistryFile '.local-database/rank-seasons-phase7/<run>/source-fixtures/fixtures.json'
```

Không chạy -Migrate lại trên source đã có 15 migrations; dùng InspectOnly. Schema partial/incompatible được hold, không tự replay DDL. Migrate so SQL với script đã rehearsal **trước** khi chạy; source/clone schema phải khớp sau migration, pre-existing business content phải được giữ nguyên.

## 6. Clone rehearsal được cho phép

Nguồn duy nhất: **localhost:3306/sporthub**. Clone duy nhất: **localhost:3306/sporthub_rs_phase7_clone**. Clone adapter xây connection bằng `MySqlConnectionStringBuilder` sau source validation, xác nhận `SELECT DATABASE()`; không dùng string replacement của connection và không sửa source-only guard của verifier cũ.

Quyền chỉ bao gồm create-if-absent và restore vào clone đó. Không overwrite clone có sẵn, không DROP clone trước/sau test, không restore vào nguồn hoặc chạm sporthub_db/sporthub_integrated/database khác. Không GRANT thêm quyền toàn server; dùng quyền hiện có và báo blocker nếu thiếu CREATE/restore.

Pipeline thực tế:

1. Preflight source/version/migration/table inventory/content/schema; quan sát active non-Sleep source sessions. Source đang thay đổi cần coordinated cut-off riêng, không đoán tính nhất quán từ row count.
2. Kiểm tra clone chưa tồn tại. Có clone thì dừng restore; không dùng IF NOT EXISTS để lặng lẽ tái sử dụng database của người khác.
3. Mysqldump source single-transaction, routines/triggers/events metadata; password chỉ nằm ở child-process environment, không command line/log. Giữ backup gốc riêng, bytes/SHA256/cut-off.
4. Review dump: cấm CREATE/DROP DATABASE, USE và database-qualified names; routines/events cần review riêng nếu xuất hiện. Unqualified DROP TABLE trong dump chỉ được dùng trên clone mới trống. Bản transformed chỉ bỏ DEFINER clauses để dùng current restore principal; giữ original/hash riêng. Không sửa backup gốc.
5. Xác nhận clone vẫn absent, CREATE literal exact name không IF NOT EXISTS, ghi creation evidence. Mở explicit clone connection và xác nhận database đích trước restore.
6. `mysql --database=sporthub_rs_phase7_clone` restore file đã review; giữ command đã sanitize, actual exit code và transformed SHA256. Không force qua SQL errors.
7. So **baseline 14 migrations**, tables/row counts, content hash của từng row/từng table, FK/check/index/trigger metadata. Hash nội dung xử lý NULL/type/binary/date và sorted row hashes; không xuất giá trị PII.
8. Apply migration Phase 7 trên clone, kiểm chứng schema và MySQL VOID/API/concurrency tests; chạy synthetic legacy diagnostics/dry-run. Cleanup exact IDs, giữ clone schema.
9. Chứng minh source vẫn đúng content/migration/raw schema cut-off trước khi cho Migrate source. Sau source migration, chỉ history/schema change Phase 7 được phép; business content không đổi.

Raw schema fingerprints được lưu. `mysqldump --result-file` trên Windows/restore binary mode có thể đổi CR/LF trong trigger bodies; pipeline so thêm fingerprint chỉ chuẩn hóa CR/LF, giữ nguyên toàn bộ nội dung metadata còn lại. Khác biệt raw không bị xóa khỏi audit. Canonical hash hoặc content khác thì hold, không tự coi là tương đương.

Nếu restore thành công nhưng test/verification dừng, clone vẫn giữ nguyên. Chỉ với artifact của **chính run đã tạo clone**, có restore exit 0 và checksum gốc/reviewed đúng, có thể tiếp tục verification mà không restore lại:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase7.ps1 -ResumeCloneVerification '.local-database/rank-seasons-phase7/<original-rehearsal-run>'
```

Resume kiểm tra source cut-off còn nguyên, clone baseline tương đương nếu chưa upgrade hoặc schema 15 đầy đủ nếu đã upgrade. Không replay partial migration, không create/drop/restore clone. Đây là continuation của rehearsal trước source migration; sau source đã lên 15, cut-off 14 không còn khớp và mode này từ chối.

Đối chiếu source/clone chỉ đọc sau migration:

```powershell
dotnet run --project tests/SportHub.RankSeasons.Phase7.Verify/SportHub.RankSeasons.Phase7.Verify.csproj -c Release --no-build -- --compare-clone
```

Clone hiện được giữ lại. Một rehearsal khác cần tên/phạm vi được duyệt riêng; không tự chọn tên mới hoặc xóa clone cũ.

## 7. Evidence, cleanup và giới hạn kết luận

Artifacts nằm ở `.local-database/rank-seasons-phase7/<UTC>_<guid>/`, không commit SQL dumps hoặc private fixture logs. Giữ source-before/after, dump-review, clone-created, restore-process, restored-baseline-verified, migration SQL, clone-rehearsal-verified, source-migration-verified, per-case results, diagnostics/dry-run và registries.

Source/clone fixtures có prefix rs_p7_ và registry riêng ghi Database; nested synthetic suite cũng có prefix riêng. Journal IDs trước commit, validate parent identity/incoming composite FKs, cleanup đúng FK order. Có thể DELETE exact owned audit bằng maintenance SQL chỉ trong cleanup; không thực hiện trên audit thật. Unknown dependency hoặc target mismatch thì abort, giữ artifact. Không TRUNCATE/reset AUTO_INCREMENT/drop database.

Unit InMemory chỉ chứng minh pure rules/EF guards. Bằng chứng transaction/lock/FK/CHECK/trigger/HTTP đến từ MySQL thật. Một số Season fixture dùng injected UTC clock để đi qua EndAt mà không chờ 30 ngày; runtime dùng TimeProvider.System. HTTP test dùng Season fixture đã hết hạn và UTC thật, JWT key sinh riêng trong process, không dùng/sửa secret thật và không chạy production seed.

`CLONE_RESTORE_VERIFIED=YES` chỉ khi restore và kiểm chứng thật pass. `REAL_LEGACY_REHEARSAL_VERIFIED=NO` nếu nguồn trống và chỉ synthetic fixtures; không suy rộng sang production legacy. VOID policy được duyệt không có nghĩa production finalize được phép. Gate thường, scheduler, legacy backfill và reset rating không được mở bởi bất kỳ mode nào ở đây.
