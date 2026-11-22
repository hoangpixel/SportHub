# Một nút kết thúc mùa & Reset Elo 50%

19/11/2026 — **source/offline đã chuẩn bị; chưa kích hoạt hay chạy trên database thật**. Giữ Season 1, Tournament 3 và registry UNKNOWN; không rerun Seeder, không migrate (đặc biệt migration 18), không tạo lại dữ liệu. Owner cung cấp EndAt `19/11/2026 18:50:55 UTC+7` = `2026-11-19T11:50:55Z`; backend vẫn đọc EndAt thật từ database và real UTC, không lấy giá trị tài liệu này làm override.

## Luồng UI/API

Mở `/admin/rank-seasons/1`. React gọi **GET** `/api/rank-seasons/1/completion-preview`. Mùa ACTIVE chỉ được preview như CLOSING trong bộ nhớ sau EndAt; không UPDATE status. Server kiểm toàn bộ evidence/roster/receipt sequence/Team Elo/enrollments/counters và tính snapshot/reset bằng calculator hiện có.

Nút **Kết thúc mùa & Reset Elo 50%** disabled nếu chưa hết hạn, pending/invalid evidence, runtime Disabled, thiếu permission hoặc request đang chạy. Sau EndAt có thể bấm “Tải lại bản xem trước” để lấy điều kiện mới. Admin nhập chính xác tên mùa trong confirmation dialog, rồi xác nhận reset. UI không tự gửi mutation từ preview.

- ACTIVE: một POST `/api/rank-seasons/1/complete` với original `expectedVersion`, `expectedEvidenceFingerprint`, `confirmation: FINALIZE_SEASON_V1`.
- CLOSING từ thao tác Close trước đó: dùng POST `/finalize` hiện có, cùng confirmation và version/fingerprint CLOSING.
- Engine revalidates current DB permissions, effective target, version/fingerprint và evidence dưới Sport → Season locks. Close core, CLOSING audit, snapshot, reset/cumulative counters, CLOSED, finalization audit nằm **cùng transaction** của `/complete`.
- Reset là `floor(finalElo * 0.5m)` từ snapshot/calculator, kể cả Elo âm. Lifetime counters giữ nguyên; snapshots lưu season-only counters.
- Candidate gate fail, authorization revoked, conflict hoặc lỗi persistence: không commit phần Close/reset. Transaction coordinator rollback và clear tracking. Đã có offline fault tests; trigger/rollback behavior trên MySQL thật chưa được thực thi trong coding task.
- Double click được chặn trong UI. Timeout/500/network: không auto-retry, hiển thị “chưa xác nhận”, đọc lại trạng thái hoặc **gửi lại đúng intent gốc**. Retry sau success kiểm CLOSED + immutable audit/snapshot fingerprint và trả AlreadyFinalized, không halve lần hai. `/complete` original ACTIVE version V khớp audited CLOSING version V+1; không thay bằng CLOSED version V+2. 409 cần refresh/review và xác nhận lại, không tự rebase mutation.

## Owner activation riêng — không tự cấp quyền

Trước live operation: owner review source/config/grants/schema/backup theo quy trình hiện có và approve reset đúng Season 1/Sport 1 trên sandbox. Tài khoản `manual_manager` cần cả current DB **MANAGE_RANK_SEASONS** và **FINALIZE_RANK_SEASONS** (permission definition có sẵn). Finalize grant là riêng biệt, không mặc định cho ADMIN/STAFF/USER. Owner/DBA cấp cho dedicated approved role/actor theo quy trình quản trị, không sửa shared USER và không grant theo đề xuất này một cách tự động. Login lại sau khi được cấp quyền để UI có claim mới; API vẫn rechecks current DB grants trong transaction.

DB principal runtime `sporthub_manual_demo@localhost` cần SELECT scope, UPDATE Sports/RankSeasons/UserSportRanks cho locks và state, INSERT RankSeasonLifecycleAudits, UserSeasonRankResults, RankSeasonFinalizationAudits (hai audit/snapshot cuối có thể chưa có trong grants setup trước). DBA review **table-specific** privileges trên đúng `sporthub_manual_test`; không DDL, ADMIN, global privileges, hoặc UPDATE/DELETE immutable snapshots/audits. Không có câu GRANT được thực thi bởi task này.

Trong Manage User Secrets API hoặc deployment provider đã duyệt, sau approval thực tế, chuẩn bị **non-secret** config sau; task này không ghi config đó:

```json
{
  "RankSeasons:Finalization:Mode": "ControlledManualSandbox",
  "RankSeasons:Finalization:SeasonIds": [1],
  "RankSeasons:Finalization:SportId": 1,
  "RankSeasons:Finalization:OwnerApproval": "FINALIZE_MANUAL_SANDBOX_V1",
  "RankSeasons:Finalization:ApprovalReference": "ACTUAL_OWNER_APPROVAL_REFERENCE",
  "RankSeasons:LifecycleScheduler:Enabled": false,
  "DemoSeed2026:Enabled": false,
  "DemoSeed2026:AutoSeedOnStartup": false
}
```

Default Mode vẫn Disabled khi không opt-in. Manual mode chỉ Development, exact TCP host `localhost`, port3306, database `sporthub_manual_test`, configured account `sporthub_manual_demo`, effective `CURRENT_USER()=sporthub_manual_demo@localhost`, explicit owned SeasonIds/SportId. Kiểm tra effective DB/principal trong write transaction cả khi retry CLOSED. E2E mode/JWT short-TTL/scheduler target guards cũ giữ riêng; không cho production hoặc các protected DB đi qua manual mode. Owner marker/reference là record opt-in, không tự chứng minh authorization ngoài đời. Không đổi credentials hoặc .env. Không thử ControlledE2E trên manual DB.

## Triển khai và kiểm thử owner sau approval

1. Dừng đúng API process cũ của owner. Không kill MySQL hoặc process khác. Kiểm tra local environment/CLI overrides không che config đã review; Development only. App normal startup còn Auth bootstrap có thể INSERT missing Role/Permission defaults, cần thuộc approval; demo auto-seed OFF.
2. Build/start API từ repo root (không EF database update):

   ```powershell
   $env:DOTNET_ENVIRONMENT = 'Development'
   $env:ASPNETCORE_ENVIRONMENT = 'Development'
   dotnet run --project backend/SportHub.API/SportHub.API/SportHub.API.csproj --configuration Release --no-restore --no-launch-profile --urls http://localhost:5170
   ```

3. Terminal React:

   ```powershell
   Set-Location frontend/sporthub-user
   $env:VITE_API_BASE_URL = 'http://localhost:5170/api'
   npm.cmd run dev -- --host localhost --port 5173 --strictPort
   ```

4. Login manager; vào mùa #1. Đọc status/version, EndAt, completed/pending match count và blockers. Tournament3/7 completed matches là owner observation, chưa được Codex requery. Nếu evidence không hợp lệ, STOP đối soát; không sửa scores/Elo/Season bằng SQL hoặc bỏ gate để ép PASS.
5. Trước EndAt: nút disabled, GET chỉ preview, không phát POST. Thiếu finalize grant hoặc runtime Disabled cũng disabled có giải thích. Permission bị thu hồi sau preview: POST 403/Forbidden và không reset.
6. Sau EndAt, candidate hợp lệ và đúng config/grant: lưu privately original preview version/fingerprint, per-player Elo/counters, proposed floor reset. Bấm nút, nhập tên, xác nhận. Expected Finalized → CLOSED, lifecycle CLOSING audit và một finalization audit, snapshot count đúng eligible rank population; version tăng 2 nếu từ ACTIVE hoặc 1 nếu đã CLOSING.
7. Đọc live ranks: reset khớp proposed snapshot cho mọi eligible user, lifetime counters không đổi. Đọc seasonal leaderboard/Profile: CLOSED ranking lấy immutable snapshots, không thay bằng rating mới.
8. No-double-reset: nếu lost response, giữ nguyên original intent và đọc lại trạng thái; chỉ retry cùng intent được xác nhận, expected AlreadyFinalized. Không gửi request mới bằng CLOSED version hoặc tự reset. Nếu schema/trigger/grant exception, đọc durable state trước recovery; không tự replay migration/seeder.
9. Kết thúc test: owner tắt manual Mode về Disabled, bỏ activation marker/reference theo quy trình và restart API nếu cần. Không xóa snapshots/audits/registry hoặc cấp quyền production. Scheduler vẫn Disabled xuyên suốt.

Không thực thi các bước live ở trên trong coding task. Live MySQL transactions/triggers/concurrency/lost-response E2E cần owner chạy riêng, không được ghi PASS chỉ từ unit tests.
