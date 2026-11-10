# Audit Authentication – User – Role – Permission – Sport

Ngày audit: 2026-11-09. Báo cáo được cập nhật với bằng chứng chạy thực tế ở cuối đợt sửa.

## Baseline và nguồn

- Nhánh `feat/auth-user-sport`, HEAD `2d8b95c`; local `develop` và cached `origin/develop` cùng HEAD. Local feature ahead cached remote feature (`fc73f36`) 4 commit; diff local develop/feature rỗng.
- `git fetch origin develop feat/auth-user-sport`: bị từ chối ghi `.git/FETCH_HEAD`. `git ls-remote`: không kết nối được github.com:443. Chưa xác nhận remote mới nhất.
- Working tree ban đầu: modified `docs/NET phân công.docx`; deleted `docs/requirements/project-requirements.md`; untracked `docs/requirements/luồng hoạt  động.docx`. Giữ nguyên các thay đổi này.
- Đã đọc DBML toàn bộ và trích `word/document.xml` của DOCX luồng hoạt động bằng ZIP + XML, bao gồm paragraph trong table cell. DOCX thực tế khác tên trong task. Phần 1 mô tả Organizer là vai trò nghiệp vụ theo permission; không yêu cầu thêm role seed. Phần 13.2 xác nhận module khác cần default duration của Sport.
- Đã kiểm tra Controllers, Services/interfaces, Repositories/interfaces, Entities, DTOs, toàn bộ migration/snapshot, seeders, helpers và frontend của phạm vi. Rank/chat chỉ đọc quan hệ để đánh giá tích hợp.

## Audit ban đầu (trước sửa)

Trạng thái “đã code” không đồng nghĩa “đã test”. Repo chưa có project kiểm thử tự động; `test_api.ps1` chỉ là smoke script, có catch không trả exit code lỗi.

| ID | Mức độ | Chức năng | Trạng thái ban đầu | File liên quan | Nguyên nhân | Cách khắc phục | Cách kiểm thử |
| --- | --- | --- | --- | --- | --- | --- | --- |
| A01 | P0 | JWT/config | Sai | Program.cs, JwtHelper.cs, appsettings.json | Secret dev cố định được dùng cả Production; fallback hai nơi khác nhau; CORS mọi origin | Một cấu hình key có validate; không key cố định trong Git; CORS theo môi trường | Startup thiếu/ngắn/key cũ; allow/disallow origin |
| A02 | P0 | JWT hiện hành | Thiếu kiểm tra | Program.cs, JwtHelper.cs | JWT còn quyền 2 giờ sau ban/inactive/xóa/đổi role/permission; đổi password không thu hồi | Kiểm tra user và credential version; đọc quyền hiện tại mỗi request | Dùng token cũ sau ban, đổi role/permission/password |
| A03 | P0 | Admin user | Sai phân quyền | AdminUsersController.cs | CREATE_USER/UPDATE_USER nhận role/status trong body mà bỏ qua quyền chuyên biệt | Kiểm tra UPDATE_USER_ROLES và UPDATE_USER_STATUS theo field | Tài khoản chỉ CREATE/UPDATE không được tự gán ADMIN hoặc ban user |
| A04 | P0 | Upload | Sai | LocalStorageService.cs, AzureBlobStorageService.cs | Chỉ tin extension/MIME; local cho SVG; delete local nhận đường dẫn tùy ý trong wwwroot; Azure không kiểm tra origin | Validate bytes/size/extension; MIME server; chỉ xóa managed image | HTML giả PNG, SVG, oversized, path traversal, URL ngoại lai |
| A05 | P0 | Ghi user/role | Sai/thiếu | UserRepository.cs, RoleRepository.cs, RoleService.cs | Replace xóa và thêm lại cùng key; role tạo save trước validate permissions; permission không tồn tại bị bỏ qua | Thay đổi theo tập hợp; validate toàn bộ trước ghi; một SaveChanges | Unknown/null/duplicate permissions; không partial write; lặp same roles |
| A06 | P1 | Register/login | Đã code, có cạnh lỗi | AuthService.cs, DTOs/Auth | Có hash/profile/USER; chưa service validate; username sau trim ngắn; collision DB gây 500 | Validate DTO + normalized input; duplicate key thành 409 | Hợp lệ, invalid/null/whitespace, duplicate, race |
| A07 | P1 | Admin validation | Sai | UserService.cs, AdminUserRequests.cs | Status số được Enum.TryParse chấp nhận; create unknown role bị bỏ qua/fallback; password admin 6 khác register 8 | Chỉ status tên hợp lệ; validate role đầy đủ; thống nhất password 8–100 | Invalid status/role/list; không mutation trước validation |
| A08 | P1 | Password | Sai | ChangePasswordRequest.cs, UserService.cs | Confirmation fields bị bỏ qua; min 6 khác register | Chấp nhận alias cũ nhưng bắt buộc khớp; 8–100 | Sai old/missing confirmation/mismatch/alias/new=old |
| A09 | P1 | Profile | Đã code | UsersController.cs, UserService.cs | URL ảnh chưa kiểm tra; nullable fields được update dạng replace | Validate URL http(s)/relative an toàn; giữ semantics hiện tại | Get/update; invalid URL; không lộ hash |
| A10 | P1 | User/Sport delete | Thiếu xử lý lỗi | UserRepository.cs, SportRepository.cs, controllers | FK restrict rank/chat đã tồn tại; lỗi FK trở thành 500 | Chuyển FK conflict thành 409; giữ FK và dữ liệu tham chiếu | Delete referenced/unreferenced, rollback |
| A11 | P1 | Sport CRUD | Đã code, sai cạnh | SportService.cs, DTOs/Sport | Duration <=0 bị đổi 60/giữ cũ; create bỏ qua status; filter status invalid không báo lỗi | Validate duration positive int và ACTIVE/INACTIVE; nhận create status | CRUD, duplicate/status/duration invalid, search/page |
| A12 | P1 | Frontend avatar admin | Sai đích | adminUserService.js, admin/pages/users.jsx | Hàm nhận id nhưng luôn upload `/users/me/avatar`, đổi avatar người quản trị | Cần endpoint đúng ID để sửa chức năng đã có trên UI | Kiểm tra không có request nhầm self |
| A13 | P1 | Frontend auth/contract | Sai cạnh | authz.js, sportService.js, change-password.jsx | Token lỗi/hết hạn vẫn authenticated, merge quyền cũ từ storage; sport 0 thành 60/status bị reset | Validate expiry; bỏ merge quyền storage; đồng bộ validation/payload | Node tests authz; frontend build |
| A14 | P2 | Seed | Lặp an toàn tuần tự nhưng sai quyền tùy chỉnh | PermissionSeeder.cs, RoleSeeder.cs | Mỗi startup thêm lại quyền đã bị quản trị gỡ | Seed default grants một lần cho role mới/chưa cấu hình; giữ chỉnh sửa | Seed 2 lần; gỡ hết permissions rồi seed |
| A15 | P2 | Tích hợp Sport/User | Đã code | ISportService, IUserService, SportDto, UserSummaryDto | Có contract ID/name/duration/avatar/role | Giữ contracts và kiểm tra giá trị duration | Test DTO và tương thích module khác |
| A16 | P2 | DBML/schema | NEEDS_DECISION | DBML, Entities, migrations | DBML snake_case/status varchar/length; EF PascalCase/status int/longtext; role name chưa unique trong DB | Không rewrite schema/migration chia sẻ; ghi rõ cần nhóm thống nhất | Đánh giá migration mới trước merge; không tự migrate DB thật |
| A17 | P2 | Quy tắc chưa chốt | NEEDS_DECISION | DOCX, public SportsController, seeders | Chưa chốt ẩn inactive public, chống khóa admin cuối cùng, seed concurrent multi-instance, username trùng email người khác | Giữ hành vi chưa chốt; liệt kê quyết định cần nhóm duyệt | Acceptance sau khi có quyết định |
| A18 | P2 | Log frontend | Sai | ModernAuthSlider, profile, change-password, admin users/sports/permissions | Log nguyên AxiosError bao gồm request body/password và Authorization header | Chỉ log HTTP status và error code | Rà diff logger, frontend build |
| A19 | P1 | Admin edit contract | Sai UI | admin/pages/users.jsx, AdminUpdateUserRequest | Form cho sửa username/email nhưng backend không nhận hai field này | Hiển thị hai field chỉ đọc khi edit; giữ backend contract | Frontend build; API edit profile |

## Kết quả triển khai và kiểm thử

### Đã sửa

- **P0:** A01–A05. Secret Development sinh ngẫu nhiên một lần khi khởi động, Production cần cấu hình riêng tối thiểu 32 byte và từ chối key cũ. JWT vẫn có user ID/role/permission/hạn 2 giờ; handler kiểm tra tài khoản hiện hành, credential version HMAC theo password hash và quyền hiện tại mỗi request. Không thêm cột token version. Chỉ chấp nhận HS256, clock skew = 0.
- **P0:** Admin create/update kiểm tra thêm `UPDATE_USER_ROLES` khi gán role ngoài USER hoặc gửi role vào update, và `UPDATE_USER_STATUS` khi tạo account ngoài ACTIVE hoặc gửi status vào update. Chức năng xem/tạo/sửa/xóa vẫn dùng các policy có sẵn. Người có `MANAGE_ROLE_PERMISSIONS` vẫn là người được tin cậy cấp quyền hệ thống theo thiết kế hiện tại.
- **P0:** Role tạo với permission graph trong một SaveChanges; validate đủ permission trước khi ghi. Replace role/permission theo tập hợp, giữ association không đổi, một SaveChanges atomic. Duplicate MySQL 1062 và FK 1451/1452 trả 409 không lộ SQL.
- **P0:** Avatar/icon dùng chung kiểm tra dung lượng thực ≤5MB, extension và signature/header/trailer JPG/PNG/WEBP. Không nhận SVG; MIME do server quyết định. Folder mới có record ID, tên file GUID; chỉ cleanup file đúng origin/folder/ID. File cũ không chứng minh ownership được giữ lại. Nếu DB update lỗi hoặc record biến mất thì cleanup file mới; lỗi cleanup sau DB commit chỉ log warning.
- **P1:** A06–A13, A19. Service cũng chạy DataAnnotations; trim username phải còn 3–100 ký tự; admin/register/password mới thống nhất 8–100; xác nhận mật khẩu mới bắt buộc khớp, giữ cả hai alias. Status số/không hợp lệ và role không tồn tại bị từ chối. Validate profile URL; pagination chặn overflow. Sport duration phải là số nguyên dương, create nhận status, update giữ status khi bỏ qua field.
- **P1:** User delete khóa parent row trong transaction và kiểm tra toàn bộ FK user đang được model sử dụng (rank, conversation customer/staff, message sender), tránh cascade xóa lịch sử chat. Sport đang có rank bị FK restrict và trả 409. Không triển khai nghiệp vụ Rank/Chat hoặc các module ngoài phạm vi.
- **P1:** Thêm admin avatar endpoint vì UI đã có nghiệp vụ này nhưng đang gửi nhầm user. Frontend gọi đúng target ID; thông tin username/email chỉ đọc khi edit theo contract backend đang có; role/status selection bị disable nếu thiếu quyền. Đồng bộ min/max password, duration và định dạng/kích thước ảnh.
- **P2:** A14, A15, A18. Chỉ cấp default permission cho role mới; gỡ permission được giữ qua restart. Role/permission seed chạy cùng transaction tại startup; môi trường ngoài Development fail startup khi required seed lỗi. Không log nguyên AxiosError chứa password/token. Thêm test runner và hướng dẫn tái lập.
- **Schema tối thiểu, có căn cứ DBML:** thêm migration `20261109150352_EnforceUniqueRoleName` đổi `Roles.Name` thành varchar(50) và unique index. Cần để duplicate role request đồng thời cũng trả 409. EF tự generate migration/designer/snapshot; không sửa bất kỳ migration cũ nào. Chỉ migrate database kiểm thử mới, chưa apply database đang dùng.

### API/contract thay đổi

| Hợp đồng | Thay đổi và tương thích |
| --- | --- |
| `PUT /api/admin/users/{id}/avatar` | Endpoint mới sửa tính năng avatar đã có ở UI; policy `UPDATE_USER`, multipart field `file`, trả `AdminUserResponse` cùng shape admin user hiện có; 400 invalid file, 401/403 auth, 404 target missing. |
| `POST /api/admin/sports` | Nhận thêm `status` ACTIVE/INACTIVE, mặc định ACTIVE khi bỏ qua. |
| `PUT /api/admin/sports/{id}` | Bỏ qua/null status thì giữ status hiện tại. Duration ≤0 trả 400 thay vì tự đổi 60/giữ cũ; default duration khi bỏ qua field vẫn 60 như contract cũ. |
| `PUT /api/users/me/password` | Mật khẩu mới 8–100; bắt buộc `confirmPassword` hoặc alias `confirmNewPassword`; nếu gửi cả hai thì cả hai phải khớp. JWT trước đổi password trả 401, cần login lại. |
| Authenticated endpoints | Token cũ từ trước phiên bản này thiếu credential version bị từ chối (đăng nhập lại). Ban/inactive/deleted user →401; thiếu quyền hiện tại →403. Login inactive/banned giữ 401 như contract cũ. |
| Admin user create/update | Role/status trong body cần quyền chuyên biệt; invalid status/list →400, duplicate/FK →409. Username/email vẫn chỉ thiết lập khi create. |
| Upload endpoints | Chỉ JPG/JPEG/PNG/WEBP ≤5MB; multipart body >6MB bị 413 từ server; file >5MB nhưng body trong giới hạn trả 400. URL ảnh mới có `/uploads/avatars/{userId}/...` hoặc `/uploads/sports/{sportId}/...`. |
| Response JSON hiện có | Giữ DTO response, pagination 1-based, trường `items/totalItems/totalPages/page/size`. Validation MVC vẫn trả ValidationProblemDetails; lỗi service trả `{message}`. |
| Contract nội bộ | `IUserRepository` thêm `DeleteIfUnreferencedAsync`; `IImageStorageService.DeleteAsync` thêm folder ownership bắt buộc. `RoleSeeder.SeedAsync` trả ID role mới; `PermissionSeeder.SeedAsync` nhận danh sách này. Các caller hiện có đã đồng bộ; mock/caller mới trên develop cần theo signature. `IUserService` và `ISportService` giữ nguyên. |

### Bằng chứng kiểm thử

| Lệnh/nhóm | Kết quả thực tế |
| --- | --- |
| SDK | .NET SDK 10.0.401; MySQL 8.0.46 chạy riêng, loopback/random port khi dùng script. |
| `dotnet restore` mặc định | Bị từ chối đọc NuGet.Config ngoài workspace. |
| Restore offline đúng dependency ứng dụng | NU1100: cache thiếu `Swashbuckle.AspNetCore 10.3.0`; không thể xác nhận release restore. |
| Restore/build với `tests/OfflineValidation.targets` | Dùng Swagger 10.2.3 đã cache chỉ trong lần kiểm thử; API/test runner build 0 warnings, 0 errors. File csproj ứng dụng vẫn yêu cầu 10.3.0. |
| `powershell -NoProfile -ExecutionPolicy Bypass -File tests/Run-ModuleTests.ps1 -Offline -StartIsolatedMySql` | 98 Pass, 0 Fail, 0 Skipped; migration toàn bộ trên DB mới + Kestrel HTTP/JWT thật. DB test tự drop, server riêng tự shutdown. |
| `dotnet test ... --no-restore --no-build` | Exit 0 nhưng không có test adapter, không discover test. **Không coi đây là bằng chứng 98 test pass**; 98 ca chạy bằng console runner ở trên. Không thêm xUnit/MSTest dependency chưa có trong môi trường. |
| `node --test tests/authz.test.mjs` tại frontend | 6 Pass, 0 Fail, 0 Skipped. |
| `npm.cmd run build` tại frontend | Thành công; warning bundle >500KB. Node test có warning package chưa khai báo type module; không ảnh hưởng kết quả. |
| `git diff --check` | Không lỗi whitespace; Git cảnh báo LF→CRLF theo cấu hình sẵn. |

Test runner trả nonzero khi bất kỳ ca/setup/cleanup thất bại. Hai lần thử ban đầu phát hiện EF transitive version lệch và Windows EventLog bị sandbox chặn; đã sửa dependency **test** cho khớp EF 10.0.11 và tắt EventLog riêng trong process kiểm thử, sau đó toàn bộ 98 ca pass. API log có expected MySQL duplicate-key/FK exceptions từ các negative/race tests (HTTP 409 đã assert), không bật sensitive-data logging.

Coverage bao gồm register/login/invalid inputs, race register/role, JWT signature/issuer/audience/expiry/nbf/legacy, 401/403, ban/inactive/password/role/permission với token cũ, profile, password aliases, ảnh hợp lệ/giả/quá cỡ/cleanup/ownership, admin CRUD/filter/page/privilege injection, role unknown/null/duplicate/replacement/seed, Sport CRUD/search/status/duration/DTO/icon/delete và FK rank/chat đang tồn tại.

### Chưa hoàn thành / NEEDS_DECISION

1. Chưa fetch/so sánh remote mới nhất do quyền `.git` và mạng; chưa thể xác nhận merge conflict với remote develop hiện tại.
2. Chưa restore/build bằng đúng Swagger 10.3.0 trong môi trường sạch. Kết quả build/test ở đây dùng override kiểm thử được công khai; cần chạy chuẩn trước merge/release.
3. Chưa gọi Azure thật (không có credentials). Cả local/Azure dùng chung validation; chỉ local upload/delete được kiểm thử end-to-end. Validation ảnh kiểm tra format signatures/header/trailer, không thay thế full decoder, antivirus hoặc re-encoding. Đồng thời thay ảnh có thể để lại orphan file; cần chính sách garbage collection nếu có tải lớn.
4. Chưa kiểm thử migration nâng cấp trên bản sao dữ liệu dùng chung; phải chạy `tests/preflight-role-name.sql` và giải quyết tên >50/trùng trước khi migration. Không tự truncate/merge role.
5. `NEEDS_DECISION`: đồng bộ tên bảng/cột, kiểu status và độ dài toàn schema DBML/EF. Ngoài unique Role.Name, đợt này giữ schema hiện hành.
6. `NEEDS_DECISION`: public Sport có ẩn INACTIVE không; khóa/xóa admin cuối cùng; giới hạn ủy quyền của người có MANAGE_ROLE_PERMISSIONS; namespace username trùng email; username UI tự sinh từ email có thể collision; seed nhiều instance chạy đồng thời. Giữ hành vi hiện tại và kiểm tra an toàn tuần tự.
7. Seed không tự phục hồi default grants cho role cũ đã mất permission hoặc tự cấp permission mới cho role hiện hữu. Đây là chủ ý bảo toàn chỉnh sửa admin; bổ sung default permission mới cần migration dữ liệu có chủ đích/được nhóm chốt.
8. UI dùng claim snapshot để hiển thị; token hết hạn/lỗi được coi anonymous và không merge quyền storage. Quyền thay đổi trong DB được API áp dụng ngay; menu có thể còn snapshot tới login lại. Không coi frontend là cơ chế authorization.
9. Các FK của module chưa được tích hợp không thể kiểm thử bằng model hiện tại. Khi thêm quan hệ user mới, owner module phải mở rộng kiểm tra xóa user/FK phù hợp; đây không phải quyền tự triển khai module đó.

### Rủi ro khi tích hợp develop

- Local feature đã chứa 4 commit của develop gồm Rank/Chat và frontend UI; so sánh PR phải dựa trên remote sau fetch lại. Không merge/reset/commit/push tự động.
- Program.cs, AppDbContext/snapshot, UsersController/AdminSportsController cùng được các nhánh chạm tới; review ba phần DI/authentication, relationships và migration order. Migration mới chỉ thay Role.Name/index.
- Mọi instance phải dùng cùng secret khi chạy ngoài Development. Restart Development với key tự sinh sẽ làm token cũ vô hiệu. Deploy thay đổi này cần đăng nhập lại.
- Cấu hình `Cors:AllowedOrigins` cho origin frontend thật; không còn CORS wildcard. Chuẩn bị `ConnectionStrings:DefaultConnection`, `Jwt:Key`; không đưa giá trị thật vào Git.
- Authorize theo DB thêm một lần load user/roles/permissions mỗi authenticated request; đo latency trước khi mở tải lớn. Không thêm cache có thể làm chậm thu hồi quyền.
- Xóa user tham chiếu nay trả 409, thay vì cascade mất message hoặc 500; frontend/module gọi delete cần hiển thị message. Ảnh legacy không bị xóa tự động khi chưa xác minh ownership.

### Checklist minh chứng đồ án .NET

- [x] Register tạo user/profile/default role trong cùng một lần lưu; password hash; trùng username/email 409 kể cả concurrent request.
- [x] Login username/email; sai password, inactive/banned 401; JWT HS256 có claims/hạn.
- [x] Policy authorization 401/403 và quyền hiện hành sau đổi role/permission/status.
- [x] Profile get/update, password confirmation/old-password/revocation.
- [x] Self/admin avatar và Sport icon; signature/size/ownership/compensation.
- [x] Admin user create/read/update/delete, role/status filters và pagination; không tự nâng quyền qua field.
- [x] Role create/permission replacement, validate unknown/null/duplicate, atomicity, seed giữ chỉnh sửa.
- [x] Sport CRUD/search/page/status/duration; public list/detail và DTO cho module khác.
- [x] FK references trả 409, không xóa lịch sử đang tham chiếu.
- [x] 98 integration/helper scenarios + 6 frontend unit tests; build có bằng chứng và giới hạn dependency rõ ràng.
- [ ] Release restore/build đúng dependency 10.3.0, Azure thật, migration upgrade dữ liệu nhóm và remote sync mới nhất.

Hướng dẫn chạy và ví dụ HTTP: [auth-user-sport-runbook.md](auth-user-sport-runbook.md). Nội dung PR/commit đề xuất: [auth-user-sport-pr.md](auth-user-sport-pr.md). Danh mục file thay đổi: [auth-user-sport-files.md](auth-user-sport-files.md).
