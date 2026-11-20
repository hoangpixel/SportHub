# Rank Seasons — Controlled finalization và vận hành

## Trạng thái áp dụng

Production giữ **Finalize Unavailable**, **Scheduler Disabled**. Phase 15 bổ sung activation chỉ cho Development trên database E2E đã được phê duyệt, với danh sách Season ID tường minh. Candidate evidence hợp lệ không cấp quyền bật production. Không có header hoặc query để mở finalize. Bật production cần một đợt review/thay đổi policy riêng, sau các điều kiện bên dưới; tài liệu này không cấp quyền triển khai đó.

Engine dùng chung `RankSeasonFinalizeService`; preview dùng `SeasonFinalizationInspector` và candidate gate thật. Không chạy một engine phụ hoặc sửa Elo bằng SQL. Team Elo V1, enrollment/baseline, immutable CLOSED snapshots và VOID giữ nguyên.

## Contract và quyền

| Yêu cầu | Quyền | Kết quả |
|---|---|---|
| GET `/api/rank-seasons/{id}/finalize-preview?page=1&size=20` | `MANAGE_RANK_SEASONS` | Read-only snapshot; metadata/version, counts, blockers, projections, fingerprint, capture UTC |
| POST `/api/rank-seasons/{id}/finalize` | `FINALIZE_RANK_SEASONS` | Production hiện trả 503 `PRODUCTION_FINALIZE_UNAVAILABLE` cho actor có quyền; không mutation |

JWT phải hợp lệ; account hiện tại ACTIVE và permission hiện tại trong database. Không có fallback ADMIN/OWNER, không auto-grant hai quyền Season. Permission catalog không đồng nghĩa tài khoản đã được cấp quyền. Kiểm tra lại grant dưới khóa trước mutation và giữ khóa đến commit. Không nhận actor/rating/time/approval từ body.

Body duy nhất dùng để thực thi:

```json
{
  "expectedVersion": 3,
  "expectedEvidenceFingerprint": "<64 hexadecimal characters from the current preview>",
  "confirmation": "FINALIZE_SEASON_V1"
}
```

401: thiếu/sai/hết hạn JWT, account không còn hợp lệ. 403: thiếu/thu hồi grant. 400: body/page không hợp lệ. 404: không tìm thấy Season. Controlled test host trả 409 với `StaleVersion`, `StaleEvidence`, `InvalidState`, `MatchCompletionBlocked`, `IntegrityConflict` hoặc `AuditConflict`; không tự retry với version/fingerprint mới. Thành công controlled trả `Finalized` hoặc `AlreadyFinalized`, audit ID, count, UTC và fingerprint gốc.

Preview dùng transaction MySQL REPEATABLE READ READ ONLY; không SaveChanges, approval, tăng version, reset hay snapshot INSERT. Page 1.., size 1..100. Phân trang chỉ giới hạn response, evidence/projection tổng hợp toàn bộ population. Fingerprint không phụ thuộc page hoặc capture time. Notice: “Đây là bản xem trước. Điều kiện chốt mùa sẽ được kiểm tra lại khi thực hiện.”

`CandidateGatePassed` khác với `ProductionFinalizeEnabled` (vẫn luôn false). `ControlledFinalizeEnabled` chỉ mô tả scope E2E; `CanFinalize` còn yêu cầu candidate hợp lệ và current grant. Preview không phải approval; operational blockers production không được bỏ qua.

## Activation E2E Phase 15

Chỉ `Development`, loopback port 3306, database **sporthub_rs_e2e_phase143b**. Không bật trên `sporthub`, `sporthub_rs_e2e`, production hoặc clone Phase 7. Không sửa appsettings/.env để giữ activation lâu dài.

Process harness đặt `RankSeasons__Finalization__Mode=ControlledE2E` và `RankSeasons__Finalization__SeasonIds__0=<owned ID>` (thêm index cho các owned Season khác). Mode mặc định `Disabled`; giá trị không hợp lệ làm startup thất bại. Startup kiểm target trước seeders; gate kiểm lại SELECT DATABASE() trong transaction. Không bypass candidate, current grant, version, fingerprint hoặc confirmation.

Scheduler độc lập: `RankSeasons__LifecycleScheduler__Enabled=true` kèm `RankSeasons__LifecycleScheduler__SeasonIds__0=<owned ID>`, cùng guard environment/connection. Worker chỉ UPCOMING → ACTIVE → CLOSING. Không có Admin toggle; không finalize/VOID/reset. Dừng process và khởi động với Enabled=false để tắt; transition đã commit không bị đảo ngược.

JWT expiry test dùng `Jwt__E2ETtlSeconds=7` chỉ trong process E2E. Chấp nhận 5..300 giây, cùng guard Development/exact DB; mặc định vẫn 2 giờ. Signature/lifetime validation và ClockSkew=0 giữ nguyên. `.env` loader không đọc các activation/TTL keys này.

Quy trình lặp lại: đọc ownership/baseline/17 migrations/schema/protected hashes → tạo exact-ID registry → chạy real API/Vite workflow → lưu audit/snapshot/hash và ảnh → cleanup đúng registry → đối chiếu protected hashes và baseline. Không chạy lại provisioning/create/migrations. Harness không cấp DB least privilege và không thay thế staging/restore rehearsal.

```powershell
dotnet run --project tests/SportHub.RankSeasons.Phase11.Verify -c Release -- --phase15-run '<owned creation registry directory>'
```

UI giữ nguyên command khi timeout/mất response; đọc lại trạng thái rồi gửi lại đúng version/fingerprint/confirmation đã xác nhận. Không tự tạo intent mới. 409/403/503 phải được xử lý theo trạng thái/quyền runtime mới. Với CLOSED, kiểm audit/snapshots trước khi trả AlreadyFinalized; không reset lần hai. Sau COMMIT không sửa Elo bằng SQL để “rollback”.

## Đánh giá evidence

1. Season CLOSING, đã qua EndAt, có activation proof và enrollment khớp từng rank.
2. Mọi ranked Match đã bắt đầu có provenance đúng Sport/Season/start-version/time; không pending hoặc unbound activity không giải thích được.
3. ResultSequence liên tục; actual frozen roster, policy, receipts, rating chain, baseline và cumulative counters đều hợp lệ.
4. Empty A/B/C đi qua quy trình VOID có quyền/reason/audit riêng; không finalize để “dọn” readiness. WALKOVER không tạo ranked activity. FORFEIT đã bắt đầu có receipt hợp lệ có thể finalize, giữ policy không thay Elo/counters. DRAW vẫn DRAW đối với Elo/counters; tie-break chỉ quyết định nhánh Single Elimination.
5. Snapshot tất cả ranks, Rating DESC/UserId ASC; season-only counters = cumulative trừ baseline. Không giới hạn top 50.
6. Reset hiện hành `floor(rating * 0.50m)`, tính lại tier; cumulative counters giữ nguyên. Không tạo threshold hoặc Elo delta mới.

Fingerprint evidence SHA-256 bao gồm policy, state/version/proof/sequence/period, ranks/counters, enrollment/baseline, matches/receipts/frozen-roster facts theo thứ tự ổn định. Hash snapshot riêng bao gồm toàn bộ immutable snapshot values, vị trí và ArchivedAt; không bao gồm surrogate snapshot ID. Khi thay đổi serialization/policy sau này phải review compatibility với durable audits cũ.

## Transaction và retry

Khóa Sport → Season, capture lại evidence/version trong transaction READ COMMITTED, khóa ranks theo UserId, recheck actor/grant, snapshot INSERT, reset + CLOSED, audit INSERT, COMMIT. Tất cả nằm trong một transaction. Mọi writer Match/lifecycle/VOID/NEW_RANK phải tiếp tục đi qua Sport barrier. Không dùng semaphore trong memory làm cơ chế chống duplicate.

Một successful audit/Season, unique SeasonId; lưu actor, previous/new version, policy, evidence hash, snapshot hash, count, outcome, finalized UTC. Audit cùng commit với snapshot/reset/CLOSED. EF chặn UPDATE/DELETE, trigger DB chặn UPDATE và INSERT sai unit-of-work. **DB application principal phải bị từ chối DELETE trên audit/snapshots/enrollments**, theo contract hiện có; DB owner vẫn có thể xóa. Phase 11 không sửa GRANT/REVOKE thật. Không coi DB owner là principal production đạt least privilege.

Controlled CLOSED retry recheck current authorization, durable audit, version/time/policy/count và hash snapshots trước khi trả decision cũ. Không so live Elo với mùa cũ: mùa tiếp theo có thể đã đổi live ratings. CLOSED legacy thiếu audit trả `AuditConflict`, không tạo audit lịch sử giả, không reset lại. Legacy engine adapter giữ cho regressions cũ; không được dùng nó làm đường mở production.

Nếu mất response sau COMMIT, không tự reset bù: đọc status/audit/snapshots, retry cùng command trong controlled/reviewed host để nhận `AlreadyFinalized`. Nếu hash/count/audit lệch, dừng mutation và điều tra. Nếu rollback trước COMMIT, snapshots/reset/CLOSED/audit đều phải vắng hoặc trở lại trước transaction. EF tracker được clear; lấy scope mới khi điều tra/retry. Không bắt lỗi rồi SaveChanges lại các entity cũ.

## MySQL local verifier

**Lịch sử Phase 11:** các lệnh source-write/prepare-schema bên dưới không được phép chạy trong Phase 15. Hiện source `sporthub` và `sporthub_rs_e2e` chỉ đọc; chỉ harness E2E bên trên được ghi vào database đã phê duyệt.

Chỉ target `localhost:3306/sporthub` (loopback tương đương được guard). Không chạm clone Phase 7. Không DROP/TRUNCATE, replay migrations, reset Elo thật hoặc cấp quyền tài khoản thật.

```powershell
# Mặc định: inspect, không tạo fixture hoặc migrate.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase11.ps1 -InspectOnly

# Chỉ khi source vẫn ở đúng 16 migrations và SQL đã được review:
# preflight -> verified source backup -> đúng một migration additive.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase11.ps1 -PrepareSchema

# Source đã có audit schema: fixtures + xUnit + source-only Phase 2–8 regressions.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase11.ps1 -Verify

# Khi process bị ngắt: chỉ đúng registry Phase 11, kiểm ownership/FK/dependencies trước xóa.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase11.ps1 -RecoverRegistryFile '<workspace>/.local-database/rank-seasons-phase11/<run>/fixtures.json'
```

`-PrepareSchema` từ chối replay nếu đã có migration 17; inspect thay cho migrate. Nó từ chối partial DDL, unexpected migration operations, writers đang hoạt động, sai schema/trigger hoặc source đổi trong backup. MySQL DDL implicit commit: không hứa DDL rollback atomic. Sau partial DDL, giữ SQL/history/schema/backup artifacts và review forward recovery; không tự DROP hoặc bỏ qua history.

Test-only `OwnedCandidateGate` nằm trong verifier assembly, kiểm `rs_p11_` và exact Season/Sport registry rồi delegate candidate thật. Không được đưa gate này vào runtime, không sửa config để thay gate. Fixtures journal IDs trước COMMIT, kể cả service-generated audit IDs và commit-response loss. Cleanup xóa audit trước FK parents, kiểm mọi reference/ownership, so toàn bộ content hashes và canonical schema trước/sau. Nếu cleanup bị từ chối, giữ registry, điều tra dependency; không mở rộng DELETE theo prefix hoặc toàn bảng.

Dump/checksum/manifest/SQL và diagnostics giữ gitignored trong `.local-database/rank-seasons-phase11/<run>/`; bảo vệ như dữ liệu nguồn. Không log credentials, token hoặc đưa dump vào Git. Backup checksum/structure kiểm được không thay cho restore rehearsal.

## Điều kiện trước một đợt mở production riêng

- Xác minh actual deployment: migration chain, V003–V005, physical FK/CHECK/unique/triggers, EF snapshot, writers/barriers và application DB privileges. Không suy ra từ local rỗng.
- Read-only diagnostics trên dữ liệu được phép; review từng legacy/unbound/proof/receipt/baseline/sequence issue. Không auto-backfill, sửa receipt/counter hoặc đổi UNKNOWN thành CLEAN.
- Backup nhất quán đầy đủ phạm vi, encryption/access/retention; restore rehearsal vào môi trường cô lập được phê duyệt, **không sử dụng clone Phase 7** của các phase cũ. Ghi schema/data cutoff và verify sau restore.
- Staging rehearsal trên workload và dữ liệu đại diện: concurrency, revocation, faults, restart/lost response, next-season, audit integrity. Có benchmark cardinality thực tế, query/lock/duration/deadlock/timeout budget và alerting; số đo fixture nhỏ không đủ capacity approval.
- Review quyền finalize riêng, actor responsibility, acknowledgment, audit retention và tamper monitoring; không auto-grant ADMIN/OWNER.
- Review/approval rõ Season, version, evidence fingerprint, policy, backup cutoff, staging evidence, maintenance window và người xử lý sự cố. Production DI thay đổi phải được review riêng; không boolean bypass evidence.
- Giữ scheduler disabled trừ khi có đợt phê duyệt lifecycle riêng; scheduler không được gọi finalize/VOID/reset.

## Khi finalize lỗi hoặc evidence đổi

| Tình huống | Hành động |
|---|---|
| 503 hiện tại | Giữ fail-closed; không thử config/header bypass |
| 409 stale | Đọc preview/diagnostics mới, tìm nguyên nhân thay đổi; approval cũ hết hiệu lực, không tự retry mutation |
| Pending/in-flight result | Chờ result hợp lệ settle qua service; preview lại; không edit SQL cho qua gate |
| Empty A/B/C | Dùng runbook VOID hiện có, có quyền/reason/audit, sau EndAt |
| Deadlock/timeout/cancellation trước commit | Xác minh không partial state; scope mới, điều tra writer/lock order; retry có kiểm soát cùng intent |
| Mất response/không rõ commit | Kiểm audit + CLOSED + snapshot count/hash, retry idempotent; không reset lại hoặc bù Elo bằng tay |
| CLOSED/audit/snapshots không khớp | Dừng write, giữ forensic/backup, review forward recovery; không sửa immutable history để làm PASS |
| DDL một phần | Không replay migration hoặc chạy Down; xác minh physical state và lập additive forward recovery riêng |

Theo dõi HTTP outcome/latency, Season/Sport/version, audit ID/count, candidate blockers, DB lock wait/deadlock và snapshot/audit hash mismatch. Không log JWT, passwords, raw dump hoặc PII. Mọi can thiệp sau commit phải là một kế hoạch recovery được duyệt và có audit riêng; không “rollback Elo” vì caller nhận lỗi mạng.
