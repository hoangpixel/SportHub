# Rank Seasons Phase 8 — Admin API & lifecycle scheduler

Runtime finalize tiếp tục dùng `UnavailableSeasonMatchCompletionGate`. Scheduler chỉ chuyển UPCOMING → ACTIVE → CLOSING; mặc định **tắt**. VOID vẫn là Admin workflow Phase 7 với `EMPTY_SEASON_VOID_V1`, không phải hành động tự động.

## API và authorization

Mọi endpoint dưới đây yêu cầu JWT hợp lệ, account ACTIVE và current DB permission **MANAGE_RANK_SEASONS**. Không có ADMIN/OWNER/MANAGE_MATCHES fallback. Không tự grant permission cho user thật. Worker dùng source SCHEDULER/ActorUserId=NULL, không tạo JWT hoặc user giả.

| Method | Route | Contract |
| --- | --- | --- |
| POST | `/api/rank-seasons` | Tạo UPCOMING, kiểm tra Sport ACTIVE, unique number/period overlap dưới Sport lock |
| GET | `/api/rank-seasons` | `sportId`, `status`, `category=current|upcoming|history`, `page`, `size` |
| GET | `/api/rank-seasons/{id}` | Season/proof/version/UTC timestamps, VOID audit và paginated lifecycle audit |
| POST | `/api/rank-seasons/{id}/activate` | Dùng enrollment service, proof/enrollment/audit cùng transaction |
| POST | `/api/rank-seasons/{id}/close` | ACTIVE → CLOSING sau EndAt; không finalize/reset |
| GET | `/api/rank-seasons/readiness` | Summary theo Sport; optional sportId/page/size |
| GET | `/api/rank-seasons/{id}/readiness` | Evidence và lifecycle readiness; page/size áp dụng ranks/matches |
| GET | `/api/rank-seasons/scheduler` | Config và last tick của instance hiện tại; không có endpoint bật/chạy tick |
| POST | `/api/rank-seasons/{id}/void` | Giữ nguyên contract Admin VOID Phase 7 |

Create body:

```json
{
  "sportId": 1,
  "seasonNumber": 2,
  "name": "Season 2",
  "startAt": "2027-01-01T00:00:00Z",
  "endAt": "2027-02-01T00:00:00Z"
}
```

StartAt/EndAt phải UTC (gửi suffix Z), start < end; server chuẩn hóa tới microsecond datetime(6). Name trim, 1–150 ký tự. Period half-open `[start,end)`, adjacency hợp lệ; overlap và reuse SeasonNumber xét cả lịch sử CLOSED/VOIDED.

Create mới trả 201/Created; retry cùng Sport/number/name/period trả 200/AlreadyExists với Season hiện hành, không tạo thêm audit. Cùng number nhưng nội dung khác trả 409. Không dùng retry để tái sử dụng một number lịch sử.

Activate/close body: `{ "expectedVersion": 1 }` hoặc `{}`. Nên gửi version từ GET. Thành công trả 200/Transitioned; retry tại target state trả AlreadyActive/AlreadyClosing và Changed=false, không đổi audit/version/timestamps. Nếu lifecycle đã đi xa hơn target, GET lại để xử lý 409; không ép state quay ngược.

401: JWT thiếu/sai, account inactive tại authentication. 403: thiếu/revoked current permission. 400: DTO/page/status/UTC không hợp lệ. 404: Season/Sport không tồn tại. 409: time/state/version/occupied slot/overlap/provenance conflict. Client không truyền actor/source/database/SQL/policy để quyết định quyền hoặc transition.

List `current` nghĩa là ACTIVE/CLOSING; `upcoming` bao gồm UPCOMING quá hạn cần review; `history` là CLOSED/VOIDED. Page dương, size 1–100. Detail audit dùng auditPage/auditSize (mặc định 1/20). Diagnostics giới hạn top findings 100 và phân trang ranks/matches; chỉ trả IDs/evidence cần thiết, không tên/email/password/connection string hoặc audit reason trong readiness.

## Scheduler và UTC

Section cấu hình: `RankSeasons:LifecycleScheduler`.

| Option | Default | Bounds |
| --- | ---: | --- |
| Enabled | false | Bật riêng khi deployment owner cho phép |
| PollIntervalSeconds | 60 | 10–3600 |
| BatchSize | 50 | 1–100 |

Phase 8 không sửa appsettings/environment để bật scheduler. Operator có thể cung cấp section tương ứng hoặc environment names `RankSeasons__LifecycleScheduler__Enabled`, `...__PollIntervalSeconds`, `...__BatchSize` trong một đợt deployment riêng. Worker dùng IOptions tại startup; thay cấu hình cần restart. Không có config/route để mở finalize.

Khi disabled, BackgroundService kết thúc sau log disabled, không tạo DbContext hoặc polling DB. Khi enabled, chạy tick đầu ngay, sau đó PeriodicTimer. Mỗi tick đọc tối đa BatchSize candidate, dùng cursor theo ID và wrap để tránh một nhóm blocker đầu danh sách chiếm mọi lượt. Cursor chỉ phục vụ fairness; state/proof/audit trong MySQL mới quyết định idempotency sau restart.

- UPCOMING: chỉ activate nếu StartAt ≤ server UTC < EndAt; mọi domain/occupied/overlap/legacy/rank/enrollment preconditions phải pass.
- UPCOMING đã tới EndAt: giữ nguyên, `OVERDUE_REQUIRES_REVIEW`; không activate rồi close trong cùng tick.
- ACTIVE đã tới EndAt: lock/re-read, kiểm tra proof/baseline, chuyển CLOSING. Pending Match đã start không ngăn việc đóng nhận Match mới.
- CLOSING/CLOSED/VOIDED không thuộc tập candidate; worker không finalize/VOID/reset, xử lý kết quả hoặc sửa bracket.

Polling không phải hẹn giờ chính xác. Khi queue lớn hoặc đang chờ lock, transition có thể muộn hơn EndAt; Match Start vẫn tự kiểm tra ACTIVE interval và từ chối ngay khi EndAt đã tới. Manual close cũng phải qua EndAt; ending season sớm chưa được thêm.

## Transaction, audit và recovery

Manual API và worker dùng chung `SeasonLifecycleService`: clean UOW, READ COMMITTED, Sport → Season → ranks/enrollment → account/grant (manual) → audit. Activation core được trích từ `SeasonEnrollmentService` và tái dùng cho cả đường cũ lẫn audited transaction; không tạo baseline bằng SQL thủ công.

`RankSeasonLifecycleAudits` lưu previous/new state/version, UTC time, Source MANUAL/SCHEDULER và nullable ActorUserId. CREATE/UPCOMING chỉ MANUAL; system chỉ ACTIVATE/CLOSING. Unique (SeasonId,NewStatus), composite Season/Sport FK và actor FK RESTRICT, CHECK source/transition, insert-parent consistency trigger, UPDATE immutable trigger và EF update/delete guard.

State/enrollment/proof/audit cùng commit hoặc rollback. Authorization được recheck từ DB và khóa grant/account trước commit; không dùng stale JWT claims. Existing transitions trước audit feature không bị backfill khi retry. Audit history có thể chưa có CREATE/ACTIVE entry cho Season được tạo/activate từ các đường domain cũ; không tạo actor giả để lấp khoảng trống đó.

Hai instance hoặc Admin/worker cùng xử lý được serialize bằng DB Sport/Season locks và optimistic version; không dùng semaphore để chống duplicate. Không retry vô hạn trong transaction. Một Season bị blocker/error được ghi nhận và các candidate khác tiếp tục. Cancellation rollback UOW chưa commit; restart quét lại. Nếu response mất sau commit, retry/query state với cùng ID; không reset/version lại hay INSERT audit thay thế.

Chỉ maintenance cleanup fixture dùng privileged DELETE exact IDs; không có API sửa/xóa audit. Application permissions/retention cần review riêng khi rollout như Phase 7.

## Observability và readiness

Structured transition logs: SeasonId/SportId/status/version/source/actor/outcome sau commit. Blocker log giải thích precondition; lỗi DB ghi error type, không connection string/SQL/secret. Meter `SportHub.RankSeasons.Lifecycle` có ticks, transitions, blocked và duration histogram. Global tick error nằm trong error logs; monitor last tick là snapshot của instance, không thay thế centralized logs/metrics.

`GET /scheduler` chỉ phản ánh instance trả response. LastTick tối đa 100 items, có thời điểm UTC/cancelled/outcomes; không dùng dữ liệu đó như global leader/authorization. Kết quả `DUE_FOR_LOCKED_ACTIVATION_RECHECK` hoặc `DUE_FOR_LOCKED_CLOSING_RECHECK` là hint, service luôn đọc lại sau lock.

Readiness tái dùng Phase 6 READ ONLY/REPEATABLE READ transaction. No-data vẫn `NOT_ESTABLISHED_NO_DATA`; missing legacy proof/enrollment không thành CLEAN. Candidate finalize readiness chỉ là thông tin. Output có pagination, nhưng inspector hiện vẫn đọc evidence snapshot đầy đủ trước khi phân trang; đánh giá tải trên deployment lớn và dùng on-demand/per-Sport polling phù hợp.

## Verification và migration

Chỉ target **localhost:3306/sporthub**. Clone Phase 7 không được truy cập/tạo lại/upgrade/overwrite/drop trong Phase 8.

Migration mới **20261116074446_AddRankSeasonLifecycleAudits** chỉ thêm durable audit table/indexes/CHECK/FK/triggers để actor attribution atomic cùng transition; không thêm scheduler persistence/lease hoặc sửa rating. Tổng hiện hành **16 migrations, 25 EF business + 7 supplemental = 32 business tables**. Old migrations và V003–V005 giữ nguyên. Down tự động bị chặn để không xóa audit history; forward recovery phải được review riêng.

```powershell
# Mặc định cũng chỉ inspect nguồn.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase8.ps1 -InspectOnly

# Chỉ khi source vẫn ở intact Phase 7 baseline 15; backup trước DDL.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase8.ps1 -Migrate

# Owned rs_p8_ fixture tests + unit + source-only regression Phase 2–7.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase8.ps1 -Verify

# Thay bằng registry chính xác dưới Phase 8 artifact root.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase8.ps1 -RecoverRegistryFile '.local-database/rank-seasons-phase8/<run>/fixtures.json'
```

Source đã có 16 thì dùng InspectOnly, không replay migration. Schema partial hoặc incoming dependency lạ thì hold/abort, giữ exact registry. Verifier kiểm tra host/database, migrations/model, V003–V005/VOID/lifecycle trigger bodies, before/after row counts/content hashes/schema. Backup SQL/private logs ở gitignored `.local-database`; không commit dumps.

Tests chỉ bật tick trong DI harness và scope exact fixture Sport IDs. Test BackgroundService thật dùng adapter scope của test; app runtime mặc định quét due seasons của configured database khi operator bật. HTTP test host luôn ép disabled để không quét dữ liệu ngoài fixture. Không grant permission cho user thật, TRUNCATE/reset AUTO_INCREMENT hoặc gọi destructive runner của module khác.

## Bàn giao Phase 9

Frontend có thể xây create form, list current/upcoming/history, detail/audit, readiness và manual activate/close/VOID theo permission. Gửi dates UTC Z, dùng version hiện hành, hiển thị Changed/Already…/409 và refresh state khi concurrent transition. Hiển thị rõ CLOSING chờ xử lý, VOIDED không reset, CLOSED có snapshot. Không thêm finalize button hoặc coi candidate readiness là quyền reset. Scheduler monitor không phải nút bật worker.
