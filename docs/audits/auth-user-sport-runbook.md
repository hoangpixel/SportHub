# Chạy và kiểm chứng Auth/User/Role/Permission/Sport

## Chạy ứng dụng

Yêu cầu: .NET SDK 10, Node/npm theo lockfile, MySQL 8. Chạy lệnh từ root repository. Không lưu key/connection string thật vào file tracked.

```powershell
dotnet restore SportHub.sln
dotnet build SportHub.sln --no-restore

# Cấu hình cho process hiện tại; không ghi vào Git.
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = '<connection string MySQL của bạn>'

# Optional ở Development; bắt buộc key riêng >=32 byte ngoài Development.
# Nếu bỏ qua ở Development, API tự sinh key và token hết hiệu lực sau restart.
$keyBytes = New-Object byte[] 64
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($keyBytes)
$env:Jwt__Key = [Convert]::ToBase64String($keyBytes)
$rng.Dispose()
$env:Cors__AllowedOrigins__0 = 'http://localhost:5173'
```

Trước khi nâng cấp database đang dùng, chạy các SELECT trong [preflight-role-name.sql](../../tests/preflight-role-name.sql). Cả hai kết quả phải rỗng. Migration mới thu hẹp `Roles.Name` thành varchar(50) và tạo unique index; không tự xử lý tên dài/trùng. Nhóm phải quyết định cách xử lý dữ liệu cũ trước khi apply. Kiểm thử trên bản sao DB trước; các lệnh dưới đây chưa được chạy vào database dùng chung trong đợt audit.

```powershell
dotnet ef database update --project backend/SportHub.API/SportHub.API
dotnet run --project backend/SportHub.API/SportHub.API --no-launch-profile --urls http://localhost:5170
```

API chỉ seed sau khi schema đã được chuẩn bị, không tự migrate database. Seed default grants chỉ áp dụng cho role mới; quyền admin đã sửa không bị thêm lại khi restart. Development có dummy data theo seeder hiện hành; ngoài Development không tạo dummy users. Production phải cấp key ổn định, connection string và CORS origins qua môi trường/secret manager.

Frontend:

```powershell
Set-Location frontend/sporthub-user
npm ci
# VITE_API_BASE_URL mặc định http://localhost:5170/api
npm run dev
```

`npm ci` cần mạng/cache đầy đủ; phiên audit dùng node_modules đã có và đã chạy build, không tuyên bố đã chạy lại npm ci.

## Kiểm thử tự động

Runner không thêm test framework mới: console executable dùng HTTP/JWT/MySQL thật và một số helper tests. Mỗi ca có assertion và runner trả exit code 1 nếu setup/test/cleanup lỗi. Test database có tên `sporthub_audit_<GUID>` do runner tự sinh, áp toàn bộ migrations và tự drop; tên DB từ connection string không được dùng để xóa dữ liệu có sẵn.

Lệnh chuẩn có mạng/cache dependency đầy đủ:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Run-ModuleTests.ps1 -StartIsolatedMySql
```

Script cần MySQL Server executable, mặc định `C:\Program Files\MySQL\MySQL Server 8.0`; dùng `-MySqlHome` nếu cài chỗ khác. Script tạo data directory mới bị Git ignore, chọn cổng ngẫu nhiên, bind loopback, start ẩn và shutdown server riêng trong finally. Không dùng MySQL service/database hiện hữu. Logs/ảnh fixture ở `.local-database`; không có token/password trong console output.

Fallback đã dùng trong sandbox của phiên audit:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tests/Run-ModuleTests.ps1 -Offline -StartIsolatedMySql
```

`-Offline` dùng `NuGet.offline.config`, chuyển APPDATA riêng cho process và import `OfflineValidation.targets` để dùng Swagger **10.2.3** đã cache. Dependency ứng dụng vẫn **10.3.0**. Đây chỉ là bằng chứng chức năng với fallback công khai, không phải xác nhận release bằng dependency chuẩn. Trước merge cần restore/build lại bình thường.

Nếu đã có MySQL **chỉ dành cho kiểm thử**, có thể bỏ `-StartIsolatedMySql` và cấp `SPORTHUB_TEST_MYSQL` qua environment. Tài khoản cần quyền tạo/drop database test; không đưa credential thật vào Git. Default runner chỉ trỏ loopback port 13307, không trỏ DB ứng dụng.

```powershell
dotnet test SportHub.sln --no-restore --no-build
# Hiện không có VSTest adapter: lệnh trên không discover 98 ca console tests.
# Bằng chứng 98 pass phải là output của Run-ModuleTests.ps1 / dotnet run.

Set-Location frontend/sporthub-user
node --test tests/authz.test.mjs
npm run build
```

## Ví dụ contract đã được integration tests kiểm tra

Các password trong ví dụ là dữ liệu kiểm thử giả. ID lấy từ response; không hardcode ID khi gọi bước kế tiếp.

Register:

```http
POST /api/auth/register
Content-Type: application/json

{"username":"audit_user","email":"audit_user@example.test","password":"Password123!","fullName":"Test Person"}
```

Trả 201, các field `id` (integer), `username`, `email`, `role`=`USER`. Fixture thực tế được lưu trong [validation log](auth-user-sport-validation.txt). Request trùng username/email trả 409 `{ "message": "Username đã tồn tại." }` hoặc thông báo email tương ứng; null/whitespace/short password trả 400.

Login và profile:

```http
POST /api/auth/login
Content-Type: application/json

{"usernameOrEmail":"audit_user@example.test","password":"Password123!"}
```

200 `LoginResponse`: `accessToken`, `userId`, `username`, `email`, `avatarUrl`, `roles`, `permissions`. Dùng `accessToken` trong header Authorization; không log token.

```http
GET /api/users/me
Authorization: Bearer <accessToken>

PUT /api/users/me
Authorization: Bearer <accessToken>
Content-Type: application/json

{"fullName":"Updated Person","phone":"0912345678","city":"Hanoi","address":"Address","gender":"Nam"}
```

200 `UserMeResponse` gồm profile và role/permission hiện hành, không có password hash. PUT profile vẫn có semantics replace các field nullable như trước; avatar chỉ đổi nếu URL không rỗng.

```http
PUT /api/users/me/password
Authorization: Bearer <accessToken>
Content-Type: application/json

{"oldPassword":"Password123!","newPassword":"ChangedPassword123!","confirmNewPassword":"ChangedPassword123!"}
```

200 `{ "message": "Đổi mật khẩu thành công." }`. Token cũ trả 401 ở request tiếp theo; đăng nhập bằng password mới. Alias `confirmPassword` cũng được chấp nhận; thiếu confirmation/sai old/mismatch trả 400.

Sport (dùng token có CREATE_SPORT/UPDATE_SPORT/VIEW_SPORTS):

```http
POST /api/admin/sports
Authorization: Bearer <adminAccessToken>
Content-Type: application/json

{"name":"Audit Sport","defaultMatchDurationMinutes":15,"status":"INACTIVE","iconUrl":"/images/test.png"}
```

201 `SportResponse` giữ `status=INACTIVE`, `defaultMatchDurationMinutes=15`. Trùng tên 409; duration 0/âm, status ngoài ACTIVE/INACTIVE, URL javascript/data trả 400. Public `GET /api/sports` vẫn trả array và vẫn giữ visibility hiện hành (bao gồm inactive); không đổi business rule khi chưa được nhóm chốt.

```http
GET /api/admin/sports?page=1&size=1&keyword=Audit&status=INACTIVE
Authorization: Bearer <adminAccessToken>
```

200 `{page,size,totalItems,totalPages,items}`; page 1-based, size 1–100. Admin users có cùng pagination và thêm filters role/status.

Upload dùng multipart field `file` vào `PUT /api/users/me/avatar`, `PUT /api/admin/users/{id}/avatar` hoặc `PUT /api/admin/sports/{id}/image`. Chỉ JPG/PNG/WEBP ≤5MB; không tin MIME client. User upload trả UserMeResponse, admin user upload trả AdminUserResponse, Sport upload trả SportResponse. Chưa có xác nhận Azure thực tế trong phiên audit.

Role permission:

```http
POST /api/admin/roles
Authorization: Bearer <adminAccessToken>
Content-Type: application/json

{"name":"AUDIT_EDITOR","permissions":["VIEW_USERS","CREATE_USER","UPDATE_USER"]}
```

201 `RoleResponse`. `PUT /api/admin/roles/{id}/permissions` với `{ "permissions": [] }` gỡ hết grants; token cũ lập tức mất permission ở API. Unknown/null list/null entry trả 400, không ghi dở dang. Tài khoản chỉ CREATE_USER/UPDATE_USER không thể gửi role ADMIN hoặc status BANNED qua body để bỏ qua quyền chuyên biệt.

## Nguồn kỹ thuật đối chiếu

Signature validation và giới hạn upload được đối chiếu với [ASP.NET Core file uploads](https://learn.microsoft.com/en-us/aspnet/core/mvc/models/file-uploads?view=aspnetcore-10.0). Việc kiểm tra tài khoản sau xác thực JWT sử dụng event được mô tả trong [JwtBearerEvents](https://learn.microsoft.com/en-us/dotnet/api/microsoft.aspnetcore.authentication.jwtbearer.jwtbearerevents?view=aspnetcore-10.0). Đây là căn cứ kỹ thuật; business rules được đối chiếu DBML/DOCX trong repo.
