> Current full chain after controlled develop integration: **19 compiled migrations**. The peak-hours migration adds 3 nullable CourtPrice fields and precedes ManageSupplementalRankedSchema. References to supplemental migration 18 below describe its historical ordinal; identify migrations by ID, never renumber applied history. Legacy manual export still stops at the same 17-entry endpoint.

# Development: cấu hình một lần, chạy .NET + React

> Hướng dẫn fresh clone hiện hành: [fresh-clone-setup.md](fresh-clone-setup.md). Tài liệu này ghi lại source preparation trước đây; phần recovery manual sandbox là lịch sử, không mô tả durable state hiện tại của Season 1. Không chạy lại recovery/seed/migration từ tài liệu cũ trên manual sandbox đã nghiệm thu.

19/11/2026 — source/offline preparation. **Chưa chạy tạo DB, migrate hoặc seed.** Các giá trị host/database/username dưới đây là ví dụ cấu hình, không phải danh sách target được phép. Không dùng lệnh ghi trên database có trạng thái UNKNOWN.

## Schema: EF quản lý phiên bản

- Giữ nguyên 17 migration đã có. Migration thứ **18**, `20261119120000_ManageSupplementalRankedSchema`, embed đúng V003 → V004 → V005, pin SHA-256 theo text LF. Không đổi nội dung ba SQL gốc hoặc Fluent API model. Designer mới giữ frozen EF target model; không tạo thêm EF entities/table mapping trùng supplemental tables.
- **DB mới**: triển khai toàn bộ 19 migrations bằng EF, **không chạy V003–V005 riêng nữa**. EF history quản lý việc chạy một lần. Migration 18 dùng temporary primary-key admission (duplicate key nếu supplemental objects tồn tại), chặn cả trạng thái partial; không tự nhận schema chỉ vì đủ tên bảng. Cần CREATE TEMPORARY TABLES cho deployment identity, không runtime.
- **DB đã triển khai SQL riêng**: không apply migration 18 mù. Guard chặn trước supplemental DDL; không có automatic baseline/adoption path trong API hoặc EF thông thường. Đường tiếp nhận local có xác minh riêng được mô tả tại [SportHub.SchemaUpgrade](../../tools/SportHub.SchemaUpgrade/README.md); phải sao lưu, phục hồi và thử trên clone trước. Cần DBA xác minh đầy đủ schema/triggers/definitions rồi thiết kế baseline adoption riêng qua migration tooling có review. Không INSERT migration history thủ công/fake applied, không DROP/replay để ép qua.
- MySQL DDL không atomic; lỗi hoặc lost response phải review durable state, không tự retry/reset. Down của migration 18 bị chặn để bảo vệ ranked evidence. Future thay đổi dùng migration mới, không sửa V003–V005/18.
- Binary logging policy giữ nguyên. Nếu `log_bin=1/trust=0`, one-time DBA deployment bằng existing approved capability; runtime không DDL/ADMIN, không tự cấp SUPER hoặc đổi server settings. EF script compound-trigger boundaries cần deployment-client review như manual quickstart.

Offline export cho DBA review (không kết nối DB), từ repo root:

```powershell
dotnet build backend/SportHub.API/SportHub.API/SportHub.API.csproj -c Release --no-restore
dotnet ef migrations script 0 20261119120000_ManageSupplementalRankedSchema --no-build --configuration Release --context AppDbContext --project backend/SportHub.API/SportHub.API/SportHub.API.csproj --startup-project backend/SportHub.API/SportHub.API/SportHub.API.csproj --output .local-database/development-19-review.sql -- --offline-schema
```

Chỉ export vào path mới, giữ evidence cũ. **Không execute SQL trong coding task.** Helper manual ExportSchema cũ vẫn xuất legacy chain 17 phục vụ workflow manual hiện có; không dùng nó để setup fresh Development 18.

## Cấu hình target Development

`ConnectionStrings:DefaultConnection` được dùng trực tiếp theo configuration precedence hiện có; không cần OwnerApproval/ApprovalReference và không có database, host, port hay MySQL username allowlist. Có thể cấu hình bất kỳ MySQL target hợp lệ. Kết nối còn phụ thuộc credentials và quyền; schema/trigger/migration/grant checks của từng operation vẫn áp dụng. Runtime cần INSERT Sports để tạo Football, UPDATE Sports cho locking read; các table grants khác tương tự flow hiện có, không DDL/ADMIN hoặc snapshot/finalization-audit writes. Các scripts DBA dưới đây là ví dụ riêng và phải được điều chỉnh thủ công cho target đã cấu hình.

Một lần bootstrap Auth Roles/Permissions và đăng ký operational actor qua existing API/PasswordHasher, khi AutoSeed OFF. Owner cấp current DB `MANAGE_RANK_SEASONS` và `CREATE_SPORT` riêng cho actor (cần CREATE_SPORT nếu Football chưa có). Không tạo ADMIN account tự động. USER role chỉ có standard USER permissions. Quyền Tournament/Match cấp riêng khi cần test; Finalize không được tự grant. App startup Auth baseline hiện có vẫn có thể INSERT missing definitions/default grants cho roles vừa tạo, cần nằm trong approval; Development log bootstrap lỗi là BLOCKED.

Qua **Manage User Secrets** của API, cấu hình private connection/passwords; không password trong JSON tracked, command line hoặc logs. Ví dụ các keys không nhạy cảm:

```json
{
  "DemoSeed2026:AutoSeedOnStartup": "true",
  "DemoSeed2026:Enabled": "true",
  "DemoSeed2026:ActorUserId": "ACTUAL_EXISTING_ACTOR_ID",
  "DemoSeed2026:SportId": "0",
  "DemoSeed2026:CreateFootball": "true",
  "DemoSeed2026:SeasonDurationMinutes": "360",
  "DemoSeed2026:JournalDirectory": "ABSOLUTE_PRIVATE_NEW_DEVELOPMENT_SCENARIO_DIRECTORY",
  "RankSeasons:Finalization:Mode": "Disabled",
  "RankSeasons:LifecycleScheduler:Enabled": "false"
}
```

Thay placeholders bằng ID/path do người vận hành chọn, tạo durable directory riêng cho **new development scenario**, không phải để né UNKNOWN journal. `ConnectionStrings:DefaultConnection` phải chỉ rõ host, port, database và username; MySQL kiểm tra credentials/grants. Với seed command giữ `Pooling=false;AllowLoadLocalInfile=false`. Cấp secrets `DemoSeed2026:Passwords:user01`…`:user20` (12–256 ký tự), JWT key riêng; không E2E TTL override. Azure disabled nếu không dùng. Existing Football ACTIVE được giữ nguyên; có thể đặt exact SportId >0 và bỏ CreateFootball nếu đã có.

## Mỗi lần chạy: hai terminal

API, repo root:

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project backend/SportHub.API/SportHub.API/SportHub.API.csproj --configuration Release --no-restore --no-launch-profile --urls http://localhost:5170
```

React, terminal thứ hai:

```powershell
Set-Location frontend/sporthub-user
$env:VITE_API_BASE_URL = 'http://localhost:5170/api'
npm.cmd run dev -- --host localhost --port 5173 --strictPort
```

Xóa/review stale process overrides trước khi chạy để provider precedence hoạt động đúng; không sửa global environment. .NET startup chỉ auto-seed khi Development, opt-in, credentials/privileges hợp lệ, actor/current grants, duration, durable registry và các gate khác Disabled. Không có target-name/principal approval gate và startup không auto-migrate schema.

Expected lần đầu: Football qua SportService, 20 usernames/profiles/USER links bằng standard hasher, ranks qua UserSportRankService, một UPCOMING season/creation audit qua lifecycle service. Không set Elo/status/audits trực tiếp; không activate/finalize. Operator activate qua API trong thời hạn, chơi trận thật rồi close/preview như manual guide. COMPLETE replay chỉ verify exact IDs/relations, không tạo trùng Football/users/ranks/season hoặc gia hạn window. Quá hạn không tự tạo mùa mới. UNKNOWN/partial/legacy registry bị từ chối **trước connection**; không đổi state, xóa data hoặc mở authority mới để chạy lại. Muốn startup không seed: tắt `AutoSeedOnStartup`, giữ target config hiện tại.

## Riêng manual sandbox hiện tại

Giữ 20 accounts/UserIds và registry UNKNOWN `REGISTER_RANK:2:1` nguyên trạng; **không chạy seeder hoặc migration 18** trên đó. Sau owner reconciliation/grant review (Sports locking-read), đăng nhập từng user, GET `/api/user-sport-ranks/me/1`, nếu chưa có thì POST `/api/user-sport-ranks/me/sports/1`, đọc lại sau mỗi operation; count đủ 20 ranks trước khi tạo season. Registry vẫn UNKNOWN lưu bằng chứng, không fake COMPLETE. Actor có grant dùng POST `/api/rank-seasons` tạo current interval mới nếu plan cũ đã hết hạn, rồi activate bằng expectedVersion. Đây là manual recovery riêng cần approval, chưa được thực hiện. Không thay credentials, lifecycle/finalization/scheduler policy.

Finalize trên cả manual/development vẫn BLOCKED theo runtime policy hiện tại. Không sửa gates hoặc lấy Preview làm bằng chứng actual reset. Các EF/SQL export và tests offline không chứng minh MySQL live deployment/trigger/privileges PASS.
