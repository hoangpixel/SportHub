# SportHub — Fresh clone trên Windows PowerShell

20/11/2026 — hướng dẫn source/offline. **Chưa xác minh cài mới trên MySQL thật.** Các bước tải dependency, tạo schema, startup và đăng ký user bên dưới là để owner thực hiện sau khi phê duyệt; không được thực thi trong đợt audit offline.

Không dùng quy trình này cho `sporthub_manual_test`, `sporthub`, `sporthub_rs_e2e`, `sporthub_rs_e2e_phase143b`. Season 1 đã nghiệm thu không cần chạy lại. Không lấy database có dữ liệu/không rõ nguồn gốc làm fresh database.

## 1. Máy mới và clone

- Windows PowerShell 5.1 hoặc PowerShell 7, Git, .NET SDK **10.x**.
- Node **20.19+ thuộc nhánh 20, hoặc 22.12+** theo engines của Vite/plugin trong lockfile; môi trường audit dùng Node 24.20.0, npm 11.19.0. Dùng npm và `frontend/sporthub-user/package-lock.json`, không trộn npm/pnpm.
- MySQL **8.0** với InnoDB; tham chiếu môi trường owner 8.0.46. Source supplemental dùng tên bảng hoa/thường lẫn nhau, nên yêu cầu **`lower_case_table_names=1`**. Nếu server không đáp ứng, STOP để review compatibility; không đổi setting toàn server hay tái tạo database khác để ép chạy.
- MySQL Workbench cho DBA là tùy chọn. Development local cho phép root hoặc account riêng; ngoài phạm vi này dùng runtime account giới hạn quyền.

```powershell
git clone --branch feat/rank-seasons '<REPOSITORY_URL>' SportHub
Set-Location SportHub
git status --short
dotnet --version
node --version
npm.cmd --version
```

**Điểm dừng Git:** kiểm tra commit/PR bàn giao có đủ migration peak-hour/supplemental + Designer, helpers và 10 PNG rank. Local commit hoặc source trên máy owner không chứng minh remote đã có chúng; chỉ clone commit đã được owner duyệt và publish đầy đủ.

## 2. Restore/build trước database

Các lệnh restore/install có thể tải package; audit chỉ build/test bằng dependency đã có ở máy hiện tại, chưa chứng minh clean restore trên máy mới.

```powershell
$api = 'backend/SportHub.API/SportHub.API/SportHub.API.csproj'
dotnet restore $api
if ($LASTEXITCODE -ne 0) { throw 'STOP: restore backend failed' }
dotnet build $api -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'STOP: build backend failed' }

Push-Location frontend/sporthub-user
try {
    npm.cmd ci
    if ($LASTEXITCODE -ne 0) { throw 'STOP: npm ci failed' }
    node --test --test-concurrency=1 tests/*.test.mjs
    if ($LASTEXITCODE -ne 0) { throw 'STOP: frontend tests failed' }
    npm.cmd run build
    if ($LASTEXITCODE -ne 0) { throw 'STOP: frontend build failed' }
} finally { Pop-Location }
```

EF Design/Tools packages là **10.0.11**, MySql.EntityFrameworkCore **10.0.9**. Repo chưa pin local EF tool hoặc global.json. Cài `dotnet-ef` 10.0.11 nếu chưa có (`dotnet tool install --global dotnet-ef --version 10.0.11`); nếu đã có, kiểm tra `dotnet ef --version` trước, không ép thay tool global của dự án khác. Patch 10.0.13 từng dùng được không phải bằng chứng mọi lỗi EF là version mismatch.

## 3. Cấu hình Development không in secret

Project đã có UserSecretsId; không cần chạy `user-secrets init`. Không `user-secrets list`, không đặt password/JWT literal vào command line hoặc frontend `VITE_*`.

Cách đơn giản là Visual Studio → project SportHub.API → **Manage User Secrets** và nhập local private values. Hoặc PowerShell dùng secure prompt → JSON stdin (không bật transcript/debug capture):

```powershell
$api = 'backend/SportHub.API/SportHub.API/SportHub.API.csproj'
function Read-SportHubPrivateText([string]$Prompt) {
    $secure = Read-Host $Prompt -AsSecureString
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer); $secure.Dispose() }
}
function Set-SportHubPrivateSetting([string]$Key) {
    $value = Read-SportHubPrivateText "Nhập $Key (không hiển thị)"
    $previousEncoding = $OutputEncoding
    try {
        $OutputEncoding = [System.Text.UTF8Encoding]::new($false)
        @{ $Key = $value } | ConvertTo-Json -Compress | dotnet user-secrets set --project $api
        if ($LASTEXITCODE -ne 0) { throw 'STOP: user-secret save failed' }
    } finally { $value = $null; $OutputEncoding = $previousEncoding }
}
Set-SportHubPrivateSetting 'ConnectionStrings:DefaultConnection'
Set-SportHubPrivateSetting 'Jwt:Key'
```

Connection string nhập ở prompt phải là **database Development mới đã được DBA duyệt**, account root hoặc account riêng cho Development local (command demo legacy vẫn yêu cầu principal riêng). Ví dụ cấu trúc, không phải credential dùng được: `Server=localhost;Port=3306;Database=<APPROVED_NEW_DB>;User ID=<RUNTIME_ACCOUNT>;Password=<PRIVATE>;Pooling=false;AllowLoadLocalInfile=false;`. JWT key riêng ít nhất 32 byte. User Secrets là local plaintext store được bảo vệ bằng quyền filesystem, không phải vault mã hóa; không chép file này vào repository/evidence.

Thiết lập an toàn trong terminal API (chỉ override process hiện tại):

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:RankSeasons__Finalization__Mode = 'Disabled'
$env:RankSeasons__LifecycleScheduler__Enabled = 'false'
$env:DemoSeed2026__Enabled = 'false'
$env:DemoSeed2026__AutoSeedOnStartup = 'false'
$env:AzureStorage__ConnectionString = ''
$env:Jwt__Issuer = 'SportHub.API'
$env:Jwt__Audience = 'SportHub.Client'
```

Trước chạy, kiểm tra private cấu hình không còn `Jwt:E2ETtlSeconds`, stale CLI/environment overrides hoặc opt-in từ phiên test khác. Không in giá trị các providers. Nếu có override chưa rõ, STOP và review local settings.

Database/JWT là cấu hình cần cho auth/backend. Development thiếu Jwt:Key có thể sinh key tạm, token mất hiệu lực sau restart; key ổn định local phù hợp hơn. Azure không bắt buộc: connection string rỗng dùng `LocalStorageService`, upload lưu vào `wwwroot/uploads` và cần quyền ghi thư mục. GoogleAuth/Mail/PasswordReset/SupportEmail keys hiện chưa có implementation đọc trong source C#, không cần Gmail để login/password thường hoạt động. Không hiểu các keys dự phòng là tính năng đã triển khai.

Development có thể dùng [quickstart `.env`](../../README.md#development-dotenv): API và EF factory cùng đọc `ConnectionStrings__DefaultConnection`, AzureStorage/Jwt với ưu tiên **CLI > process environment > .env > User Secrets > appsettings**. Key có mặt trong `.env` thắng User Secrets cũ, kể cả khi khai báo rỗng. Production bỏ qua DB key từ `.env`; Azure/JWT ngoài Development giữ fallback thấp như trước. Factory `--offline-schema` vẫn không đọc config/secret files. `.env` chỉ load hai key auto-seed Development `DemoAccounts__AutoSeedOnFreshDatabase` và `DemoAccounts__SharedPassword`, không load opt-in của hai lệnh Seeder cũ hoặc Google/OTP/Mail; `.env.example` giữ các phần planned với placeholder, **PLANNED / NOT IMPLEMENTED**. Không copy đè `.env` riêng hoặc in secret để kiểm tra. Hướng dẫn User Secrets phía trên là lựa chọn thay thế; nếu dùng nó, bỏ key trùng khỏi `.env` hoặc chủ động dùng process/CLI override.

## 4. Schema mới — chỉ sau owner phê duyệt

Auto-bootstrap 23 accounts là tùy chọn Development riêng: xem [hướng dẫn `.env`](../../README.md#development-dotenv). Đặt `DemoAccounts__AutoSeedOnFreshDatabase=true` và password riêng sau khi migrations đã hoàn tất trên DB local fresh được duyệt, dùng root hoặc account khác. Metadata visibility phải được chứng minh qua grants trực tiếp trên target hoặc global TRIGGER/ALL PRIVILEGES hiện có, không suy từ username; unresolved roles/revokes vẫn bị từ chối. Loader chỉ nhận hai auto key đó trong Development; không bật legacy commands hoặc tạo business data. Partial/UNKNOWN/pending journal hay DB đã có dữ liệu không được tự adopt; giữ evidence để owner review. Default thiếu/false vẫn chỉ startup Role/Permission như trước. EF factory không seed accounts.

**STOP trước mọi DB write nếu chưa có approval.** Owner/DBA xác nhận database mới riêng, 0 objects, không phải protected database; effective principal, MySQL version, case setting, InnoDB, binary logging và dependency scope. Không sao chép dữ liệu cũ.

Phân tách hai identity:

- **DBA/deployment một lần:** tạo database/account được duyệt, CREATE/ALTER/INDEX/REFERENCES/TRIGGER/CREATE TEMPORARY TABLES và các DML đúng migration. Migration 18 có temporary admission table; V004 có backfill UPDATE trên supplemental tables vừa tạo. Với `log_bin=1`, `log_bin_trust_function_creators=0`, trigger DDL có thể yêu cầu DBA capability đặc biệt. DBA thực hiện deployment theo policy hiện có; không cấp SUPER/admin cho API, không đổi global server setting để vượt lỗi. Lỗi 1419/1227 hoặc thiếu metadata visibility → STOP.
- **Runtime:** SELECT và DML theo API/trigger thực sự được sử dụng, không CREATE/ALTER/DROP/TRIGGER/GRANT/ADMIN. Bootstrap cần INSERT vào Roles/Permissions/RolePermissions; auth cần Users/UserProfiles/UserRoles và các cập nhật thực tế của auth. Locking reads cần quyền theo bảng: `Sports ... FOR UPDATE` cần SELECT cùng ít nhất quyền phù hợp cho locking read (workflow đã review dùng UPDATE trên Sports); guard quản trị cần locking Roles/Users, và FOR SHARE trên grant graph. MySQL phải được DBA kiểm chứng theo exact statements, không dùng ALL ON *.*. Snapshot/audit protected tables không tự cấp write chỉ để chạy ứng dụng thường.

Sau deployment review DEFINER, SQL_MODE, trigger body/side effects và FK inbound/outbound, kể cả cross-schema metadata. Định nghĩa không ghi DEFINER sử dụng identity tạo trigger; không mặc nhiên approve DBA definer vì body match source. Giữ private metadata local.

**Một chiến lược cho database mới:** EF migrations 1–19, gồm `PersistCourtPricePeakHours` và migration cuối `20261119120000_ManageSupplementalRankedSchema` embed đúng V003 → V004 → V005, pin hash. Supplemental migration từng là thứ 18 trước integration; dùng exact ID thay vì suy từ số thứ tự. Không chạy SQL bổ sung riêng, không dùng legacy manual ExportSchema (chỉ xuất 17). Không xóa 4 historical migrations bị csproj loại khỏi compile, không tự add migration mới khi clone.

Owner có thể cho DBA dùng EF CLI trong process riêng với deployment connection nhập kín; không lưu deployment credential thành runtime User Secret:

```powershell
# CHỈ sau approval exact target/principal, từ repo root.
# Cần hàm Read-SportHubPrivateText ở phần 3, trong terminal riêng này.
$api = 'backend/SportHub.API/SportHub.API/SportHub.API.csproj'
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = Read-SportHubPrivateText 'Deployment connection đã được DBA duyệt'
try {
    dotnet ef database update 20261119120000_ManageSupplementalRankedSchema --configuration Release --no-build --context AppDbContext --project $api --startup-project $api
    if ($LASTEXITCODE -ne 0) { throw 'STOP: migration failed; review durable DDL state, do not retry blindly' }
} finally { Remove-Item Env:ConnectionStrings__DefaultConnection -ErrorAction SilentlyContinue }
```

Audit **không chạy lệnh trên**. Root connection chỉ được dùng cho Development local được owner cho phép; DBA có thể chọn deployment tooling được duyệt thay CLI. Nếu xuất SQL cho Workbench, compound triggers cần review delimiter/client boundaries trước execution. Không chạy thẳng generic SQL export chỉ vì file sinh được.

MySQL DDL không atomic: mất kết nối/lỗi giữa migration phải review durable state, không reset/drop/retry mù. Migration 18 từ chối supplemental tables đã tồn tại và Down bị chặn. Database manual đã có 17 + SQL riêng **không có adoption được duyệt**, không insert EF history giả để né guard.

Post-deployment expected inventory từ source: **19 history entries, 33 application tables + history = 34, 23 triggers**; kiểm tra exact indexes/FK/body/engine/collation, không chỉ counts. Source có 69 FK declarations; actual dependencies cần DBA xác minh, không lấy kết quả E2E cũ làm PASS cho fresh DB.

## 5. Start API + React — startup có ghi bootstrap

Chỉ sau schema/grants được kiểm tra và owner cho phép startup bootstrap:

```powershell
# Terminal API với runtime User Secrets và safe process settings ở phần 3.
# Không còn ConnectionStrings__DefaultConnection deployment override.
dotnet run --project backend/SportHub.API/SportHub.API/SportHub.API.csproj -c Release --no-restore --no-launch-profile --urls http://localhost:5170
```

Expected: API localhost:5170, Swagger `/swagger`; không có lỗi Auth/Role/Permission bootstrap. Development hiện log lỗi bootstrap rồi vẫn có thể listen: **port mở không chứng minh setup thành công**; gặp lỗi này phải STOP review schema/grants, không cấp ADMIN để chữa.

```powershell
# Terminal React, từ repo root
Set-Location frontend/sporthub-user
$env:VITE_API_BASE_URL = 'http://localhost:5170/api'
npm.cmd run dev -- --host localhost --port 5173 --strictPort
```

Vào `http://localhost:5173`. CORS phải cho phép origin này; thay host/port cần review `Cors:AllowedOrigins`. API có HTTPS redirection; nếu máy cấu hình HTTPS port/cert, dùng launch profile https/cert được tin cậy và chỉnh API base URL cùng scheme. Không tắt TLS/authorization để né lỗi. `VITE_API_BASE_URL` được bake khi build; build lại nếu đổi production URL.

## 6. Bootstrap, ADMIN đầu tiên, test chức năng

- Startup chỉ RoleSeeder → PermissionSeeder trong transaction: đủ 43 permissions, 4 roles. USER 12, OWNER 18, STAFF 14, ADMIN 41; defaults chỉ áp dụng cho role tạo trong lần đó. Không đụng custom mapping, không nâng tài khoản, không tự tạo ADMIN.
- Đăng ký qua React `/register` hoặc API `/api/auth/register`, PasswordHasher xử lý credential, role duy nhất mặc định USER. Đăng nhập với credential chủ tài khoản đã tạo; không có user01/admin01/password mặc định.
- **ADMIN đầu tiên: owner action required.** Fresh DB chưa có actor được cấp `UPDATE_USER_ROLES`, nên không thể tự bootstrap ADMIN qua endpoint có authorization. Sau khi owner đăng ký identity qua auth API, DBA cần một quy trình assignment riêng được phê duyệt: xác minh exact target + UserId/username + RoleId ADMIN + current assignments rồi cấp duy nhất UserRoles cho identity đó, có before/after evidence. Không copy hash, không tạo ADMIN với password hardcoded, không tự nới policy. Hướng dẫn này không thực hiện hoặc ngầm phê duyệt SQL assignment. Nếu chưa duyệt bước này, quản trị vẫn BLOCKED; auth USER có thể kiểm thử.
- **Lựa chọn demo đồ án được bổ sung:** trên database Development mới `sporthub_development` đã được owner duyệt riêng, explicit `--seed-demo-accounts` có thể bootstrap 20 USER + ADMIN/OWNER/STAFF bằng PasswordHasher và shared password cấu hình. Xem [README: 23 demo accounts](../../README.md#khởi-tạo-23-demo-accounts--chỉ-sau-ownerdba-phê-duyệt). Không dùng workflow này cho database khác/production hoặc để reset account đã có. Startup bình thường vẫn không tạo ADMIN; đây là đường opt-in riêng, không phải bypass authorization của API.
- `MANAGE_RANK_SEASONS` và `FINALIZE_RANK_SEASONS` **không** nằm trong role defaults. ADMIN không tự có quyền reset. Role custom MANUAL_SEASON_MANAGER không được seed và không được sao chép từ sandbox cũ.
- Sau đổi role/grants, backend rehydrate current DB roles/permissions qua `CurrentAccountJwtEvents`; đăng nhập lại để menu/frontend nhận token mới. Kế hoạch test quản trị: USER bị 403; ADMIN có exact grant được 200; thu hồi grant cho actor test riêng → request bị từ chối; self role elevation bị từ chối; stale expected set trả 409. Chỉ kiểm thử mutation khi scope đã được duyệt riêng.

## 7. Demo và Finalization là tùy chọn riêng

Không cần DemoSeeder để ứng dụng chạy. Demo command tạo tối đa 20 USER, ranks và một current UPCOMING season qua services; có thể tạo Football khi actor có quyền. Không tạo teams/tournaments/results/historical snapshots hoặc ADMIN. Cần bootstrap và actor có current `MANAGE_RANK_SEASONS`, thêm `CREATE_SPORT` nếu tạo Football.

Chỉ sau owner approval riêng cho **`localhost:3306/sporthub_development`**, effective principal `sporthub_manual_demo@localhost`, cấu hình keys/20 password secrets và journal mới theo [demo guide](rank-seasons-development-demo-2026-guide.md), [development quickstart](development-database-quickstart.md). Bắt buộc `DemoSeed2026:Database`, Enabled, OwnerApproval khớp target, ApprovalReference, ActorUserId, SportId/CreateFootball, duration 360, absolute durable JournalDirectory; `Pooling=false;AllowLoadLocalInfile=false`, Development; Finalization/Scheduler Disabled. Chỉ development target cho AutoSeedOnStartup. Không đổi allowlist để dùng database tên tùy ý.

Sau đủ approval, owner có thể chạy explicit `dotnet run --project backend/SportHub.API/SportHub.API/SportHub.API.csproj --no-launch-profile -- --seed-demo-2026` trong Development đã cấu hình. Sau thành công tắt Enabled/AutoSeedOnStartup. UNKNOWN/pending journal → STOP reconciliation; không tạo journal khác hoặc replay. Không sử dụng command trên manual sandbox đã có dữ liệu nghiệm thu.

**Manual Finalize:** admin có permission riêng, EndAt/evidence/version/fingerprint hợp lệ, runtime scope được phê duyệt mới có thể complete/finalize và snapshot/reset. Clone mặc định Disabled; không bật ControlledManualSandbox từ guide này.

**Scheduler:** mặc định false; khi được duyệt riêng hiện chỉ cho isolated E2E target, ACTIVATE UPCOMING hợp lệ hoặc chuyển ACTIVE hết hạn sang CLOSING. Không tự Finalize/reset Elo. Readiness/preview không cấp quyền hoặc tự kích hoạt runtime.
