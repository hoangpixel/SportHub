# SportHub .NET — Hướng dẫn setup và chạy dự án

Tài liệu dành cho thành viên nhóm mới dùng **Windows + PowerShell**. Thực hiện theo thứ tự A–N; các lệnh ghi rõ thư mục chạy. Các mục E–H dùng chung một terminal tại repository root để giữ biến/helper; nếu mở terminal khác, khai báo lại helper, không tạo lại JWT key đang dùng.

**Trạng thái kiểm chứng:** source và các lệnh đã được đối chiếu offline. Lượt triển khai 23 accounts trước đó có backend **457 PASS / 1 MySQL SKIP**, solution Release build PASS; frontend gần nhất **214 PASS**. Đây là kết quả lịch sử, không phải lần chạy mới của tài liệu này. Fresh schema và 23-account command **CHƯA XÁC MINH TRÊN MYSQL THẬT**. Chỉ chạy các bước ghi sau khi owner/DBA duyệt database Development mới.

## Mục lục

- [Chạy nhanh Development bằng .env](#development-dotenv)
- [A. Giới thiệu](#a-gioi-thieu)
- [B. Công cụ cần cài](#b-cong-cu)
- [C. Clone và thư mục làm việc](#c-clone)
- [D. Chuẩn bị MySQL](#d-mysql)
- [E. Tạo JWT Secret](#e-jwt)
- [F. Cấu hình backend](#f-cau-hinh)
- [G. Triển khai schema](#g-schema)
- [H. Khởi tạo 23 tài khoản demo](#h-demo)
- [I. Chạy backend](#i-backend)
- [J. Chạy frontend](#j-frontend)
- [K. Đăng nhập và kiểm thử chức năng](#k-dang-nhap)
- [L. Chạy tests](#l-tests)
- [M. Build](#m-build)
- [N. Xử lý lỗi](#n-loi)
- [Phụ lục: kiến trúc, API, Git và tài liệu](#o-tham-khao)

<a id="development-dotenv"></a>
## Chạy nhanh Development bằng .env

Sau khi clone/cài dependencies, dùng **database Development mới, rỗng đã được owner/DBA cho phép**, không dùng database đã có 17 migrations + supplemental SQL hoặc dữ liệu nghiệm thu. Từ repository root:

```powershell
Set-Location .\backend\SportHub.API\SportHub.API
# Chỉ tạo mẫu khi chưa có file riêng; không ghi đè .env đang dùng.
if (-not (Test-Path -LiteralPath .env)) {
    Copy-Item -LiteralPath .env.example -Destination .env
}
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
```

Mở `.env` bằng editor, điền `ConnectionStrings__DefaultConnection` với tên database/account được duyệt và password riêng. Không lưu secret vào `.env.example`, Git hoặc command history. Nếu muốn JWT ổn định qua các lần restart, điền `Jwt__Key` riêng ít nhất 32 byte; để trống thì Development sinh key tạm. Chạy tiếp **sau khi được duyệt DB write**:

```powershell
dotnet ef database update
dotnet run
```

Hai lệnh dùng cùng loader và connection string trong `.env`. Nếu chỉ sửa tên database trong file này, User Secrets cũ không ghi đè nó. Precedence Development: **CLI > process environment > .env > User Secrets > appsettings**; process/CLI overrides còn tồn tại vẫn thắng, kể cả giá trị rỗng. Sửa `.env` cần khởi động lại process/lệnh EF. Có thể dùng User Secrets thay `.env` bằng cách bỏ key tương ứng khỏi `.env`.

Migration cần quyền triển khai schema/trigger đã được DBA chuẩn bị; lỗi quyền hoặc binary logging phải dừng để DBA review, code không tự cấp quyền/đổi server settings. Mỗi lần `dotnet run` đọc EF migration history và dừng nếu thiếu hoặc có migration ID không thuộc chain hiện tại; ứng dụng không tự áp dụng migration. Nếu kiểm tra đạt, startup mặc định chỉ seed Role/Permission. Workflow legacy vẫn cần opt-in riêng; auto-bootstrap 23 accounts là tùy chọn riêng bên dưới. Giữ Finalization/Scheduler mặc định tắt. Production không đọc database credential từ `.env`. Các mục chi tiết bên dưới vẫn là hướng dẫn thay thế bằng User Secrets/deployment riêng, không cần thực hiện cả hai cách.

### Trợ lý AI với Gemini

Chạy `./scripts/start-local.ps1` trong PowerShell từ thư mục gốc để mở API và frontend. Trợ lý Development dùng Gemini theo cấu hình trong `.env` của backend. [Hướng dẫn cấu hình và kiểm thử](docs/operations/local-ai-assistant.md)

### Thanh toán payOS thật khi chạy local

Sau khi pull code, chạy `dotnet ef database update` trên database Development của mình. Thêm các biến sau vào `.env` của API, thay placeholder bằng thông tin từ kênh payOS .NET được phép sử dụng.

```ini
Payment__PayOS__Enabled=true
Payment__PayOS__ClientId=<PAYOS_CLIENT_ID>
Payment__PayOS__ApiKey=<PAYOS_API_KEY>
Payment__PayOS__ChecksumKey=<PAYOS_CHECKSUM_KEY>
Payment__PayOS__FrontendUrl=http://localhost:5173
```

Chạy backend ở cổng 5170 và frontend ở cổng 5173. Đăng nhập Customer, tạo booking, rồi mở VietQR hoặc Hosted Checkout. Chuyển đúng số tiền trong hạn giữ chỗ. Frontend đọc trạng thái mỗi 3 giây, còn backend đối soát payOS mỗi 8 giây kể cả khi đã đóng trang. Thành viên chạy local chỉ cần giữ backend hoạt động. Webhook là tùy chọn khi demo và kênh dùng chung chỉ lưu một URL, nên hãy giữ URL đã được nhóm cấu hình. Xem [hướng dẫn payOS](docs/PAYOS_SETUP.md).

### Tự tạo 23 demo accounts trên database đủ điều kiện

Ứng dụng dùng trực tiếp `ConnectionStrings:DefaultConnection` theo precedence cấu hình hiện có. Không có OwnerApproval, ApprovalReference hoặc danh sách host/port/database/username được phép. Có thể cấu hình bất kỳ MySQL target hợp lệ; việc kết nối vẫn phụ thuộc credentials và quyền MySQL. Seed commands vẫn là thao tác Development có opt-in riêng.

```ini
DemoAccounts__AutoSeedOnFreshDatabase=true
DemoAccounts__SharedPassword=<DEVELOPMENT_DEMO_PASSWORD>
```

Thay placeholder password bằng mật khẩu demo do người vận hành cấu hình; không có fallback trong source và không ghi password vào `.env.example`. Fresh bootstrap yêu cầu target có cấu hình `Server`, `Port`, `Database`, `User ID`; dùng TCP, `Pooling=false`, `AllowLoadLocalInfile=false`. Các giá trị host/database/username không bị allowlist; MySQL xác thực credentials và grants khi mở kết nối. Kết nối EF thông thường giữ pooling theo cấu hình và luôn tắt `AllowLoadLocalInfile`; điều kiện riêng của bootstrap không áp dụng khi auto-bootstrap tắt.

Mọi lần khởi chạy API bình thường bằng `dotnet run` kiểm tra exact applied migration chain trước khi khởi tạo startup data. Khi auto-bootstrap bật, initializer còn kiểm tra actual database/principal/server, 34 InnoDB tables, visibility 23 triggers và không trigger trên bảng sẽ ghi; **mọi bảng nghiệp vụ phải rỗng**, kể cả User/Rank/Season/Team/Tournament/Match/Sport/chat/booking và supplemental data. Chỉ Roles/Permissions/RolePermissions/EF history được coi là catalog. Trước lần seed cần direct grant TRIGGER trên toàn database target hoặc global TRIGGER/ALL PRIVILEGES hiện có (ví dụ root), không dựa vào username hoặc quyền qua role/revoke chưa giải được, để không bỏ sót trigger bị ẩn. Không cần cấp global grants cho account khác chỉ để bootstrap. Thiếu metadata privilege hoặc schema sai phải dừng nhờ DBA, không nới guard hay tự cấp quyền để chạy. COMPLETE verification không yêu cầu giữ quyền TRIGGER nếu DBA đã thu hẹp quyền sau bootstrap.

MySQL root không tự tạo application role bypass trong SportHub. Theo `DefaultRolePermissions`, ADMIN nhận toàn bộ catalog, gồm `MANAGE_RANK_SEASONS` và `FINALIZE_RANK_SEASONS`; USER/OWNER/STAFF không nhận hai quyền này theo mặc định. Có quyền FINALIZE vẫn không vượt qua mode, scope, lifecycle, evidence hoặc concurrency guards; Finalization/Scheduler mặc định Disabled. Auto-seed yêu cầu season automation Disabled; nếu sau này owner phê duyệt runtime finalization riêng thì tắt auto-seed trước.

Trong một transaction SERIALIZABLE, seeder tái sử dụng RoleSeeder/PermissionSeeder và PasswordHasher để tạo `user01`–`user20` USER, `admin01` ADMIN, `owner01` OWNER, `staff01` STAFF. Không tạo Sport/Rank/Season/đội/giải/trận; ADMIN nhận role matrix đầy đủ, còn các role khác chỉ nhận quyền trong matrix tương ứng. Sau đó nhóm tự tạo dữ liệu nghiệp vụ qua UI/API. Không tự sửa user đã tồn tại.

Journal riêng lưu ở `<API content root>/.local-database/fresh-demo-accounts/<endpoint-hash>/`, không chứa password và bị Git ignore. Khóa file + cùng MySQL named lock với workflow cũ chống bootstrap đồng thời; journal lưu IN_PROGRESS/exact IDs trước COMMIT rồi COMPLETE. Các lần chạy sau chỉ kiểm tra COMPLETE và đúng 23 IDs/usernames; cho phép dữ liệu nghiệp vụ mới sau bootstrap, không đổi password/role/profile hoặc repair catalog.

**FAIL CLOSED:** mọi bảng nghiệp vụ phải rỗng, schema và exact migration chain phải khớp, triggers phải được kiểm kê đầy đủ, và journal phải thuộc đúng configured endpoint. Không seed lại database có dữ liệu; không xóa/đổi journal để vượt UNKNOWN hoặc pending state. Những kiểm tra này độc lập với việc target có được chấp nhận hay không. Legacy seed journal được cấu hình cùng lúc sẽ chặn fresh auto-bootstrap để tránh nhập nhằng journal authority.

Không khai báo hoặc đặt `AutoSeedOnFreshDatabase=false` sẽ bỏ qua riêng fresh demo initializer; migration verification và startup Role/Permission vẫn chạy. Hai lệnh `--seed-demo-accounts`/`--seed-demo-2026` giữ nguyên admission; không bật auto mode cùng chúng hoặc cùng các seed opt-ins cũ. Production không load hai key này từ `.env`; explicit process opt-in ngoài Development bị từ chối. Không tự chạy migration, Finalization hoặc Scheduler. Thực thi MySQL thực tế vẫn cần kiểm chứng riêng trên database fresh được duyệt.

<a id="a-gioi-thieu"></a>
## A. Giới thiệu

SportHub hỗ trợ quản lý cơ sở/sân thể thao, đặt và vận hành sân, đội/giải đấu, trận đấu và xếp hạng theo mùa. Backend là **ASP.NET Core .NET 10 + EF Core + MySQL**; frontend là **React/JSX + Vite**. Backend cung cấp API, frontend gọi API qua HTTP; chạy một bên không tự chạy bên còn lại.

```text
SportHub/
├── SportHub.sln
├── backend/SportHub.API/SportHub.API/       # Entry project: SportHub.API.csproj
├── backend/SportHub.API.Tests/             # Backend xUnit
├── frontend/sporthub-user/                 # React, package.json + package-lock.json
├── docs/database/versions/                 # SQL nguồn được migration 18 embed
├── docs/operations/                        # Hướng dẫn vận hành chi tiết
├── docs/audits/                            # Evidence và giới hạn kiểm chứng
├── scripts/                               # Công cụ có scope/approval riêng
└── tests/                                 # Các verification harness, không tự chạy
```

Google Login, Forgot Password OTP và Gmail SMTP **CHƯA TRIỂN KHAI** trong .NET. Keys được chuẩn bị cho tương lai không có nghĩa tính năng đang hoạt động.

<a id="b-cong-cu"></a>
## B. Công cụ cần cài

| Công cụ | Yêu cầu và cách chuẩn bị |
|---|---|
| .NET | Cài **.NET SDK 10.x**, không chỉ runtime. Project target `net10.0`; môi trường audit dùng SDK 10.0.401 |
| Node.js/npm | Node **22.12+** hoặc nhánh 24 đã dùng trong audit; cài kèm npm. Lockfile Vite/plugin yêu cầu `^20.19.0 || >=22.12.0` |
| MySQL | MySQL Server **8.0**, InnoDB, TCP localhost:3306; môi trường tham chiếu 8.0.46. Yêu cầu case setting xem mục D |
| Git | Git for Windows, có `git` trong PATH |
| PowerShell | Windows PowerShell 5.1 hoặc PowerShell 7 |
| IDE | Visual Studio hoặc VS Code với hỗ trợ C# là tùy chọn; CLI bên dưới không cần IDE |
| MySQL Workbench | Tùy chọn cho owner/DBA quản lý database/account/schema |

Cài từ nhà phát hành tương ứng, giữ tùy chọn thêm CLI vào PATH; sau cài mở terminal mới. Cấu hình MySQL service bằng installer/DBA, không đổi server có dữ liệu để ép tương thích.

**PowerShell, thư mục bất kỳ — chỉ kiểm tra công cụ, không kết nối DB:**

```powershell
git --version
dotnet --version
node --version
npm.cmd --version
mysql --version  # Nếu MySQL CLI đã được thêm vào PATH
```

Repo chưa có `global.json` hoặc local EF tool manifest. EF Design/Tools packages hiện **10.0.11**, provider `MySql.EntityFrameworkCore` **10.0.9**. Kiểm tra `dotnet ef --version`; nếu chưa có EF CLI, cài một lần:

```powershell
dotnet tool install --global dotnet-ef --version 10.0.11
```

Nếu đã có EF 10.x khác patch, review lỗi thực tế trước, không mặc định coi patch mismatch là nguyên nhân hoặc tự thay global tool của dự án khác. Restore/install cần Internet hoặc package cache hợp lệ; clean install trên máy mới chưa được kiểm chứng trong audit offline.

<a id="c-clone"></a>
## C. Clone và thư mục làm việc

**PowerShell, thư mục cha nơi muốn lưu project:** thay URL bằng repository URL của nhóm. Branch phải là branch/commit được nhóm đồng ý, ví dụ hiện tại `feat/rank-seasons`.

```powershell
git clone --branch feat/rank-seasons '<REPOSITORY_URL>' SportHub
Set-Location SportHub
git branch --show-current
git status --short
$api = 'backend/SportHub.API/SportHub.API/SportHub.API.csproj'
```

Từ đây, **repository root** là thư mục có `SportHub.sln` và `README.md`, không phải thư mục `backend` hoặc `frontend`.

Trước khi nhóm clone, kiểm tra commit/PR được bàn giao chứa đủ hai migration peak-hour/supplemental + Designer, demo command, helpers, tests và **10 PNG** ở `frontend/sporthub-user/src/assets/ranks/`. Source trên máy phát triển không chứng minh remote đã có đủ. Thiếu file → dừng kiểm tra commit, không tự viết lại implementation hoặc lấy ảnh từ đường dẫn máy cá nhân. `Rank.zip` không cần cho build khi PNG/mapping đã được commit đầy đủ.

<a id="d-mysql"></a>
## D. Chuẩn bị MySQL — owner/DBA thực hiện riêng

Các giá trị `localhost:3306/sporthub_development` và `sporthub_manual_demo` trong ví dụ bên dưới chỉ là cấu hình mẫu, không phải target bắt buộc. Mọi host, port, database và MySQL username hợp lệ đều được sử dụng trực tiếp từ configuration.

Không copy dữ liệu nghiệm thu vào demo, không tạo lại hoặc xóa database đang có dữ liệu. Account MySQL dùng để kết nối server **khác** account đăng nhập SportHub được lưu trong bảng Users. App không phân loại target theo tên; database integrity checks quyết định thao tác có đủ điều kiện hay không.

**Workbench, connection DBA localhost:3306 đã được owner quản lý — sau approval:**

```sql
SELECT VERSION(), @@port, @@lower_case_table_names,
       @@log_bin, @@log_bin_trust_function_creators;
SELECT SCHEMA_NAME FROM information_schema.SCHEMATA
WHERE SCHEMA_NAME = 'sporthub_development';
```

Schema query phải không có dòng nếu đây là quy trình tạo mới. Nếu tên đã tồn tại: **STOP**, owner kiểm tra provenance/objects, không tự coi là database trống được phép dùng. Source SQL mixed-case yêu cầu **`lower_case_table_names=1`**; server khác setting cần DBA review tương thích, không SET GLOBAL/reinitialize server để vượt lỗi.

Chỉ sau khi xác nhận database mới và được phép tạo:

```sql
CREATE DATABASE sporthub_development CHARACTER SET utf8mb4;
```

DBA chuẩn bị hai identity/phạm vi khác nhau, dùng giao diện quản lý account để nhập password riêng; không chép password vào SQL/source/log:

| Identity/phạm vi | Quyền cần review |
|---|---|
| DBA/deployment một lần | DDL/DML đúng migration: CREATE/ALTER/INDEX/REFERENCES/TRIGGER và CREATE TEMPORARY TABLES cho migration 18. Identity/capability này không được dùng cho API |
| Runtime account, bootstrap/login 23 accounts | SELECT/INSERT trên Roles, Permissions, RolePermissions, Users, UserProfiles, UserRoles; quyền UPDATE trên Roles phục vụ `FOR UPDATE` lock. Không DDL/ADMIN/GRANT |
| Runtime sử dụng các chức năng khác | DBA bổ sung DML đúng bảng/flow được duyệt: ví dụ UPDATE Users/UserProfiles để sửa hồ sơ/password; quản lý memberships/policy và tables sân/giải tương ứng. Locking read Sports cần quyền phù hợp (workflow hiện dùng UPDATE Sports). Không suy từ quyền login sang quyền chạy mọi chức năng |

Workflow auto-bootstrap Development local ở đầu README cho phép root hiện có; workflow command legacy ở mục H vẫn yêu cầu principal riêng như mục D. Ngoài Development local dùng runtime account giới hạn quyền; không tự cấp `ALL ON *.*`. Nếu MySQL có `log_bin=1`, `log_bin_trust_function_creators=0`, trigger creation có thể cần DBA capability đặc biệt; DBA triển khai theo policy hiện có. Không đổi global server settings để vượt lỗi. Grants end-to-end cho mọi flow vẫn cần kiểm chứng MySQL riêng; bảng trên không phải script grant tự động.

<a id="e-jwt"></a>
## E. Tạo JWT Secret ngẫu nhiên, không in ra terminal

JWT signing key phải là `Jwt:Key`, ít nhất **32 byte**. Dùng key ổn định riêng cho máy Development để token không mất hiệu lực mỗi lần restart. Project đã có UserSecretsId, không cần `user-secrets init`. User Secrets là plaintext local store được bảo vệ bằng filesystem, không phải vault; không copy vào repository.

**PowerShell tại repository root — khai báo helper dùng JSON stdin:** không bật transcript/debug capture hoặc in `$Settings`. Lệnh `dotnet user-secrets set` hỗ trợ JSON piped input và merge keys, không cần đưa value vào argv.

```powershell
$api = 'backend/SportHub.API/SportHub.API/SportHub.API.csproj'
function Save-SportHubSettings([hashtable]$Settings) {
    $savedEncoding = $OutputEncoding
    try {
        $OutputEncoding = [Text.UTF8Encoding]::new($false)
        ConvertTo-Json -InputObject $Settings -Compress |
            dotnet user-secrets set --project $api
        if ($LASTEXITCODE -ne 0) { throw 'STOP: khong luu duoc local settings' }
    } finally { $OutputEncoding = $savedEncoding }
}
```

**Chỉ máy/config mới chưa có key riêng**, chạy tiếp tại root để tạo **64 random bytes**, lưu key mà không hiển thị:

```powershell
$jwtBytes = New-Object byte[] 64
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $rng.GetBytes($jwtBytes)
    $jwtKey = [Convert]::ToBase64String($jwtBytes)
    Save-SportHubSettings @{
        'Jwt:Key' = $jwtKey
        'Jwt:Issuer' = 'SportHub.API'
        'Jwt:Audience' = 'SportHub.Client'
    }
} finally {
    $rng.Dispose()
    [Array]::Clear($jwtBytes, 0, $jwtBytes.Length)
    $jwtKey = $null
}
```

Không rerun để “chữa lỗi” trên config đang có: thay key làm token cũ mất hiệu lực. Nếu đã có User Secrets trên cùng máy, giữ/review private settings đó, không ghi đè theo onboarding máy mới.

Tên keys được đối chiếu tại [JwtConfiguration.cs](backend/SportHub.API/SportHub.API/Helpers/JwtConfiguration.cs) và [JwtHelper.cs](backend/SportHub.API/SportHub.API/Helpers/JwtHelper.cs). Không dùng `user-secrets list` hoặc Get-Content secrets để kiểm tra qua console. Development thiếu key có thể sinh key tạm; Production thiếu/key yếu bị từ chối. Không cấu hình `Jwt:E2ETtlSeconds` trên demo target: đây là override chỉ cho E2E cô lập, không phải cách sửa token hết hạn.

<a id="f-cau-hinh"></a>
## F. Cấu hình backend

**PowerShell tại root, cùng terminal đã khai báo Save-SportHubSettings:** helper nhập kín, không đưa connection string/password vào history.

```powershell
function Read-SportHubPrivateText([string]$Prompt) {
    $secure = Read-Host $Prompt -AsSecureString
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer) }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
        $secure.Dispose()
    }
}
Save-SportHubSettings @{
    'ConnectionStrings:DefaultConnection' = (Read-SportHubPrivateText 'Nhap runtime connection da duoc DBA duyet')
    'RankSeasons:Finalization:Mode' = 'Disabled'
    'RankSeasons:LifecycleScheduler:Enabled' = 'false'
    'DemoAccounts:Enabled' = 'false'
    'DemoSeed2026:Enabled' = 'false'
    'DemoSeed2026:AutoSeedOnStartup' = 'false'
    'AzureStorage:ConnectionString' = ''
}
```

Cấu trúc connection nhập ở prompt, **thay placeholder bằng password runtime riêng**, không paste mẫu nguyên xi:

```text
Server=localhost;Port=3306;Database=sporthub_development;User ID=sporthub_manual_demo;Password=<PRIVATE_RUNTIME_PASSWORD>;Pooling=false;AllowLoadLocalInfile=false;
```

Có thể dùng Visual Studio → project SportHub.API → **Manage User Secrets** thay các helper; merge settings cần thiết, không xóa Google/Gmail/OTP keys owner đã chuẩn bị. Không dùng deployment credential làm runtime secret.

| Nguồn | Hành vi thực tế |
|---|---|
| `appsettings.json` | Cấu hình JSON mặc định cho API và EF Core. File JSON theo môi trường không tham gia cấu hình hiệu lực. |
| User Secrets | Được API/EF factory đọc trong Development; fallback sau `.env`, dùng riêng cho demo opt-ins |
| Process environment | Tên dạng `ConnectionStrings__DefaultConnection`, `Jwt__Key`; override `.env`/User Secrets/JSON. Không đặt secret thật vào command history |
| CLI configuration | Ưu tiên cao; không truyền password/connection bằng argv |
| Backend `.env` | Development: ConnectionStrings DefaultConnection, AzureStorage/Jwt, DemoAccounts AutoSeedOnFreshDatabase/SharedPassword; sau CLI/process và trước User Secrets/JSON. Ngoài Development: bỏ qua DB/demo keys, giữ Azure/JWT fallback ưu tiên thấp như cũ |

API và EF design-time factory dùng chung loader `.env`; không nội suy `${...}` trong JSON. Ngoài hai key auto-accounts trên, `.env` **không load** legacy demo opt-ins, DemoSeed2026 hoặc Google/OTP/Mail. EF factory không chạy seeder, dù có auto flag trong config. [.env.example](backend/SportHub.API/SportHub.API/.env.example) chỉ là mẫu; không copy secret thật vào file này. Google Login, Forgot Password OTP, Gmail SMTP và email notifications **CHƯA TRIỂN KHAI / PLANNED**, dù có keys dự phòng. Offline export `--offline-schema` vẫn không đọc bất kỳ config/secret file nào. Audit/setup docs không đọc hay chỉnh `.env` riêng của owner.

Azure không bắt buộc để login: chuỗi rỗng dùng LocalStorageService; upload local lưu `wwwroot/uploads`, cần quyền filesystem và không commit user data. Trước seed/start, review local process overrides cũ, đặc biệt connection, demo flags, runtime mode và E2E TTL; không dump toàn bộ environment/secrets ra logs.

<a id="g-schema"></a>
## G. Triển khai schema — STOP nếu chưa có approval

Source có **19 compiled EF migrations**. Bốn historical venue migration files bị csproj loại khỏi compile, không đếm toàn bộ file trên disk thành active chain và không xóa chúng. Migration cuối: `20261119120000_ManageSupplementalRankedSchema`.

Integration bổ sung `20261119082232_PersistCourtPricePeakHours` trước migration supplemental: 3 trường nullable của CourtPrice, không suy diễn dữ liệu peak cũ. Giữ cả hai migration và review đủ 19 entries; không replay trên manual database. Các hướng dẫn cũ gọi supplemental là “migration 18”; sau integration luôn nhận diện bằng exact ID `20261119120000_ManageSupplementalRankedSchema`.

| Database | Chiến lược |
|---|---|
| Development mới, chưa có schema | Owner/DBA deploy migrations **1–19** một lần |
| Database cũ có 17 migrations + V003–V005 chạy riêng | **Không apply 18**. Chưa có adoption path được duyệt; review riêng, không giả history/drop/replay |

Migration supplemental embed/hash-pin **V003 → V004 → V005**, nên **không chạy lại ba SQL riêng sau migration này**. Admission từ chối supplemental tables đã tồn tại/partial; Down bị chặn. Model snapshot không mô tả hết supplemental tables; không tạo migration mới chỉ để clone chạy được. MySQL DDL không atomic: lỗi/lost response → STOP review durable state, không retry mù.

**PowerShell tại root — restore/build không kết nối DB:**

```powershell
$api = 'backend/SportHub.API/SportHub.API/SportHub.API.csproj'
dotnet restore $api
if ($LASTEXITCODE -ne 0) { throw 'STOP: restore backend failed' }
dotnet build $api -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'STOP: build backend failed' }
```

**Chỉ sau khi deployment identity có đủ MySQL privileges cần cho DDL**, dùng terminal riêng tại root, khai báo lại `Read-SportHubPrivateText` từ mục F. Connection deployment dùng chính target do operator cấu hình; application không yêu cầu OwnerApproval hoặc target allowlist. Kiểm tra private fields trước khi nhập, không dùng runtime identity để tự vượt lỗi DDL:

```powershell
$api = 'backend/SportHub.API/SportHub.API/SportHub.API.csproj'
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__DefaultConnection = Read-SportHubPrivateText 'Deployment connection da duoc DBA duyet'
try {
    dotnet ef database update 20261119120000_ManageSupplementalRankedSchema --configuration Release --no-build --context AppDbContext --project $api --startup-project $api
    if ($LASTEXITCODE -ne 0) { throw 'STOP: migration failed; review durable state, khong retry mu' }
} finally {
    Remove-Item Env:ConnectionStrings__DefaultConnection -ErrorAction SilentlyContinue
}
```

Đóng terminal deployment sau hoàn tất; API/seed dùng runtime User Secrets ở mục F. DBA có thể chọn tooling đã duyệt khác; SQL export đưa vào Workbench cần review compound-trigger delimiter boundaries, không execute generic export mù. Legacy manual `ExportSchema` chỉ xuất 17, không thay workflow fresh 18.

**Expected từ source, CHƯA XÁC MINH TRÊN MYSQL THẬT:** 19 migration history entries, 33 application tables + history = 34, 23 triggers. DBA kiểm exact tables/indexes/FKs, InnoDB, SQL_MODE, DEFINER, trigger side effects và dependencies trước khi runtime chạy. Match counts không đủ tự approve privileged DEFINER. Xem [fresh database audit](docs/audits/fresh-clone-fresh-database-readiness-report.md).

<a id="h-demo"></a>
<a id="khởi-tạo-23-demo-accounts"></a>
## H. Khởi tạo 23 tài khoản demo

Để kiểm thử các luồng đã có đặt sân, giải đấu, hỗ trợ và hợp đồng mẫu trên schema riêng, dùng [bộ dữ liệu QA SportHub](docs/qa/workflow-seed-guide.md).

| Username | Role duy nhất khi tạo mới | Shared demo password cấu hình |
|---|---|---|
| `user01`–`user20` | USER | `12345678` |
| `admin01` | ADMIN | `12345678` |
| `owner01` | OWNER | `12345678` |
| `staff01` | STAFF | `12345678` |

Đây là **public demo input chỉ dành cho Development riêng**, không phải password production hoặc runtime fallback. PasswordHasher hash trước khi lưu. Account đã tồn tại không đổi ID/password/roles/profile/status, nên không đảm bảo login bằng bảng trên nếu account đó dùng credential khác. Không xóa account khác để ép tổng số Users bằng 23.

**PowerShell root — sau khi đã cấu hình target và kiểm tra schema/grants**, quay lại terminal runtime, khai báo lại helper nếu cần. Không cần OwnerApproval hoặc ApprovalReference. Tạo một directory mới duy nhất cho accounts journal:

```powershell
$accountsJournal = Join-Path (Get-Location) '.local-database/demo-23-accounts'
if (Test-Path -LiteralPath $accountsJournal) { throw 'STOP: review existing journal, khong overwrite/recreate' }
New-Item -ItemType Directory -Path $accountsJournal | Out-Null
Save-SportHubSettings @{
    'DemoAccounts:Enabled' = 'true'
    'DemoAccounts:SharedPassword' = (Read-SportHubPrivateText 'Nhap shared demo password theo bang')
    'DemoAccounts:JournalDirectory' = $accountsJournal
}
```

Giữ các flags Disabled ở mục F. Không dùng journal manual/season cũ; không tạo directory khác để né UNKNOWN. App dùng target đã cấu hình ở mục F trực tiếp. MySQL phải chấp nhận credentials và cấp quyền thích hợp; root hay các target khác không bị special-cased. Mật khẩu chung phải 8–256 ký tự, không có fallback nếu thiếu.

**PowerShell root — chạy account bootstrap riêng, không khởi động API:**

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project backend/SportHub.API/SportHub.API/SportHub.API.csproj -c Release --no-launch-profile -- --seed-demo-accounts
if ($LASTEXITCODE -ne 0) { throw 'STOP: review guards/private journal, khong blind retry/cleanup' }
Save-SportHubSettings @{ 'DemoAccounts:Enabled' = 'false' }
```

Expected trên database mới: `Demo accounts COMPLETE: 23 created, 0 preserved...`. Lệnh tạo các role/permission còn thiếu theo compiled matrix (hiện tại: 4 roles, 47 permissions, 94 role grants) và 23 accounts; không tạo sport/rank/season/team/tournament. Nếu non-admin role cấp cho account mới đã có một trong hai quyền mùa nhạy cảm, lệnh từ chối thay vì sửa policy. Relational writes nằm trong transaction; xác minh runtime grants/locking và commit riêng trên MySQL thật.

| Tình huống | Hành vi |
|---|---|
| Chạy lại với COMPLETE journal | Opt-in lại đúng target/path hiện có; chỉ verify exact 23 IDs/usernames, không ghi/reset credentials/roles. Không tạo directory mới |
| Existing account khác role/password hoặc đang banned | Preserve, không promote/reset/reactivate. Owner review riêng; đừng cho rằng seed thành công nghĩa mọi account dùng được password chung |
| UNKNOWN/IN_PROGRESS/`.pending`/legacy journal format/identity drift | **STOP** owner reconciliation; không xóa/đổi registry/lock, không auto-cleanup/replay |
| Database đã có rank/season data nhưng chưa có COMPLETE accounts journal | Refuse bootstrap, không adopt dữ liệu nghiệm thu |

Phân biệt ba lệnh:

| Lệnh trong project | Chức năng |
|---|---|
| `dotnet run` | Start API; bootstrap Roles/Permissions, **không tự seed 23 accounts** |
| `dotnet run -- --seed-demo-accounts` | Explicit 23-account command, luôn exit sau xử lý; Enabled đơn lẻ không kích hoạt |
| `dotnet run -- --seed-demo-2026` | Workflow 20 USER/ranks/một season có guards/journal V2 riêng; không phải lệnh 23 accounts, không onboarding mặc định |

Không kết hợp hai seed flags. [23-account report](docs/audits/development-demo-23-accounts-report.md) mô tả boundaries; [season demo guide](docs/operations/rank-seasons-development-demo-2026-guide.md) chỉ dùng sau approval riêng cho rank/season. Hai quyền mùa không được seed mặc định, kể cả cho demo ADMIN.

<a id="i-backend"></a>
## I. Chạy backend

**Terminal runtime tại repository root**, schema đã được duyệt, không còn deployment connection override; review process overrides trước, không in values:

```powershell
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:RankSeasons__Finalization__Mode = 'Disabled'
$env:RankSeasons__LifecycleScheduler__Enabled = 'false'
$env:DemoAccounts__Enabled = 'false'
$env:DemoSeed2026__Enabled = 'false'
$env:DemoSeed2026__AutoSeedOnStartup = 'false'
dotnet run --project backend/SportHub.API/SportHub.API/SportHub.API.csproj -c Release --no-restore --no-launch-profile --urls http://localhost:5170
```

Hoặc **terminal đứng trong backend project**, sau cùng các thiết lập môi trường trên:

```powershell
Set-Location backend/SportHub.API/SportHub.API  # Chạy dòng này từ root
dotnet run -c Release --no-restore --no-launch-profile --urls http://localhost:5170
```

Giữ terminal chạy. Expected log `Now listening on: http://localhost:5170`; mở `http://localhost:5170/swagger` trong Development hoặc GET `/api/sports`. Không tự gọi mutation để kiểm tra service sống. Nếu log lỗi Auth/Role/Permission bootstrap thì **STOP**, dù port vẫn listen: Development có thể log lỗi rồi tiếp tục chạy.

Startup thông thường chỉ RoleSeeder → PermissionSeeder trong transaction, không migrate hoặc auto-create demo users. Launch profile `http` dùng 5170; `https` dùng 7148 và 5170. API có HTTPS redirection: nếu máy cấu hình HTTPS port/cert thì dùng profile https với cert được tin cậy, đổi frontend URL tương ứng. Không tắt validation/TLS guards để né lỗi.

<a id="j-frontend"></a>
## J. Chạy frontend React/Vite

**Terminal thứ hai, ban đầu đứng ở repository root:**

```powershell
Set-Location frontend/sporthub-user
npm.cmd ci
if ($LASTEXITCODE -ne 0) { throw 'STOP: npm ci failed' }
$env:VITE_API_BASE_URL = 'http://localhost:5170/api'
npm.cmd run dev -- --host localhost --port 5173 --strictPort
```

Mở **`http://localhost:5173`**. Dùng npm ở đúng app folder; không chạy ở parent `frontend`, không trộn npm/pnpm lockfiles. `npm.cmd` tránh lỗi execution policy của npm.ps1 trên Windows.

[axiosClient.js](frontend/sporthub-user/src/config/axiosClient.js) mặc định gọi `http://localhost:5170/api`; `VITE_API_BASE_URL` override khi dev/build. Đây là cấu hình public phía browser, không chứa secret. [vite.config.mjs](frontend/sporthub-user/vite.config.mjs) cung cấp alias `@/`, không tự chạy backend. Không cần tạo/sửa `.env` frontend để dùng lệnh trên.

CORS backend lấy `Cors:AllowedOrigins`; source có origin localhost:5173. Đổi thành 127.0.0.1 hoặc port khác có thể cần review origin, scheme và API base URL. Production build bake VITE value vào assets; đổi URL phải build lại. Không giải quyết CORS bằng cách disable authorization hoặc dùng wildcard không review.

<a id="k-dang-nhap"></a>
## K. Đăng nhập và kiểm thử chức năng

Chỉ sau accounts command COMPLETE và đã tắt opt-in, vào `/login`, chọn username/password trong bảng H. Không có demo accounts nếu chỉ mới chạy API. Đăng ký thủ công qua `/register` tạo USER và dùng PasswordHasher, không tự tạo ADMIN.

| Role | Trách nhiệm/default permissions từ source |
|---|---|
| USER | 12 quyền cơ bản: đặt sân, đội, đăng ký giải, đọc nội dung/hỗ trợ theo scope |
| OWNER | 18 quyền: thao tác cơ sở/sân thuộc scope cùng quyền nền |
| STAFF | 14 quyền vận hành/hỗ trợ/tournament/match theo policy và scope |
| ADMIN | 41 quyền quản trị thông thường; không phải bypass mọi permission |

Catalog có **43 permissions**. `MANAGE_RANK_SEASONS` và `FINALIZE_RANK_SEASONS` độc lập, **không cấp mặc định cho role nào**. Role tồn tại khác UserRoles assignment; ADMIN có role nhưng thiếu exact grant vẫn có thể 403. Bootstrap chỉ gán defaults cho role vừa tạo, không overwrite custom existing mappings. Backend kiểm current account/grants; menu frontend có thể cần đăng nhập lại sau khi đổi role/quyền. [Permission matrix đầy đủ](docs/audits/roles-permissions-seeder-ui-audit-report.md).

Test tay theo thứ tự: login → `/profile`/đổi thông tin → điều hướng theo role → Admin tạo môn thể thao nếu database chưa có → OWNER quản lý cơ sở/sân đã được chuẩn bị qua nghiệp vụ → đội/giải/trận theo scope được duyệt. Accounts seed không tạo toàn bộ dữ liệu sân/giải nên empty states ban đầu là bình thường. Không tự insert kết quả/Elo hoặc copy dữ liệu nghiệm thu để có màn hình đẹp.

Finalize mặc định **Disabled**, scheduler **Disabled**. Manual completion cần quyền riêng, target/sport/season scope, thời gian/evidence/version/fingerprint hợp lệ và authorization vận hành riêng. Scheduler khi được phép chỉ ACTIVATE/CLOSE đến CLOSING, **không tự Reset Elo**. Không bật ControlledManualSandbox/E2E để demo login; không chạy lại Season 1 hoặc Tournament 3.

<a id="l-tests"></a>
## L. Chạy tests offline

**PowerShell tại root:** restore có thể tải package nhưng không cần MySQL; test command chỉ trỏ xUnit project, không chạy các console verification harness.

```powershell
$env:SPORTHUB_TEST_MYSQL = $null
dotnet restore backend/SportHub.API.Tests/SportHub.API.Tests.csproj
if ($LASTEXITCODE -ne 0) { throw 'STOP: test restore failed' }
dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'STOP: backend tests failed' }
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File scripts/tests/legacy-credential-safety.tests.ps1
if ($LASTEXITCODE -ne 0) { throw 'STOP: operational script safety check failed' }
```

**PowerShell tại root, rồi vào frontend:**

```powershell
Push-Location frontend/sporthub-user
try {
    npm.cmd ci
    if ($LASTEXITCODE -ne 0) { throw 'STOP: npm ci failed' }
    node --test --test-concurrency=1 tests/*.test.mjs
    if ($LASTEXITCODE -ne 0) { throw 'STOP: frontend tests failed' }
} finally { Pop-Location }
```

`npm.cmd test` trong app là `node --test tests/*.test.mjs`; dùng lệnh tuần tự bên trên để tránh nhiều Vite test servers optimize cùng lúc. Offline tests không chứng minh SQL/grants/trigger/commit thật. MySQL integration, `.e2e.mjs`, `.browser.mjs` và verification executables có scope/tools/fixtures/authorization riêng; **không chạy chúng trên database chung**. Browser harness hiện cần local Playwright tooling chưa được npm ci cài đầy đủ. Legacy `test_api.ps1` bị fail closed có chủ đích, không phải smoke test onboarding.

<a id="m-build"></a>
## M. Build và phân biệt môi trường

**PowerShell tại root:**

```powershell
dotnet restore SportHub.sln
if ($LASTEXITCODE -ne 0) { throw 'STOP: solution restore failed' }
dotnet build SportHub.sln -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'STOP: solution build failed' }
Push-Location frontend/sporthub-user
try {
    npm.cmd run build  # Cần npm ci ở mục J/L trước
    if ($LASTEXITCODE -ne 0) { throw 'STOP: frontend build failed' }
} finally { Pop-Location }
git diff --check
```

API-only build: `dotnet build backend/SportHub.API/SportHub.API/SportHub.API.csproj -c Release` từ root. Backend output dưới `bin/Release/net10.0`, frontend dưới `frontend/sporthub-user/dist/`; không commit chúng. Có thể publish API bằng `dotnet publish <API_CSPROJ> -c Release -o <LOCAL_OUTPUT>` sau review deployment riêng; placeholder phải được thay, publish không tự chuẩn bị database/config runtime.

**Release là build configuration, không tự chuyển runtime thành Production.** Production cần connection/JWT/HTTPS/CORS/secrets deployment riêng, không dùng 23 demo accounts/default password hoặc User Secrets local làm config production. Không bật Finalization/Scheduler vì build PASS. Frontend bundle chứa public VITE config, không đưa secrets vào đó.

<a id="n-loi"></a>
## N. Xử lý lỗi phổ biến

| Lỗi | Kiểm tra an toàn / hướng xử lý |
|---|---|
| SDK không support net10.0 | `dotnet --version`, xác nhận đã cài SDK 10.x và mở terminal mới; không hạ TargetFramework hoặc sửa migration để build |
| Node/npm không có hoặc engine mismatch | `node --version`, `npm.cmd --version`; cài version đáp ứng bảng B, mở terminal mới; không bỏ engine checks hoặc tùy tiện đổi lockfile |
| Thiếu class/ảnh sau clone | Kiểm tra commit/branch có đủ new files, migration Designer và 10 PNG. Không tạo implementation trùng hoặc trỏ tới máy owner |
| MySQL connection refused | Kiểm tra host/port/database/user trong cấu hình hiện hành và xác nhận credentials/grants với MySQL administrator. Không thử database ngẫu nhiên để tìm connection hoạt động |
| Access denied / thiếu quyền locking read | DBA kiểm effective principal/grants trên exact Development schema. SELECT đơn thuần không đủ cho mọi FOR UPDATE; root chỉ là lựa chọn Development local đã được owner cho phép, không tự GRANT ALL |
| Trigger/binlog lỗi 1419/1227 hoặc DEFINER không hợp lệ | STOP deployment, DBA review capability/DEFINER và durable state. Không SET GLOBAL trust/logging, replay DDL hoặc drop objects để ép qua |
| Migration 18 báo supplemental objects đã tồn tại | Sai fresh/adoption workflow hoặc partial deployment. STOP metadata review; không fake EF history, DROP/TRUNCATE hoặc replay V003–V005 |
| Table not found do hoa/thường | Kiểm tra `lower_case_table_names` với DBA; mixed-case source chưa được chứng minh trên case-sensitive server. Không reinitialize server có dữ liệu |
| JWT thiếu/yếu hoặc token cũ 401 | Kiểm tra **tên key**/provider priority cục bộ, không in secret. Key ổn định >=32 byte; nếu key/password thật đã đổi thì login lại; không tắt lifetime validation |
| CORS/network browser | So khớp frontend origin, API base URL/scheme/port và process đang listen. Nếu HTTPS redirection/cert, dùng profile/cert được tin cậy; không tắt auth |
| Login 401 sau setup | Xác nhận accounts command đã COMPLETE trên đúng demo DB. Existing account có thể preserve password/status khác; không rerun seed/reset password để đoán. Không chia sẻ token/hash/log credential |
| ADMIN nhận 403 | Role không bypass permission. Review current DB assignments có thẩm quyền, đăng nhập lại cập nhật menu; không tự cấp quyền mùa hoặc backfill defaults cho role cũ |
| Seeder refused | Review Development, explicit flag, exact DB/principal, approval/config flags và private journal. Không dùng database khác hoặc sửa guard cho pass |
| UNKNOWN/IN_PROGRESS/pending journal | STOP owner reconciliation exact IDs/durable state; không xóa registry/authority.lock, tạo journal khác hoặc tự retry |
| Lỗi bootstrap nhưng API vẫn mở port | Không coi là setup PASS. Dừng app và nhờ owner review schema/grants; Development log lỗi không đảm bảo seed đã hoàn tất |
| Đổi Google/Gmail/OTP keys nhưng chức năng chưa hoạt động | Các chức năng **CHƯA TRIỂN KHAI**; loader .env không đọc keys đó. Không phải lỗi password/JWT hoặc lý do chạy lại database setup |

Fresh MySQL/schema/grants/23-account run, CORS/HTTPS trên máy mới và clean dependency restore vẫn cần kiểm chứng thực tế sau approval. Các blocker đó không được chữa bằng reset database hoặc nới runtime guards.

<a id="o-tham-khao"></a>
## Phụ lục — kiến trúc, API, Git và tài liệu

### Kiến trúc và phạm vi module

```text
Controller → Service → Repository → AppDbContext → EF Core/MySQL
User → UserRole → Role → RolePermission → Permission
```

Backend có Controllers, DTOs, Entities, Helpers, Services/Interfaces, Repositories/Interfaces, Data/Configurations, Data/Seed và Migrations. Quan hệ/bảng thực tế theo compiled migrations + supplemental resources; sơ đồ module không thay inventory schema hoặc chứng minh feature đã hoàn thành.

Phân công tham khảo được giữ từ README cũ:

| Nhóm | Module |
|---|---|
| 1 | Auth + User + Sport |
| 2 | Venue + Court + Schedule |
| 3 | Booking + Payment + Voucher + Review |
| 4 | Team + Tournament + Match |

Các nhóm là phạm vi tổ chức công việc, không quảng cáo mọi endpoint trong tên module đã chạy được. Source Auth/User/Sport có register, login, PasswordHasher/JWT, current profile/password, quản lý user/role/permission, sports CRUD; kiểm chứng từng chức năng theo tests và live scope được duyệt, không dùng dấu ✓ lịch sử làm evidence fresh-install PASS.

### API tham khảo và Postman

Base URL Development: `http://localhost:5170`. Kiểm tra routes/DTO hiện hành trong Swagger:

```http
POST /api/auth/register
POST /api/auth/login
GET /api/users/me
PUT /api/users/me
PUT /api/users/me/password
GET /api/sports
GET /api/sports/{id}
POST /api/admin/sports
PUT /api/admin/sports/{id}
DELETE /api/admin/sports/{id}
GET /api/admin/users
GET /api/admin/users/{id}
PUT /api/admin/users/{id}/status
PUT /api/admin/users/{id}/roles
GET /api/admin/roles
GET /api/admin/roles/{id}
POST /api/admin/roles
GET /api/admin/permissions
PUT /api/admin/roles/{id}/permissions
```

Login DTO dùng `usernameOrEmail` và `password`; response có `accessToken`. Postman có thể lưu token vào private environment rồi gửi Bearer, không export/share token values. 200/201 là success theo endpoint, 400 validation, 401 authentication, 403 permission/scope, 404 not found, 409 conflict. `expectedVersion`/expected permission set và full replacement semantics phải theo DTO, không bỏ các fields để né conflict.

### Git workflow và checklist review

Nhóm dùng feature branch → Pull Request vào develop, theo quy trình main/develop/feat. Branch mới tạo từ base đã được nhóm thống nhất; không tự checkout/reset working tree có thay đổi. Commit prefixes: `feat`, `fix`, `test`, `docs`, `chore`, `refactor`.

Trước khi owner yêu cầu stage/commit/push: review diff từng nhóm, file mới/dependencies, assets, tests/build và whitespace; kiểm secret scan đã redact; không `git add .` mù. Không commit `.env`, User Secrets, tokens, database credentials, dumps/backups, journals/registry, runtime uploads, bin/obj/node_modules/dist hoặc logs. [.gitignore](.gitignore) bảo vệ env/local artifacts; không ignore toàn bộ SQL vì schema scripts là source cần versioning. Ignore không tự untrack secret đã commit; nếu từng lộ credential thật cần owner rotation/history review, không tự rewrite/force-push.

### Tài liệu chuyên sâu

- [Fresh clone setup chi tiết](docs/operations/fresh-clone-setup.md)
- [Fresh clone/database readiness và giới hạn offline](docs/audits/fresh-clone-fresh-database-readiness-report.md)
- [23 demo accounts: source, tests và boundaries](docs/audits/development-demo-23-accounts-report.md)
- [Role/permission matrix 43 quyền](docs/audits/roles-permissions-seeder-ui-audit-report.md)
- [Pre-push audit và candidate file list](docs/audits/final-git-pre-push-audit-report.md)
- [Legacy credential reconciliation](docs/audits/legacy-admin-credential-remediation-report.md)
- [Rank Seasons demo/test guide](docs/qa/rank-seasons-demo-and-test-guide.md)
- [Release readiness checklist](docs/operations/rank-seasons-release-readiness-checklist.md)
- [Local configuration](docs/operations/rank-seasons-local-configuration.md)

Hướng dẫn này không cấp authorization Stage B, production activation hoặc thực hiện lại Reset Elo. Các thao tác ngoài demo login/bootstrap cần scope và review riêng.
