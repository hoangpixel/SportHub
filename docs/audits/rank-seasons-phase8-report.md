# Rank Seasons Phase 8 — Season Administration API & Safe Lifecycle Scheduler

Kiểm chứng ngày **2026-11-16**, Asia/Bangkok. Branch **feat/rank-seasons**, baseline **33a18cd0cf11603fb8e40333370be01506a0975e**; working tree ban đầu sạch.

```text
PHASE8_CODE_COMPLETE: YES
MYSQL_TESTED: YES
ADMIN_SEASON_API_VERIFIED: YES
LIFECYCLE_SCHEDULER_VERIFIED: YES
MULTI_INSTANCE_SAFE_VERIFIED: YES
AUTHORIZATION_VERIFIED: YES
FIXTURES_CLEANED: YES
SCHEDULER_ENABLED_BY_DEFAULT: NO
PRODUCTION_FINALIZE_ENABLED: NO
```

Scheduler chỉ UPCOMING → ACTIVE → CLOSING. Không có auto-finalize/VOID/reset/backfill/result/bracket modification. Runtime finalize vẫn `UnavailableSeasonMatchCompletionGate`. **Không truy cập, tạo lại, upgrade, overwrite hoặc xóa clone Phase 7** trong Phase 8. Chưa bật worker trong cấu hình runtime hoặc grant quyền cho tài khoản thật.

## 1. Baseline/source/database

Đã đối chiếu reports Phase 1–7, runbooks Phase 6–7, domain/rules/repository, enrollment, VOID/finalize/diagnostics/Match/registration, migrations và verification/cleanup code hiện hành. Không làm lại các phase trước.

Preflight thực tế: **localhost:3306/sporthub**, MySQL **8.0.46**, **15 migrations**, **24 EF-managed + 7 supplemental = 31 business tables**, tổng **32 tables** gồm history. Mọi business table được quan sát **0 rows**; không suy ra deployment khác cũng trống.

```text
Baseline log: .local-database/rank-seasons-phase7/validation-20261116-143758-571.log
Baseline evidence: .local-database/rank-seasons-phase7/20261116-073825_146b41591be146dc81435bcd6a247399/
Phase 8 preflight: .local-database/rank-seasons-phase8/validation-20261116-150530-067.log
```

Không sửa secrets/appsettings/package versions cũ, không commit/push/merge/rebase/reset. Không DROP/TRUNCATE/reset AUTO_INCREMENT hoặc chạy destructive runner của module khác. Toàn bộ thao tác DB/fixtures/regressions chỉ trên sporthub; clone không được dùng làm target test hay inspection.

## 2. Admin API

Mở rộng controller Phase 7, giữ VOID route và response detail tương thích; dùng permission **MANAGE_RANK_SEASONS** hiện có.

| Method | Route | Hành vi |
| --- | --- | --- |
| POST | `/api/rank-seasons` | Create UPCOMING với Sport/number/name/UTC period; unique/overlap validation dưới barrier |
| GET | `/api/rank-seasons` | sportId/status/category=current,upcoming,history; page/size |
| GET | `/api/rank-seasons/{id}` | Name/state/period/proof/sequence/version/ClosedAt/VoidedAt, VOID audit và paginated lifecycle audit |
| POST | `/api/rank-seasons/{id}/activate` | Atomic activation/enrollment/proof bằng core enrollment hiện có |
| POST | `/api/rank-seasons/{id}/close` | ACTIVE → CLOSING khi EndAt đã tới; không CLOSED/reset |
| GET | `/api/rank-seasons/readiness` | Paginated Sport summaries, optional sportId |
| GET | `/api/rank-seasons/{id}/readiness` | Lifecycle/evidence/findings/candidate gate cùng paginated ranks/matches |
| GET | `/api/rank-seasons/scheduler` | Config và last-tick của instance; không có mutation/toggle/tick endpoint |
| POST | `/api/rank-seasons/{id}/void` | Giữ contract Admin VOID V1 Phase 7 |

Create trả 201/Created; retry cùng Sport/number/name/period trả 200/AlreadyExists, không tạo lại Season/audit. Khác nội dung nhưng number/period conflict trả 409. Name trim 1–150; dates phải UTC Z và được chuẩn hóa datetime(6), StartAt < EndAt. Number/temporal checks giữ lịch sử CLOSED/VOIDED, không reuse hoặc thay period để vượt overlap.

Activate/close nhận optional ExpectedVersion. Retry khi đang target state trả AlreadyActive/AlreadyClosing, Changed=false, cùng state/version/audit. State đã tiến xa hơn target hoặc stale version không hợp lệ trả 409, client GET lại; không chuyển ngược. Current category là ACTIVE/CLOSING; upcoming bao gồm UPCOMING overdue; history gồm CLOSED/VOIDED.

Pagination size 1–100; detail audit mặc định 1/20, readiness capped 100 top findings và paginated ranks/matches. Client không truyền tên database, SQL, actor hoặc worker source để quyết định transition. Không thêm frontend/API finalize.

## 3. Authorization

JWT hợp lệ + current ACTIVE account + current DB permission. Giữ `CurrentAccountJwtEvents` refresh claims từ DB; MANAGE_RANK_SEASONS không có ADMIN/OWNER/MANAGE_MATCHES fallback. Service recheck grant/account trong transaction, giữ shared locks trước audit/commit để phối hợp revocation. Không auto-grant permission mới hoặc thay seeder/role defaults.

Manual audit lấy ActorUserId từ valid NameIdentifier; không fallback 0. Worker là trusted internal source **SCHEDULER / ActorUserId=NULL**, không mint JWT hoặc dùng user thật giả làm system.

HTTP integration qua Kestrel/JwtBearer/current-account events/controller/MySQL xác minh:

- Anonymous/invalid JWT: 401; ordinary user kể cả forged OWNER/permission snapshot: 403.
- Inactive actor: 401; revoked permission sau khi đã cấp JWT: 403.
- Admin create/list/get/readiness/monitor/activate/close thành công.
- Early close/backward activation: 409; oversize page: 400.
- GET trả CLOSING và đúng lifecycle audit; readiness không xuất password hash/email fixture.

Test host dùng key riêng trong process và ép worker disabled; không chạy production startup seed hoặc grant quyền cho real users. Existing VOID auth/retry tests Phase 7 vẫn pass.

## 4. Shared transaction và enrollment proof

`SeasonLifecycleService` điều phối clean independent READ COMMITTED UOW: Sport lock → lock/re-read Season → ranks/enrollment → manual account/grant locks → audit. Create cũng khóa Sport rồi dùng `RankSeasonRules.ValidateNewSeason` và uniqueness hiện hữu.

Core activation được trích thành internal `SeasonEnrollmentService.ActivateLockedAsync`; đường public cũ vẫn mở transaction/barrier rồi gọi cùng core. Admin/worker gọi core trong transaction có audit; không tạo enrollment bằng SQL hoặc sao chép thuật toán baseline.

Core kiểm tra interval, expected version, occupied slot, Sport ACTIVE, overlapping periods, rank/tier/counters và legacy/unbound evidence. WALKOVER chỉ được bỏ qua như non-rating khi audit/frozen roster hợp lệ; partial/unexplained metadata không tự thành CLEAN. Enrollment và marker hoàn thành activation được flush trong cùng UOW; audit failure/cancellation rollback cả proof/state/enrollment. Không sửa rating/counters.

CLOSING chỉ sau EndAt, proof/enrollment integrity hợp lệ, không unbound legacy conflict. Pending bound Match hợp lệ không ngăn transition; Start mới bị từ chối, result của Match đã Start vẫn hoàn tất qua service cũ. Candidate/finalize/VOID services không được gọi từ scheduler.

## 5. Durable lifecycle audit và migration

Thêm audit table để actor/source attribution **atomic cùng state**, tránh chỉ dựa vào log sau commit. Đây là lý do cần migration audit, không phải schema cho polling/leader lease.

Migration mới **20261116074446_AddRankSeasonLifecycleAudits** chỉ thêm `RankSeasonLifecycleAudits`/indexes/checks/FKs và hai protective triggers. Tổng sau migration **16 EF migrations**, **25 EF business + 7 supplemental = 32 business tables**, tổng **33 tables**.

Audit: Id, SeasonId/SportId, PreviousStatus/NewStatus, PreviousVersion/NewVersion, Source, nullable ActorUserId, OccurredAt UTC datetime(6). Unique (SeasonId,NewStatus); composite Season/Sport FK và Actor FK RESTRICT. CHECK giới hạn CREATE → UPCOMING (manual), UPCOMING → ACTIVE, ACTIVE → CLOSING; scheduler không có actor ID và không được CREATE. INSERT trigger đối chiếu parent state/version/proof/time/EndAt; UPDATE trigger và EF Modified/Deleted guard giữ append-only workflow.

Privileged exact-ID SQL DELETE chỉ dùng cleanup fixture; không có audit update/delete API. Đây không phải bảo vệ tuyệt đối trước DBA; maintenance/application permissions và retention vẫn cần rollout review. Existing transitions từ đường domain trước feature không bị backfill audit hoặc giả lập actor khi retry.

Up được review bằng migration operations/generated SQL; không ALTER Match/Tournament/ranks, backfill, delete/reset dữ liệu hoặc sửa migration history. Down cố ý fail trước DDL để không discard history; cần separately reviewed forward recovery. Các migration cũ và V003/V004/V005 giữ nguyên.

Source-only backup trước DDL đã thực thi, gồm cả trường hợp source trống:

```text
Migration log: .local-database/rank-seasons-phase8/validation-20261116-150714-268.log
Evidence: .local-database/rank-seasons-phase8/20261116-080719_9f0633c855f640119fa769b54a89a4f9/migration-verified.json
Backup bytes: 76052
Backup SHA256: 2477CC279807A20E3C8EEE744F8FE5E6CBBB1D82E0E77A29904A4D21A241D2C7
Migration SQL SHA256: EBA48DB038DBAFBBF07E8762E99AC9F4629E29B19D212FB75054905FDFD1147A
```

Before/after content hashes xác minh existing business content không đổi, chỉ history/schema thêm đúng Phase 8 và audit table ban đầu rỗng. Không truy cập clone. Không pending EF model changes; physical FK/CHECK/unique/update-immutability tests pass (1452/3819/1062/1644).

## 6. Scheduler architecture/interval/UTC

`SeasonLifecycleWorker : BackgroundService` gọi `ISeasonLifecycleTickRunner`; implementation `SeasonLifecycleTickService` dùng scope/context mới cho đọc candidate và mỗi command. Khi disabled, worker log disabled rồi kết thúc, không polling/tạo DB scope. Tick disabled cũng không tạo scope; unit test dùng scope factory ném lỗi nếu bị gọi, MySQL test dùng command interceptor xác nhận 0 SQL calls.

Options section **RankSeasons:LifecycleScheduler**: Enabled=false, PollIntervalSeconds=60 (10–3600), BatchSize=50 (1–100), validate on start. Không sửa appsettings/env để bật worker. IOptions được capture lúc startup, cần restart để áp dụng cấu hình deployment mới. Worker enabled chạy tick đầu ngay rồi PeriodicTimer; chỉ test harness bật với scope fixture.

Candidate: UPCOMING StartAt ≤ server UTC, hoặc ACTIVE EndAt ≤ server UTC. Round-robin cursor theo ID với wrap giới hạn batch và tránh blocker đầu danh sách gây starvation; cursor chỉ fairness, không đóng vai trò lock/ledger. Mỗi candidate tối đa một action trong tick.

- UPCOMING trước EndAt: gọi locked activation core.
- UPCOMING đã tới EndAt: **OVERDUE_REQUIRES_REVIEW**, giữ state/proof/enrollment nguyên; không activate/close cùng tick.
- ACTIVE đến EndAt: locked validation rồi CLOSING.
- CLOSING/CLOSED/VOIDED: không candidate, không có tự động finalize/VOID/reset/legacy apply.

Polling có độ trễ theo queue/lock; không tuyên bố đúng thời điểm wall-clock từng microsecond. Existing Match Start tự check ACTIVE interval nên EndAt đã tới thì không start mới dù status chờ worker chuyển. Runtime TimeProvider.System là UTC; request không truyền now. Clock injection chỉ ở verification để kiểm thử boundaries; test in-flight Match dùng real UTC và một period fixture được rút ngắn có kiểm soát.

## 7. Multi-instance/idempotency/recovery

Không dùng static lock/semaphore làm duplicate protection. Sport/Season row locks + optimistic version + unique audit quyết định winner. Hai instance cùng đọc UPCOMING và đợi DB barrier thực tế: đúng một activation/audit/enrollment; request còn lại đọc target state và không ghi lại. Admin/worker cùng race cũng giữ đúng một audit với attribution của winner.

Cancelled UOW rollback bằng CancellationToken.None, clear tracker; restart quét database và retry UPCOMING chưa commit. Trước COMMIT fault rollback state/proof/enrollment/audit. Fault sau COMMIT mô phỏng response mất, retry trả AlreadyActive không duplicate audit/version. Không auto-fix dữ liệu hoặc retry vô hạn trong transaction.

Error/blocker ở từng Season được ghi lại và các Sport khác tiếp tục; global tick error được log, worker chờ polling tiếp theo. Shutdown cancellation dừng loop/PeriodTimer. Test BackgroundService thật start/stop, tick đi qua database bằng adapter test chỉ chứa Sport fixture; không chạy global worker lên data ngoài fixture.

## 8. Readiness/observability

Admin readiness tái dùng Phase 6 server-enforced READ ONLY/REPEATABLE READ snapshot. Missing proof/enrollment, overlapping legacy schedule, unbound legacy Match và no-data đều được giữ đúng trạng thái/blocker; không repair để activation thành công. `NOT_ESTABLISHED_NO_DATA` không chứng minh một deployment khác không có legacy.

Lifecycle hints WAITING_FOR_START, DUE_FOR_LOCKED_ACTIVATION_RECHECK, OVERDUE_REQUIRES_REVIEW, DUE_FOR_LOCKED_CLOSING_RECHECK, CLOSING_REQUIRES_ADMIN_REVIEW và TERMINAL không cấp quyền transition. Finalize candidate readiness vẫn chỉ thông tin; `ProductionFinalizeEnabled=false`.

Transition logs sau commit có SeasonId/SportId/status/version/source/actor/outcome; blocker warning và error type không lộ SQL/connection string. Meter **SportHub.RankSeasons.Lifecycle**: ticks, transitions, blocked counters và duration histogram. Monitor giữ last tick bounded theo instance ID, UTC times/cancelled/items; không thay thế centralized error logs/metrics hoặc global deployment status.

Readiness HTTP có response pagination/caps nhưng inspector hiện đọc snapshot evidence đầy đủ trước khi cắt trang; cần đánh giá tải trên deployment lớn và tránh polling toàn database quá thường xuyên. Không biến dry-run/diagnostics thành writer.

## 9. MySQL Phase 8 results

**18/18 nhóm PASS, 71 explicit assertions, 0 failures**, trên localhost:3306/sporthub với rs_p8_ exact-ID fixtures. Nhóm R yêu cầu regression Phase 2–7 chạy qua script sau suite, được báo riêng dưới đây; nhóm S bổ sung physical audit constraints.

| Nhóm | Nội dung | Assertions |
| --- | --- | ---: |
| A | Create, unique number/overlap, idempotent retry, manual audit | 5 |
| B | List/get/filter/pagination, reads giữ nguyên rank | 4 |
| C | Manual activation/proof/enrollment/audit atomic, retry | 3 |
| D | Manual CLOSING/end/version/retry | 4 |
| E | StartAt boundary, system actor NULL, hosted worker thật start/stop | 4 |
| F | ACTIVE → CLOSING tại EndAt | 1 |
| G | Overdue UPCOMING giữ nguyên, review outcome | 1 |
| H | Disabled 0 SQL, state không đổi | 1 |
| I | Hai scheduler contexts/instances dưới Sport DB lock | 2 |
| J | Admin và scheduler cùng transition | 1 |
| K | Bound pending vẫn close, in-flight result thành công, Start mới bị chặn | 4 |
| L | Không auto-finalize/VOID/reset, default completion gate false | 2 |
| M | Missing proof/enrollment, overlap/unbound legacy, no-data readiness | 6 |
| N | Failed Sport không ngăn Sport khác | 1 |
| O | Cancellation rollback, restart, precommit fault, lost commit response retry | 7 |
| P | Real HTTP JWT/permission/revocation/API/readiness/monitor | 16 |
| Q | Historical VOID/CLOSED compatibility | 5 |
| S | Physical FK/CHECK/unique/immutable audit enforcement | 4 |

Test K chỉ rút ngắn EndAt của owned fixture sau Start, giữ StartedAt < EndAt và chờ real UTC boundary; không sửa period/data legacy thật. CLOSED history được seed bằng existing candidate finalize engine trên fixture để kiểm tra read compatibility, không mở runtime finalize.

Full run:

```text
Command: powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase8.ps1 -Verify
Log: .local-database/rank-seasons-phase8/validation-20261116-151504-170.log
Results: .local-database/rank-seasons-phase8/20261116-081520_2f53f221feaa480abb54380a97dc63f2/results.json
Prefix: rs_p8_036befbb45fd48689e18f29d853ebf43
```

## 10. Restore/build/xUnit/regressions

Official solution restore thành công; Release solution build **0 warnings/errors**. Backend xUnit **208 passed / 1 skipped / 0 failed**, tăng 13 meaningful cases từ 195, không xóa/skip test cũ. Skip vẫn là legacy external-DB Module2MySqlTests; không bật SPORTHUB_TEST_MYSQL hoặc chạy destructive module runner. Unit InMemory chỉ cho pure options/identity/EF guards, không làm bằng chứng MySQL locks/FKs/transactions.

EF pending model changes: **none**. Schema/trigger bodies V003–V005, activation/enrollment/VOID/lifecycle constraints được verify thật. Fingerprint trước/sau full fixture suite không đổi:

```text
614ED718655EE16B80D788047679055CC1ABAF9B2938165D3060F4938E1974C8
```

R — regression source-only, không đụng clone:

| Phase | Pass | Results artifact |
| --- | ---: | --- |
| 7 | 12/12 | .local-database/rank-seasons-phase7/20261116-081545_45d4af56315f4243b3343ec5f12b21fe/source-fixtures/results.json |
| 6 | 16/16 | .local-database/rank-seasons-phase6/20261116-081705_277fa0ee76914ccaa6830a1611d9f897/results.json |
| 5 | 17/17 | .local-database/rank-seasons-phase5/20261116-081745_4cb54b15c1bb4d498fabfda7a7896d82/results.json |
| 4 | 7/7 | .local-database/rank-seasons-phase4/20261116-081830_cb306aa7fd424dacb4e707d886489695/results.json |
| 3 | 7/7 | .local-database/rank-seasons-phase3/20261116-081920_75fd81ab1c374858826f2efeea27dd84/results.json |
| 2 | 7/7 | .local-database/rank-seasons-phase2/20261116-081933_a04730a2fe4b4ba292fa053b4ee84e78/results.json |

Shared inspection được cập nhật đúng lineage 16/new audit table; source-only target guard giữ nguyên. Existing schema SQL/migrations, Team Elo V1, snapshots/receipts/frozen roster, VOID policy và default finalize gate không bị thay thế. Activation core shared đã đi qua regression cũ.

## 11. Cleanup/recovery

Journal source-only prefix rs_p8_, 90 Users, 55 Sports, 57 Seasons và **25 lifecycle audit IDs** (gồm IDs có thể đã rollback). Service-created Season/audit IDs được journal trước commit; scheduler audit ownership kiểm tra owned Season/Sport với system actor NULL. Không coi mọi recorded ID còn tồn tại.

Cleanup validate prefix/identity, incoming composite FKs và unknown dependencies rồi xóa exact IDs đúng FK order, gồm lifecycle/VOID audits trước parent cleanup. Không wildcard/shared-Sport DELETE, không TRUNCATE/drop/reset AUTO_INCREMENT hoặc disable triggers. Unknown dependency sẽ abort và giữ registry.

Sau Phase 8, mọi regression và recovery, **32 business tables trở lại 0 rows**, EF history **16**. Không có real user permission grant hoặc rating reset ngoài owned Match fixtures. Recovery idempotent trên exact registry đã cleaned pass:

```text
.local-database/rank-seasons-phase8/validation-20261116-152351-511.log
.local-database/rank-seasons-phase8/20261116-082355_45772328c7dc4f33a77404941b227536/recovery.json
```

Đây là recovery sau cleanup cùng các transaction fault/retry fixtures, không tuyên bố mô phỏng mọi tình huống mất máy/commit-response của production. Private SQL backups/logs/registries được gitignore. Không truy cập clone để xác minh lại trong Phase 8; baseline clone Phase 7 chỉ là bối cảnh lịch sử.

## 12. Handoff, operational limits và Phase 9

Final checks: `git diff --check` sạch, new text files không trailing whitespace, documentation links hợp lệ. HEAD vẫn đúng baseline; old migrations, versioned SQL và settings không đổi.

[Admin/scheduler runbook](../operations/rank-seasons-admin-and-scheduler-runbook.md) cung cấp routes/body/status/pagination, UTC/options, worker operations, migration/recovery và frontend handoff. [Verification script](../../scripts/verify-rank-seasons-phase8.ps1) mặc định InspectOnly; explicit Verify/RecoverRegistryFile và Migrate chỉ dành cho audit schema cần thiết. Không clone/finalize/VOID/backfill mode.

Phase 9 có thể xây create form, current/upcoming/history lists, detail/audit/readiness, manual activate/close/VOID theo permission. Gửi UTC Z, expectedVersion, xử lý Already…/409 bằng refresh; phân biệt CLOSING với CLOSED/VOIDED, scheduler monitoring theo instance. Không tạo finalize/reset button từ candidate readiness hoặc UI toggle scheduler trong phạm vi Phase 8.

Production rollout còn cần operator review quyền thật/DB accounts, legacy dữ liệu/writers, observability capacity và quyết định bật worker bằng cấu hình phù hợp. Không suy rộng local empty + synthetic tests thành production legacy readiness. Không triển khai frontend, notifications, payment/booking hoặc bracket type mới. **SCHEDULER_ENABLED_BY_DEFAULT=NO; PRODUCTION_FINALIZE_ENABLED=NO.**
