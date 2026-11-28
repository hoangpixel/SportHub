# SportHub — Roles, Permissions, Seeder và Admin UI

Ngày kiểm tra: 20/11/2026. Branch: `feat/rank-seasons`.

**Kết quả: PASS kiểm tra source/offline; chưa xác minh triển khai MySQL hoặc phân quyền thực tế.** Không kết nối database, chạy ứng dụng backend, migration, Seeder thực tế, cấp quyền hay thực hiện Finalize. Working tree có nhiều thay đổi từ các nhiệm vụ trước; báo cáo chỉ nhận những thay đổi phân quyền liệt kê dưới đây là công việc của lượt này.

## Kết quả audit và sửa lỗi

- Có đúng **43** constants, 43 phần tử `Permissions.All`, 43 mô tả catalog; không có mã trùng hay policy endpoint thiếu trong danh mục. Không cần tạo permission nghiệp vụ mới. `FINALIZE_RANK_SEASONS` đã tồn tại từ trước.
- UI cũ phân nhóm bằng bộ quy tắc thiếu nhóm Rank Seasons và nhóm dự phòng, làm ẩn quyền hợp lệ. UI mới hiển thị toàn bộ API, gồm quyền bổ sung/custom, nhóm Mùa xếp hạng và Khác. Tìm kiếm/lọc không thu hẹp payload khi lưu.
- Policy thông thường trước đây cho OWNER/ADMIN bỏ qua permission cụ thể. Đã bỏ fallback này: phải có claim permission chính xác. Hai policy mùa giải vẫn do phần đăng ký Rank Seasons hiện có quản lý, không thay gate.
- `SupportChatController.GetMessages` thiếu `[Authorize]`. Đã thêm authentication ở controller, quyền đọc/xử lý hỗ trợ tương ứng và giữ nguyên các điều kiện role cũ. Service vẫn kiểm tra chủ hội thoại/nhân viên được phân công; permission không thay thế resource scope.
- Quản trị role/user nay kiểm tra tài khoản ACTIVE và grant hiện tại trong DB bên cạnh claim JWT. Chặn tự đổi role của mình, thêm quyền vào role mình đang giữ, thay role/status qua payload hồ sơ khi không có quyền riêng. Tạo user với role khác USER cần `UPDATE_USER_ROLES`; status khác ACTIVE cần `UPDATE_USER_STATUS`.
- PUT quyền/role là **thay toàn bộ danh sách**. Editor giữ toàn bộ quyền không chỉnh sửa, kể cả quyền đang bị bộ lọc ẩn. Modal user đọc chi tiết authoritative, không lấy role preview trên bảng làm danh sách đầy đủ.
- Bổ sung trường tùy chọn `expectedPermissions` và `expectedRoles`. UI mới gửi tập dữ liệu đã đọc, backend trả 409 nếu tập hiện tại khác. Endpoint cũ và payload cũ vẫn được chấp nhận; client cũ bỏ trường expected vẫn giữ semantics replace cũ.
- Mutation quản trị truy cập trên relational provider dùng transaction ReadCommitted, khóa grant hiện tại và dòng Roles/Users đích trước kiểm tra/lưu. Việc so sánh expected và mutation cùng transaction; lỗi/403/409 không commit. GET không mở transaction ghi hay dùng FOR UPDATE. **Locking/concurrency và MySQL grants chưa được chạy thật**; InMemory không chứng minh các đặc tính MySQL này.
- UI có loading/error/retry, checkbox có label, nhóm fieldset/legend, xác nhận quyền nhạy cảm, khóa submit lặp và refresh authoritative sau lưu. 401/403 xóa dữ liệu editor và vô hiệu thao tác. Thông báo yêu cầu đăng nhập lại để nhận JWT mới. Không còn thống kê userCount giả hoặc thông điệp ADMIN luôn có mọi quyền.

## Seeders và startup

Đã đọc `RoleSeeder`, `PermissionSeeder`, `DataSeeder`, `DevelopmentSeeder`, `DevelopmentDemo2026Command`, `RankSeasonsDemo2026Seeder` và wiring trong `Program.cs`.

- Startup thông thường chạy RoleSeeder + PermissionSeeder trong transaction hiện có. Không gọi DataSeeder/DevelopmentSeeder; demo command/auto-seed vẫn bị ràng buộc bởi các opt-in/target/journal guards hiện có. Không chạy nhánh nào trong lượt này.
- RoleSeeder chỉ tạo role thiếu, không đổi mô tả/assignments của role có sẵn. Mô tả ADMIN mới được sửa để phản ánh quyền mùa cần cấp riêng.
- PermissionSeeder thêm mã còn thiếu, không xóa permission/custom description. Catalog mới cung cấp mô tả tiếng Việt cho record mới; API dùng mô tả catalog khi record cũ trống hoặc chỉ có `Permission: CODE`, không viết lại DB để đổi mô tả.
- Default mappings chỉ được áp dụng cho **ID role mới tạo trong chính bootstrap đó**. Không backfill quyền vào role đã tồn tại, không khôi phục quyền Admin đã chủ động thu hồi. Missing catalog entry được bổ sung độc lập với assignment.
- USER 12, OWNER 18, STAFF 14, ADMIN 41 quyền: giữ tập mặc định hiện có, chuyển sang matrix tường minh. Quyền mới trong catalog tương lai không còn tự động vào ADMIN.
- Không tạo ADMIN user, không nâng role tài khoản đang tồn tại, không tạo MANUAL_SEASON_MANAGER mặc định. DevelopmentSeeder chỉ tạo USER bằng password hasher và secret cấu hình hiện có; DataSeeder là dữ liệu nghiệp vụ mẫu, không phải cơ chế bootstrap quản trị.
- Idempotency và bảo toàn custom mapping đã chạy bằng EF InMemory. Không claim chứng minh concurrent bootstrap bằng MySQL.

## Trách nhiệm role và quyết định cần owner

| Role | Trách nhiệm/tình trạng source | Số quyền mặc định |
|---|---|---:|
| USER | Đặt sân, đội, đăng ký giải, đọc nội dung/hỗ trợ trong phạm vi | 12 |
| OWNER | USER + quản lý cơ sở/sân thuộc quyền sở hữu; resource scope vẫn áp dụng | 18 |
| STAFF | Vận hành sân, hỗ trợ và quản lý tournament/match theo source hiện có | 14 |
| ADMIN | Quản trị thông thường theo từng grant, không tự có quyền mùa | 41 |
| MANUAL_SEASON_MANAGER | Role custom do owner quản lý, không nằm trong default seed | Không tự gán |
| Role custom khác | API hiển thị động; không thể biết inventory DB khi offline | Không tự gán |

`MANAGE_RANK_SEASONS` và `FINALIZE_RANK_SEASONS` độc lập, có trong catalog/UI nhưng **không cấp mặc định cho bất kỳ role nào**. Assignment manual_manager thực tế chưa đọc/chỉnh sửa. Không thay Finalization Engine, Elo, scheduler, runtime gates hay kết quả Season 1 đã nghiệm thu.

Các quyền quản trị role, đổi role/status user, xóa user, hoàn tiền và quản lý module có ảnh hưởng lớn cần owner review người được giữ role trước triển khai. Không tự mở rộng mappings. STAFF đang được thiết kế có `VIEW_USERS`, `MANAGE_TOURNAMENTS`, `MANAGE_MATCHES`; owner cần xác nhận phạm vi nhân sự này. Các quyền catalog chưa có endpoint thực thi không được coi là tính năng hoàn chỉnh hoặc tự ý xóa.

## Permission matrix đầy đủ

“Có, API” nghĩa editor lấy tất cả entries backend, không phải tự tạo record runtime. “Chưa trực tiếp” nghĩa không thấy tham chiếu constant trong controller/service/repository ngoài đăng ký policy/catalog/seed; không kết luận permission lỗi thời chỉ từ điều này. Một số GET tournament/match là public theo thiết kế hiện có. Permission ở UI/router không thay authorization của endpoint.

| Module | Permission | Backend sử dụng | Seeder có | Frontend hiển thị | Role mặc định | Kết quả |
|---|---|---|---|---|---|---|
| Dashboard | VIEW_ADMIN_DASHBOARD | Chưa trực tiếp | Có | Có, API | ADMIN | Catalog/UI; review scope |
| Dashboard | VIEW_OWNER_DASHBOARD | Chưa trực tiếp | Có | Có, API | OWNER, ADMIN | Catalog/UI; review scope |
| Users | VIEW_USERS | AdminUsersController | Có | Có, API | STAFF, ADMIN | Đồng bộ; review STAFF scope |
| Users | CREATE_USER | AdminUsersController | Có | Có, API | ADMIN | Đồng bộ |
| Users | UPDATE_USER | AdminUsersController | Có | Có, API | ADMIN | Đồng bộ |
| Users | DELETE_USER | AdminUsersController | Có | Có, API | ADMIN | Nhạy cảm |
| Users | UPDATE_USER_STATUS | AdminUsersController, guard | Có | Có, API | ADMIN | Nhạy cảm |
| Access | UPDATE_USER_ROLES | AdminUsersController, guard | Có | Có, API | ADMIN | Chặn tự nâng role |
| Access | VIEW_ROLES | AdminRolesController | Có | Có, API | ADMIN | Đồng bộ |
| Access | VIEW_PERMISSIONS | AdminRolesController | Có | Có, API | ADMIN | Đồng bộ |
| Access | MANAGE_ROLE_PERMISSIONS | AdminRolesController, guard | Có | Có, API | ADMIN | Chặn thêm quyền role của mình |
| Sports | VIEW_SPORTS | AdminSportsController | Có | Có, API | USER, OWNER, STAFF, ADMIN | Đồng bộ |
| Sports | CREATE_SPORT | AdminSportsController | Có | Có, API | ADMIN | Đồng bộ |
| Sports | UPDATE_SPORT | AdminSportsController | Có | Có, API | ADMIN | Đồng bộ |
| Sports | DELETE_SPORT | AdminSportsController | Có | Có, API | ADMIN | Đồng bộ |
| Venues | VIEW_VENUES | VenueStaffController | Có | Có, API | USER, OWNER, STAFF, ADMIN | Resource scope hiện có |
| Venues | CREATE_VENUE | VenuesController | Có | Có, API | OWNER, ADMIN | Resource scope hiện có |
| Venues | UPDATE_OWN_VENUE | VenuesController, VenueStaffController | Có | Có, API | OWNER, ADMIN | Resource scope hiện có |
| Courts | VIEW_COURTS | CourtOperationsController | Có | Có, API | USER, OWNER, STAFF, ADMIN | Đồng bộ |
| Courts | MANAGE_OWN_COURTS | Chưa trực tiếp | Có | Có, API | OWNER, ADMIN | Catalog giữ lại; review |
| Courts | OPERATE_COURTS | CourtOperationsController | Có | Có, API | OWNER, STAFF, ADMIN | Resource scope hiện có |
| Bookings | CREATE_BOOKING | CourtReservationsController | Có | Có, API | USER, OWNER, ADMIN | Đồng bộ |
| Bookings | VIEW_OWN_BOOKINGS | Chưa trực tiếp | Có | Có, API | USER, OWNER, ADMIN | Catalog giữ lại; review |
| Bookings | VIEW_OWNER_BOOKINGS | Chưa trực tiếp | Có | Có, API | OWNER, ADMIN | Catalog giữ lại; review |
| Bookings | MANAGE_BOOKINGS | Chưa trực tiếp | Có | Có, API | STAFF, ADMIN | Catalog giữ lại; review |
| Payments | VIEW_PAYMENTS | Chưa trực tiếp | Có | Có, API | ADMIN | Catalog giữ lại; review |
| Payments | REFUND_PAYMENT | Chưa trực tiếp | Có | Có, API | ADMIN | Nhạy cảm; chưa có coverage nghiệp vụ |
| Vouchers | VIEW_VOUCHERS | Chưa trực tiếp | Có | Có, API | ADMIN | Catalog giữ lại; review |
| Vouchers | MANAGE_VOUCHERS | Chưa trực tiếp | Có | Có, API | ADMIN | Catalog giữ lại; review |
| Reviews | CREATE_REVIEW | Chưa trực tiếp | Có | Có, API | USER, OWNER, ADMIN | Catalog giữ lại; review |
| Reviews | MODERATE_REVIEWS | Chưa trực tiếp | Có | Có, API | STAFF, ADMIN | Catalog giữ lại; review |
| Teams | VIEW_TEAMS | TeamsController, TeamService | Có | Có, API | USER, OWNER, STAFF, ADMIN | Resource scope hiện có |
| Teams | CREATE_TEAM | TeamsController, TeamService | Có | Có, API | USER, OWNER, ADMIN | Resource scope hiện có |
| Teams | MANAGE_TEAMS | TeamService, TeamInvitationService/Repository | Có | Có, API | ADMIN | Resource scope hiện có |
| Tournaments | VIEW_TOURNAMENTS | Chưa trực tiếp; GET public hiện có | Có | Có, API | USER, OWNER, STAFF, ADMIN | Không tự siết GET public |
| Tournaments | REGISTER_TOURNAMENT | TournamentRegistrationService, policy đăng ký | Có | Có, API | USER, OWNER, ADMIN | Đăng ký hoặc manage grant |
| Tournaments | MANAGE_TOURNAMENTS | Bracket/Registration controllers, stores/services | Có | Có, API | STAFF, ADMIN | Nhạy cảm; giữ validation |
| Matches | VIEW_MATCHES | Chưa trực tiếp; GET public hiện có | Có | Có, API | USER, OWNER, STAFF, ADMIN | Không tự siết GET public |
| Matches | MANAGE_MATCHES | BracketController/Store, RankedMatchService | Có | Có, API | STAFF, ADMIN | Nhạy cảm; giữ validation |
| Rank Seasons | MANAGE_RANK_SEASONS | Lifecycle, Void, Inspector, controllers | Có | Có, API | Không | Cấp riêng; không bao hàm Finalize |
| Rank Seasons | FINALIZE_RANK_SEASONS | Finalization controller/service/inspector | Có | Có, API | Không | Cấp riêng + runtime/evidence gates |
| Support | VIEW_SUPPORT | SupportChatController + service ownership | Có | Có, API | USER, OWNER, STAFF, ADMIN | Đã bảo vệ endpoint đọc messages |
| Support | MANAGE_SUPPORT | SupportChatController + role/scope hiện có | Có | Có, API | STAFF, ADMIN | Đã gắn policy xử lý hỗ trợ |

Không có permission backend đang dùng bị thiếu seed. Hai quyền mùa trước đây thiếu **hiển thị**, không thiếu constant. 15 quyền chưa có tham chiếu endpoint/service trực tiếp được nêu rõ, giữ nguyên catalog và defaults kế thừa; không tự xác nhận là unused/deprecated.

## File thay đổi của nhiệm vụ này

Backend, đường dẫn dưới `backend/SportHub.API/SportHub.API/`:

- `Helpers/PermissionCatalog.cs`, `Helpers/PermissionPolicies.cs`, `Helpers/AccessAdministrationGuard.cs` (mới).
- `Data/Seed/DefaultRolePermissions.cs` (mới), `PermissionSeeder.cs`, `RoleSeeder.cs`.
- `Program.cs` (wiring policy thông thường), `Controllers/AdminRolesController.cs`, `Controllers/AdminUsersController.cs`, `Controllers/SupportChatController.cs`.
- `Services/RoleService.cs`, `DTOs/Role/RoleRequests.cs`, `DTOs/User/UpdateUserRolesRequest.cs`.
- Test mới: `backend/SportHub.API.Tests/PermissionAdministrationTests.cs`.

Frontend, dưới `frontend/sporthub-user/`:

- `src/admin/pages/permissions.jsx`, `src/admin/pages/users.jsx`.
- `src/admin/components/admin-shell.jsx`, `src/App.jsx` (menu/route theo grant, bỏ ADMIN bypass trên menu).
- `src/services/access-control-ui.js` (mới), `accessControlService.js`, `adminUserService.js`.
- `tests/access-control.test.mjs`, `access-control.browser.mjs`, `access-control.fixture.html`, `access-control.fixture.jsx` (mới, fixture offline).

## Kiểm thử thực tế

| Kiểm tra | Kết quả và phạm vi |
|---|---|
| Backend Release compile + xUnit | PASS **434**, SKIP **1**, FAIL **0**; `dotnet test ... -c Release --no-restore` |
| MySQL test | SKIPPED có chủ ý, `SPORTHUB_TEST_MYSQL` không bật |
| Frontend toàn bộ | PASS **214**, FAIL **0**; `node --test --test-concurrency=1 tests/*.test.mjs` |
| Frontend production | PASS `npm.cmd run build` |
| Edge/Playwright | PASS desktop 1440/light + mobile 390/dark, không tràn ngang; **OFFLINE MOCK ONLY** |
| git diff --check | PASS; Git có cảnh báo chuẩn hóa LF/CRLF, không phải lỗi whitespace |
| Real API/MySQL/user01/manual_manager | NOT_EXECUTED theo ranh giới nhiệm vụ |

Backend tests bao gồm exact catalog/duplicate detection, missing catalog repair, default matrix, seed lặp, giữ custom/manual Finalize, không tạo user, middleware 401/403/200 không có role fallback, current grant revocation, tự nâng quyền bị chặn, service/repository replace giữ custom, expected-set conflict và Support authorization metadata. Không dùng login JWT thật làm bằng chứng: middleware test dùng authentication handler offline.

Frontend tests kiểm tra đủ 43 mã + quyền mới giả định trong **fixture**, nhóm dự phòng, tìm kiếm/filter giữ toàn payload, preflight conflict/lost-response reconciliation, API DTO cũ tương thích, loading/empty. Browser kiểm tra confirm/cancel nhạy cảm, gửi expected-set, authoritative user role detail, 403 xóa editor, full replacement, layout desktop/mobile. Fixture chỉ thay adapter trong trang test, không mock response runtime production.

Evidence local (ignored, không đưa vào Git): `.local-database/roles-permissions-offline/browser/results.json`, `permissions-1440-light.png`, `permissions-390-dark.png`. Logs build/test nằm ở các file `roles-*.tmp.log` ignored tại root. Screenshot là dữ liệu fixture, không phải evidence phân quyền database thực tế.

## Triển khai an toàn và giới hạn còn lại

1. Review diff của nhiệm vụ cùng working tree hiện có; không coi toàn bộ migration/untracked files từ các task trước là thay đổi phân quyền này. Không có migration mới cho permission audit.
2. Fresh clone: cấu hình Development secrets theo hướng dẫn repo, owner duyệt database trống và schema strategy trước khi startup. Không replay V003–V005 hoặc apply migration mới lên manual sandbox chỉ vì báo cáo này. Offline checks trước: `dotnet build backend/SportHub.API/SportHub.API/SportHub.API.csproj -c Release`, backend offline test, frontend `npm.cmd ci` nếu cần cài dependency rồi tests/build. Không có lệnh DB write được thực thi ở lượt này.
3. Sau khi riêng việc setup/startup được owner cho phép, bootstrap sẽ tạo thiếu 4 role và 43 catalog entries, mapping cho role mới. Database đã có role sẽ **không** được khôi phục default mappings. Không tự chạy thủ công seed với ID role cũ để sửa 403.
4. Không có ADMIN mặc định. Provision actor quản trị đầu tiên cần quy trình owner-approved riêng; review current DB assignments trước rollout. ADMIN/OWNER trước đây dựa vào bypass có thể nhận 403 nếu không có grant tương ứng sau thay đổi này. Đây là tightening có chủ đích, không tự cấp thêm quyền để tránh lỗi.
5. MySQL runtime cần đủ quyền để thực hiện grant lock FOR SHARE và target Roles/Users FOR UPDATE của mutation quản trị. Phải DBA review đúng bảng/privilege trước triển khai; không đề xuất GRANT rộng hoặc tự cấp quyền. Thử atomic conflict/rollback bằng MySQL trong đợt được ủy quyền riêng; chưa chứng minh bằng test InMemory.
6. Đính chính từ fresh-clone audit ngày 20/11/2026: `CurrentAccountJwtEvents.TokenValidated` đọc tài khoản hiện tại và thay role/permission claims bằng grants DB cho mỗi request JWT hợp lệ. Backend không chỉ tin permission snapshot trong token; guard quản trị còn khóa/check lại grant cho mutation, Rank Seasons giữ gate riêng. Frontend giải mã token local nên menu có thể còn cũ; đăng xuất/đăng nhập lại để cập nhật UI. Kiểm thử thu hồi grant real MySQL chưa thực hiện.
7. Sensitive assignments và quyền Finalize cần owner quyết định riêng. Catalog/policy không đồng nghĩa runtime sẵn sàng Finalize. Không bật scheduler/finalization, không gọi POST Close/Complete/Finalize. SeasonId=1/TournamentId=3, registry UNKNOWN và toàn bộ dữ liệu thật giữ nguyên vì không được truy cập.
8. Owner còn phải review phạm vi STAFF, các permission catalog chưa có endpoint và bootstrap first administrator. Chưa xác minh inventory/custom role/grants live; không tuyên bố production-ready hay cấp phép reset từ kết quả offline.

Không stage/commit/push/merge/reset. Kết thúc ở bàn giao source và evidence offline.
