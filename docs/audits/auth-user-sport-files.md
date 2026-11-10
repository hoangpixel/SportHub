# Danh mục file thêm/sửa

Ba thay đổi tài liệu có trước (DOCX phân công, requirements bị xóa, DOCX luồng mới) được giữ nguyên. Không commit/push/merge.

Tổng 63 file của đợt audit, gồm code, migration mới, tài liệu và kiểm thử.

| File | Thao tác | Lý do |
| --- | --- | --- |
| `SportHub.sln` | Sửa | Đưa project kiểm thử vào solution để build cùng API. |
| `backend/SportHub.API/SportHub.API.slnx` | Sửa | Đưa project kiểm thử vào solution để build cùng API. |
| `backend/SportHub.API/SportHub.API/Controllers/AdminRolesController.cs` | Sửa | Validation filter/HTTP contract, quyền field role/status hoặc lifecycle ảnh theo controller. |
| `backend/SportHub.API/SportHub.API/Controllers/AdminSportsController.cs` | Sửa | Validation filter/HTTP contract, quyền field role/status hoặc lifecycle ảnh theo controller. |
| `backend/SportHub.API/SportHub.API/Controllers/AdminUsersController.cs` | Sửa | Validation filter/HTTP contract, quyền field role/status hoặc lifecycle ảnh theo controller. |
| `backend/SportHub.API/SportHub.API/Controllers/AuthController.cs` | Sửa | Validation filter/HTTP contract, quyền field role/status hoặc lifecycle ảnh theo controller. |
| `backend/SportHub.API/SportHub.API/Controllers/SportsController.cs` | Sửa | Validation filter/HTTP contract, quyền field role/status hoặc lifecycle ảnh theo controller. |
| `backend/SportHub.API/SportHub.API/Controllers/UsersController.cs` | Sửa | Validation filter/HTTP contract, quyền field role/status hoặc lifecycle ảnh theo controller. |
| `backend/SportHub.API/SportHub.API/DTOs/Sport/CreateSportRequest.cs` | Sửa | Positive duration, status create, validate URL icon. |
| `backend/SportHub.API/SportHub.API/DTOs/Sport/UpdateSportRequest.cs` | Sửa | Positive duration, URL, nullable status giữ cũ. |
| `backend/SportHub.API/SportHub.API/DTOs/User/AdminUserRequests.cs` | Sửa | Đồng bộ max length username/email/profile và password 8–100. |
| `backend/SportHub.API/SportHub.API/DTOs/User/ChangePasswordRequest.cs` | Sửa | Bắt buộc confirmation khớp, giữ hai aliases, password 8–100. |
| `backend/SportHub.API/SportHub.API/DTOs/User/UpdateProfileRequest.cs` | Sửa | Validate URL avatar. |
| `backend/SportHub.API/SportHub.API/Data/AppDbContext.cs` | Sửa | Unique Role.Name và varchar(50) đúng DBML. |
| `backend/SportHub.API/SportHub.API/Data/Seed/PermissionSeeder.cs` | Sửa | Giữ grants admin đã chỉnh, chỉ seed defaults cho role mới. |
| `backend/SportHub.API/SportHub.API/Data/Seed/RoleSeeder.cs` | Sửa | Trả ID role mới để chỉ cấp defaults một lần. |
| `backend/SportHub.API/SportHub.API/Helpers/ApiExceptionFilter.cs` | Thêm | Lỗi service 400/409 theo contract, chỉ opt-in module này. |
| `backend/SportHub.API/SportHub.API/Helpers/CurrentAccountJwtEvents.cs` | Thêm | Kiểm tra account/credential version và quyền hiện hành mỗi request. |
| `backend/SportHub.API/SportHub.API/Helpers/DatabaseErrors.cs` | Thêm | Đổi lỗi MySQL unique/FK thành 409 không lộ SQL. |
| `backend/SportHub.API/SportHub.API/Helpers/ImageReplacement.cs` | Thêm | Bù trừ file mới khi DB lỗi, cleanup cũ sau commit. |
| `backend/SportHub.API/SportHub.API/Helpers/ImageUpload.cs` | Thêm | Kiểm tra byte size/signature và ownership của folder/URL. |
| `backend/SportHub.API/SportHub.API/Helpers/ImageUrlAttribute.cs` | Thêm | Validate HTTP(S)/relative image URL, chặn scheme nguy hiểm. |
| `backend/SportHub.API/SportHub.API/Helpers/JwtConfiguration.cs` | Thêm | Chặn secret yếu/missing/default, sinh key riêng Development. |
| `backend/SportHub.API/SportHub.API/Helpers/JwtHelper.cs` | Sửa | Credential version HMAC cho thu hồi JWT sau đổi mật khẩu. |
| `backend/SportHub.API/SportHub.API/Helpers/RequestValidation.cs` | Thêm | Validate DTO/service, status tên, danh sách và offset phân trang. |
| `backend/SportHub.API/SportHub.API/Migrations/20261109150352_EnforceUniqueRoleName.Designer.cs` | Thêm | Migration/designer mới enforce unique Role.Name; giữ migration lịch sử. |
| `backend/SportHub.API/SportHub.API/Migrations/20261109150352_EnforceUniqueRoleName.cs` | Thêm | Migration/designer mới enforce unique Role.Name; giữ migration lịch sử. |
| `backend/SportHub.API/SportHub.API/Migrations/AppDbContextModelSnapshot.cs` | Sửa | EF cập nhật snapshot chỉ cho unique Role.Name. |
| `backend/SportHub.API/SportHub.API/Program.cs` | Sửa | DI/JWT events/CORS/key, policy và atomic required seed. |
| `backend/SportHub.API/SportHub.API/Repositories/Interfaces/IUserRepository.cs` | Sửa | Thêm contract xóa user khi không có tham chiếu. |
| `backend/SportHub.API/SportHub.API/Repositories/RoleRepository.cs` | Sửa | Replace permissions theo tập hợp, conflict mapping. |
| `backend/SportHub.API/SportHub.API/Repositories/SportRepository.cs` | Sửa | Xử lý duplicate/FK conflict và thứ tự phân trang ổn định. |
| `backend/SportHub.API/SportHub.API/Repositories/UserRepository.cs` | Sửa | Replace roles theo tập hợp, conflict mapping và khóa parent khi xóa. |
| `backend/SportHub.API/SportHub.API/Services/AuthService.cs` | Sửa | Validate DTO và username sau trim trước hash/ghi dữ liệu. |
| `backend/SportHub.API/SportHub.API/Services/AzureBlobStorageService.cs` | Sửa | Validation chung, MIME chuẩn, delete đúng origin/container/record. |
| `backend/SportHub.API/SportHub.API/Services/Interfaces/IImageStorageService.cs` | Sửa | Bắt buộc folder ownership khi delete. |
| `backend/SportHub.API/SportHub.API/Services/LocalStorageService.cs` | Sửa | Dùng validation chung, record folder, origin/path an toàn. |
| `backend/SportHub.API/SportHub.API/Services/RoleService.cs` | Sửa | Validate permission trước ghi, create graph atomic một SaveChanges. |
| `backend/SportHub.API/SportHub.API/Services/SportService.cs` | Sửa | Validate duration/status/URL và giữ contract tích hợp. |
| `backend/SportHub.API/SportHub.API/Services/UserService.cs` | Sửa | Validate role/status, password confirmation, profile và xóa an toàn. |
| `backend/SportHub.API/SportHub.API/appsettings.json` | Sửa | Bỏ secret cố định và default connection khỏi cấu hình chung. |
| `docs/audits/auth-user-sport-files.md` | Thêm | Bàn giao audit, log thực tế, inventory, runbook và nội dung PR. |
| `docs/audits/auth-user-sport-pr.md` | Thêm | Bàn giao audit, log thực tế, inventory, runbook và nội dung PR. |
| `docs/audits/auth-user-sport-runbook.md` | Thêm | Bàn giao audit, log thực tế, inventory, runbook và nội dung PR. |
| `docs/audits/auth-user-sport-validation.txt` | Thêm | Bàn giao audit, log thực tế, inventory, runbook và nội dung PR. |
| `docs/audits/auth-user-sport.md` | Thêm | Bàn giao audit, log thực tế, inventory, runbook và nội dung PR. |
| `frontend/sporthub-user/src/admin/pages/permissions.jsx` | Sửa | Đồng bộ validation, API contract, quyền UI và log chỉ status/code. |
| `frontend/sporthub-user/src/admin/pages/sports.jsx` | Sửa | Đồng bộ validation, API contract, quyền UI và log chỉ status/code. |
| `frontend/sporthub-user/src/admin/pages/users.jsx` | Sửa | Đồng bộ validation, API contract, quyền UI và log chỉ status/code. |
| `frontend/sporthub-user/src/services/adminUserService.js` | Sửa | Upload đúng ID user thay vì avatar admin đang đăng nhập. |
| `frontend/sporthub-user/src/services/authz.js` | Sửa | Chặn token lỗi/hết hạn, bỏ merge quyền storage cũ. |
| `frontend/sporthub-user/src/services/sportService.js` | Sửa | Status filter, không che duration 0, giữ status update. |
| `frontend/sporthub-user/src/user/components/ModernAuthSlider.jsx` | Sửa | Giới hạn đăng ký và log không chứa Axios request/password/token. |
| `frontend/sporthub-user/src/user/pages/change-password.jsx` | Sửa | Đồng bộ validation, API contract, quyền UI và log chỉ status/code. |
| `frontend/sporthub-user/src/user/pages/profile.jsx` | Sửa | Đồng bộ validation, API contract, quyền UI và log chỉ status/code. |
| `frontend/sporthub-user/tests/authz.test.mjs` | Thêm | 6 frontend unit tests token/claims/expiry/storage. |
| `tests/NuGet.offline.config` | Thêm | Nguồn offline tường minh, không đọc NuGet.Config private. |
| `tests/OfflineValidation.targets` | Thêm | Fallback kiểm thử Swagger 10.2.3, không đổi dependency release. |
| `tests/Run-ModuleTests.ps1` | Thêm | Chạy build/test với MySQL riêng, cleanup server/process. |
| `tests/SportHub.ModuleTests/ModuleSuite.cs` | Thêm | 98 integration/helper scenarios có assertion HTTP/JWT/MySQL. |
| `tests/SportHub.ModuleTests/Program.cs` | Thêm | Tạo/drop database disposable, start/stop API, runner trả nonzero khi fail. |
| `tests/SportHub.ModuleTests/SportHub.ModuleTests.csproj` | Thêm | Console runner, tham chiếu EF cùng version API. |
| `tests/preflight-role-name.sql` | Thêm | SELECT read-only tìm role name dài/trùng trước migration. |
