# SportHub — 23 Development Demo Accounts

20/11/2026 · `feat/rank-seasons` · source implementation và offline tests.

**PASS OFFLINE. Real MySQL/Seeder execution NOT_EXECUTED.** Không kết nối database, chạy migration/Seeder/API, đọc `.env`/User Secrets, reset users/ranks/Elo hoặc bật Finalization/Scheduler. Không stage/commit/push.

## Kết quả triển khai

- `DevelopmentSeeder` giữ builder 20 USER và đường season demo cũ. Thêm danh sách 23 accounts: user01–user20 USER; admin01 ADMIN; owner01 OWNER; staff01 STAFF. Account mới nhận đúng một role theo bảng, không tự thêm USER vào privileged accounts.
- Lệnh mới **`--seed-demo-accounts`** riêng cho account bootstrap. Reuse PasswordHasher/builder, RoleSeeder và PermissionSeeder hiện có, không khôi phục legacy auto-seed. Tạo role/catalog thiếu trong cùng transaction; không đổi default matrix hoặc gán thêm permission cho existing roles.
- `DemoAccounts:SharedPassword` là cấu hình bắt buộc, 8–256 ký tự; owner có thể đặt **`12345678`** cho đồ án. Không có fallback literal trong runtime code; public password chỉ xuất hiện ở README và offline fixture. Legacy `--seed-demo-2026` giữ quy tắc per-user password 12–256 khi tạo mới, journal V2 và tập 20 USER/rank/season không thay đổi. Có thể tạo 23 accounts trước, rồi dùng các USER đã tồn tại với season workflow sau khi owner duyệt actor/grants riêng.
- Idempotency: skip identity đã tồn tại, không đổi ID/password/status/profile/email/UserRoles. Duplicate identity hoặc reserved email thuộc account khác → refuse, không adopt/repair. Existing account sai role/password không bị ép về demo default; completion log ghi số created/preserved và giải thích giới hạn này.
- Không tạo sport/rank/season/team/tournament/snapshot. Account-only command không cần actor quản trị có sẵn: owner explicitly authorizes privileged demo account bootstrap trên exact development target. Nhờ đó first demo ADMIN không cần copy hash hoặc SQL cấp role thủ công.

## Admission và bảo vệ

Tất cả phải đúng trước connection/journal writes:

1. Environment Development; explicit flag đúng một lần, không kết hợp `--seed-demo-2026`.
2. `DemoAccounts:Enabled=true`, Database exact `sporthub_development`, OwnerApproval exact `I_AUTHORIZE_23_DEMO_ACCOUNTS_IN_sporthub_development`, ApprovalReference thật không trống.
3. TCP localhost:3306, database exact trên, user `sporthub_manual_demo`, password connection có cấu hình, `Pooling=false;AllowLoadLocalInfile=false`. Root, loopback aliases khác và bốn protected DB bị từ chối.
4. Finalization Mode Disabled, scheduler false, cả hai opt-ins DemoSeed2026 tắt; SharedPassword hợp lệ, absolute durable local JournalDirectory đã chuẩn bị.

Program chỉ dispatch lệnh accounts khi explicit flag xuất hiện và **luôn return sau lệnh**, không build/start API hoặc hosted workers. `DemoAccounts:Enabled` đơn lẻ không seed khi startup thường. Production/Staging bị từ chối; không thêm appsettings bật sẵn hoặc chỉnh runtime policy.

Sau connect, kiểm tra actual `DATABASE(),CURRENT_USER()` và lấy cùng advisory lock với legacy demo command. Khi chưa có COMPLETE journal, refuse nếu đã có UserSportRanks hoặc RankSeasons; không dùng accounts bootstrap trên dataset rank/season đang kiểm thử. New DB phải được owner/DBA duyệt riêng, không tự suy ra approval từ tên schema.

Role/catalog/user/profile/membership writes dùng một transaction ReadCommitted. Khóa Roles theo ID trước khi kiểm tra grants và tạo account; nếu role được account mới nhận chứa MANAGE_RANK_SEASONS hoặc FINALIZE_RANK_SEASONS thì fail closed, **không** thu hồi/sửa existing policy. PermissionSeeder 43/default mappings hiện hành không bị sửa. Các existing accounts có grants khác được giữ nguyên; không claim mọi account đã tồn tại sẽ có đúng quyền trong bảng demo.

## Journal và rerun

Format riêng **SPORTHUB_DEMO_ACCOUNTS_V1**, không sửa/adopt manual season journal V2. Authority lock và `.pending` write-through theo cơ chế hiện có. Ghi intent trước DB writes và exact account/profile/membership IDs trước commit; journal không chứa password/hash/token.

- COMPLETE → verify 23 IDs/usernames rồi return, không ghi, không reset password/role. Chỉ verify account identity, không ép quyền/status hiện tại hoặc tái tạo account bị xóa.
- UNKNOWN/IN_PROGRESS/pending/wrong format/target/identity drift → owner reconciliation, không auto-replay/cleanup.
- Lỗi sau writes/commit uncertainty → đánh dấu UNKNOWN nếu persist được; retain prior/pending evidence nếu không. Không tạo directory khác để né trạng thái này.
- Không phải cleanup adapter cho role/catalog hoặc quyền approval Stage B; không tự xóa bất kỳ dữ liệu nào.

## Offline tests thực tế

| Check | Kết quả |
|---|---|
| Backend Release xUnit | **457 PASS, 1 SKIP, 0 FAIL** |
| API compilation trong test run | PASS |
| Toàn bộ solution Release build `--no-restore` | PASS, 0 warnings / 0 errors |
| MySQL test | SKIP có chủ ý, opt-in tắt |
| `git diff --check` và whitespace new files | PASS tại bàn giao |
| Real MySQL/grants/role locks/transaction commit/rollback | NOT_EXECUTED |
| Frontend tests/build | Không rerun: không đổi React hoặc API DTO |

Tests mới dùng pure guards, EF InMemory, PasswordHasher và local temp files do test tự tạo: đủ 23 identities/đúng roles/hash verify; không có business data hoặc season grants; rerun no new users; giữ 20 existing users khi chỉ bổ sung ba account còn thiếu; existing privileged name không được promote/reset/reactivate; collision/missing password/role; Development-only; explicit opt-in; root/unsafe connection/protected targets; disabled runtime gates; sensitive existing role policy; complete/unknown/legacy/pending journal không tự replay. Không chạy command với config hợp lệ để mở MySQL.

Source có relational transaction/locks nhưng InMemory không chứng minh MySQL atomicity, FK behavior hoặc runtime grants. DBA cần SELECT/INSERT Auth tables và quyền phù hợp cho Roles FOR UPDATE; không root/DDL/ADMIN ở application. Phải kiểm chứng live deployment trên DB Development mới sau authorization riêng; schema migrations vẫn 18, không thêm migration trong task này.

## Owner chạy sau khi phê duyệt

[README: Khởi tạo 23 demo accounts](../../README.md#khởi-tạo-23-demo-accounts--chỉ-sau-ownerdba-phê-duyệt) có cấu hình và lệnh từng bước. Thứ tự: owner/DBA duyệt DB mới/schema18/grants → chuẩn bị private accounts journal mới → User Secrets connection + DemoAccounts config → Development explicit accounts command → tắt opt-in → chạy API/React → `/login` với bảng 23 accounts/password demo.

Không apply migration 18 hoặc rerun seeder lên `sporthub_manual_test`, `sporthub`, E2E DB hoặc UNKNOWN registry hiện có. Không dùng chung journal accounts với journal season. Không tự grant hai quyền mùa cho demo ADMIN; account seed không làm runtime Finalize khả dụng.

Public demo password chỉ dành cho Development riêng được owner duyệt. Authorization mới này không phải bằng chứng credential legacy đã được rotate ở các deployment khác; historical reuse review của Pre-Push vẫn là việc riêng, không tự chuyển PUSH_READY.

## Files

- `backend/SportHub.API/SportHub.API/Data/Seed/DevelopmentSeeder.cs`: reuse core builder, thêm 23-account catalog, giữ legacy 20-user entrypoint.
- `backend/SportHub.API/SportHub.API/Data/Seed/DevelopmentDemoAccountsCommand.cs`: mới, explicit scoped accounts workflow + journal.
- `backend/SportHub.API/SportHub.API/Program.cs`: dispatch và return trước startup/host.
- `backend/SportHub.API.Tests/DevelopmentDemoAccountsTests.cs`: mới, offline regression.
- `README.md`, `docs/operations/fresh-clone-setup.md`: opt-in instructions và alternative first demo ADMIN.
- Báo cáo này; Pre-Push manifest cập nhật các dependencies mới.

Không sửa RoleSeeder/PermissionSeeder/DefaultRolePermissions, Elo/season/finalization/scheduler logic, schema hoặc credential stores. Số DB accounts tạo trong task = **0**.
