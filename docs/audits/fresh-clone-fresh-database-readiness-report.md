# SportHub — Fresh Clone & Fresh Database Readiness Audit

Ngày: 20/11/2026. Branch đã xác minh: `feat/rank-seasons`.

## Kết luận

| Hạng mục | Trạng thái | Bằng chứng/giới hạn |
|---|---|---|
| Build và regression current working tree | PASS OFFLINE | Backend Release 0 errors/0 warnings; xUnit 434 PASS/1 SKIP; frontend 214 PASS; production build PASS |
| Clone branch hiện tại có đủ implementation mới | BLOCKED | Nhiều source/docs/tests/migration/assets còn untracked hoặc modified, chưa commit; không xác minh remote bằng network |
| Cài dependency sạch trên máy mới | NOT_VERIFIED | Build/test dùng dependencies đã có; không chạy clean restore/npm ci hoặc cài máy mới |
| Dựng fresh MySQL từ 0 | NOT_VERIFIED | Audit source + offline SQL-generation tests PASS; không kết nối hoặc triển khai MySQL |
| MySQL case-sensitive target | BLOCKED cần review | Supplemental SQL tham chiếu tên bảng mixed case; workflow hiện yêu cầu lower_case_table_names=1 |
| Migration 18 lên manual DB đã có V003–V005 | BLOCKED có chủ đích | Không có adoption path đã review; admission guard từ chối supplemental tables sẵn có |
| Fresh auth bootstrap definitions/defaults | PASS OFFLINE | 43 permissions, 4 roles; default mappings chỉ cho role vừa tạo, không tạo ADMIN account |
| ADMIN đầu tiên | OWNER ACTION REQUIRED | Không có bypass/bootstrap ADMIN mặc định; cần cấp assignment riêng sau xác minh identity |
| Finalization/Scheduler default | PASS SOURCE | Mode fallback Disabled; Enabled default false; không thay config hoặc kích hoạt runtime |
| .env thật | PASS kiểm tra path/index | Ignored, không tracked, không thấy commit path này trong local refs; không đọc nội dung |

Không lấy kết quả E2E lịch sử làm PASS cho fresh deployment. Season 1 CLOSED/version 4, Tournament 3 và reset đã nghiệm thu là bối cảnh owner cung cấp; audit không đọc hoặc thay đổi dữ liệu này.

## Những lỗi tài liệu/config mẫu đã sửa

1. README cũ chỉ dẫn root + database `sporthub`, tự chạy DevelopmentSeeder, có tài khoản/mật khẩu mặc định và đánh dấu migration DB trắng đã PASS. Đã sửa sang guide mới, runtime identity riêng, startup bootstrap thực tế, không có tài khoản mặc định và fresh MySQL NOT_VERIFIED. Bổ sung STAFF vào diễn giải bootstrap, cập nhật 18 compiled migrations. README ban đầu UTF-16LE; chuyển UTF-8 để Git/tooling review được, giữ các nội dung khác.
2. `.env.example` có ConnectionStrings/Mail/Google/OTP khiến người clone có thể tưởng loader đọc tất cả keys. Loader hiện chỉ load AzureStorage/Jwt. File mẫu nay nói rõ giới hạn; giữ các section Google Login, Password Reset OTP, Gmail SMTP và Support Email với nhãn **PLANNED / NOT IMPLEMENTED**, credential placeholders rỗng. Không copy từ `.env`, không truy cập User Secrets. Owner xác nhận keys thật đã chuẩn bị trong `.env` riêng: file đó được giữ nguyên, không đọc/sửa/xóa.
3. `.gitignore` trước đây không bảo vệ các tên như `.env.production`; thêm `.env.*` và exception `.env.example`. Thêm ignore đúng thư mục runtime upload `backend/SportHub.API/SportHub.API/wwwroot/uploads/` để không nhầm user data với source assets. Không xóa file nào; ignore không tự untrack file đã tracked.
4. Đính chính báo cáo Roles/Permissions: backend `CurrentAccountJwtEvents.TokenValidated` rehydrate role/permission từ DB cho mỗi request JWT hợp lệ, không chỉ cache grants đến lần login sau. Frontend token/menu vẫn có thể cũ; đăng nhập lại cập nhật UI. Không thay implementation JWT.
5. `development-database-quickstart.md` có phần recovery manual cũ và phát biểu runtime cũ; đã thêm banner historical/reference, trỏ guide hiện hành, cấm áp dụng lại trên manual sandbox đã nghiệm thu. Không sửa historical evidence thành kết quả mới.

Không sửa code nghiệp vụ, Seeders, migration, Finalization Engine, scheduler, Elo hoặc permissions trong lượt fresh audit này. `.env.example` là file mẫu; appsettings và `.env` thật không bị chỉnh sửa.

## Repository, SDK và dependencies

Backend entry project: `backend/SportHub.API/SportHub.API/SportHub.API.csproj`, target `net10.0`. Solution còn các test/harness projects; hướng dẫn startup dùng entry csproj, không chạy verification harness.

Frontend duy nhất dùng để chạy app: `frontend/sporthub-user`, React 19, Vite 8.3.0 trong lock, JSX, axios, npm package-lock v3. Repo cũng có pnpm-lock và `frontend/package-lock.json` ở parent; không trộn package managers hoặc chạy npm ở parent. Chưa xóa lockfiles cũ; npm + lock ở app được chọn làm quy trình tài liệu. Chưa có global.json hoặc local dotnet tool manifest pin SDK/tool; đây là rủi ro reproducibility, không tự thay tool global của owner.

Môi trường audit: .NET SDK 10.0.401; Node 24.20.0; npm 11.19.0. Lockfile engines Vite/plugin: `^20.19.0 || >=22.12.0`. EF Design/Tools 10.0.11, MySql.EntityFrameworkCore 10.0.9. Tool EF 10.0.11 là pin đề nghị khớp packages, không kết luận patch 10.0.13 là lỗi. Không tải/cài packages hoặc upgrade dependency trong audit.

API default frontend base URL: `http://localhost:5170/api`, override `VITE_API_BASE_URL`; API launch http profile 5170, https 7148/5170. React dùng 5173, CORS phải đúng scheme/host/port. Vite env là build-time public config, không chứa credentials. .NET HTTPS redirection/cert cần kiểm tra trên máy mới; offline build không chứng minh browser kết nối API.

## Cấu hình và integrations

- `ConnectionStrings:DefaultConnection` bắt buộc; không có connection mặc định tự mở root/database của owner. Design-time factory đọc appsettings/User Secrets Development/environment/CLI; không load `.env`.
- JWT bắt buộc cho auth. Development có key tạm khi thiếu; cấu hình key local ổn định >=32 byte tránh token mất hiệu lực mỗi restart. Production thiếu/không hợp lệ thì fail. Không set `Jwt:E2ETtlSeconds` trên fresh target; override này giới hạn E2E riêng.
- Runtime `.env` optional, loader allowlist chỉ AzureStorage ConnectionString/ContainerName và Jwt Key/Issuer/Audience, đặt dưới appsettings/secrets/env/CLI. `.env` không tự nội suy appsettings hoặc load tất cả key kiểu Node dotenv.
- Azure optional: chuỗi rỗng dùng LocalStorageService. Upload local là user data cần quyền filesystem; không commit uploads. Không gọi Azure/upload/email trong audit.
- **Google Login, Password Reset OTP, Gmail SMTP: PLANNED / NOT IMPLEMENTED.** Chưa có C# service/endpoints/config consumers tương ứng qua source scan. Giữ placeholders cho phát triển sau, không coi key hiện có là tính năng hoạt động, không tự triển khai.
- Không đọc `.env`, User Secrets, biến môi trường chứa credential hoặc private journal để lập báo cáo. Chỉ parse tên keys của appsettings và đối chiếu consumers; không in values nhạy cảm.

Guide [fresh-clone-setup.md](../operations/fresh-clone-setup.md) có secure prompt → JSON stdin và flags process Disabled. Secrets thật không đi vào command history, source, VITE env hay report. User Secrets lưu plaintext local, cần bảo vệ filesystem; không phải vault.

## Schema/migrations và supplemental dependencies

Có **18 compiled migrations**. Bốn historical venue migrations bị `Compile Remove` trong csproj, không đếm tất cả file migration trên disk thành active chain. Không sửa/xóa lịch sử.

Migration 18 `20261119120000_ManageSupplementalRankedSchema`:

- Embed V003 → V004 → V005 từ source docs bằng EmbeddedResource, pin SHA-256 theo LF; offline tests gọi `GenerateScript` khi connection vẫn Closed.
- V003 tạo 6 bảng tournament/match/provenance; V004 thêm frozen registration/nomination/evidence và bảng thứ 7; V005 bảo vệ receipt sequence. Indexes/FK/trigger supplemental chưa có đầy đủ EF entity mapping, nên không suy ra schema chỉ từ DbContext snapshot. Không “sửa drift” bằng migration tự sinh theo số bảng.
- Admission temporary PK từ chối các supplemental tables đã tồn tại/partial trước DDL. Down bị chặn. MySQL DDL không atomic; EF transaction không bảo đảm rollback toàn bộ DDL khi một trigger thất bại.
- Source inventory dự kiến: 33 application tables + `__EFMigrationsHistory` = **34**, **23 trigger definitions**, **69 FK declarations**; phải kiểm tra actual metadata, index uniqueness/order, FK ordinals, engine, charset/collation và definitions sau deployment. Counts không thay attestation. Không tự approve trigger hash/DEFINER.
- Các bảng PascalCase như Users/Teams cùng FK SQL `users`/`teams` yêu cầu case behavior tương thích. Không xác minh fresh MySQL Linux/case=0; cần review riêng, không đổi toàn server setting.

**Database mới:** DBA duyệt một target trống riêng, EF áp dụng 1–18 một lần; không chạy V003–V005 bên ngoài nữa. SQL export cho Workbench cần review delimiter/compound statements. Không dùng legacy `ExportSchema` 17 làm fresh chain 18. Offline audit không chạy EF CLI update/migrations, SQL, EnsureCreated hay Seeder.

**Database manual có 17 + SQL riêng:** giữ nguyên. Không apply 18, giả INSERT migration history, drop/replay hoặc đổi guards. Cần adoption migration strategy riêng được review nếu sau này muốn thống nhất history. Các hướng dẫn V003–V005 cũ chỉ còn là historical/manual deployment path, không fresh default.

## MySQL identity và privileges

DBA one-time deployment khác runtime. DBA review/create schema/accounts và triển khai đúng scoped DDL/DML, gồm CREATE TEMPORARY TABLES cho admission. Với `log_bin=1`, `log_bin_trust_function_creators=0`, trigger creation có thể bị chặn bởi capability DBA. Không cấp SUPER/GRANT/ADMIN cho application, không đổi global binary logging/trust setting. Deployment lỗi phải STOP review durable state.

Runtime không root, không DDL/ADMIN; SELECT/DML theo table/API thực tế. Bootstrap cần INSERT missing Roles/Permissions/RolePermissions. Auth/register cần Users/UserProfiles/UserRoles và các thao tác auth được phép. Locking reads của nghiệp vụ/guard cần DBA review quyền MySQL đúng từng statement (Sports FOR UPDATE; Roles/Users target lock, Users/Permissions/RolePermissions/UserRoles FOR SHARE). Không cấp ALL ON *.* hoặc write snapshot/audit theo suy đoán. Danh sách grants tối thiểu end-to-end **NOT_VERIFIED** vì chưa test principal thật.

Sau deployment cần inspect actual DEFINER grants, SQL_MODE, trigger identity/body/side effects, outbound/inbound FK, cross-schema metadata và orphan definers. Không đọc business data database khác, không tự approve DBA context. App startup có bootstrap writes dù demo OFF; owner phải duyệt trước startup. Development có thể log bootstrap error rồi vẫn listen, nên HTTP port mở không chứng minh schema/grants đúng.

## Bootstrap/ADMIN/demo

Startup bình thường RoleSeeder + PermissionSeeder trong một transaction, không auto migrate và không gọi DataSeeder/DevelopmentSeeder. Catalog đủ 43, defaults USER12/OWNER18/STAFF14/ADMIN41 chỉ áp dụng role vừa tạo. Chạy lại không ghi đè custom assignments hoặc gán role cho user hiện hữu. Hai quyền mùa **không cấp mặc định**, manual_manager không được đọc/đổi quyền trong audit.

Không có ADMIN account/password mặc định. Register API dùng PasswordHasher và USER. Fresh DB không có actor quản trị nên API protected không thể tự cấp ADMIN đầu tiên: owner đăng ký identity, rồi cần quy trình exact-ID assignment được DBA/owner duyệt riêng, với before/after scope check. Không copy hash, không hardcode password, không bypass policy hoặc tự chạy SQL. Đây là bước quản trị có chủ ý còn cần approval, không được che bằng auto ADMIN seed.

Demo optional, không cần để start .NET/React. Command/auto mode chỉ chạy khi đúng Development, approved allowlisted target/principal, actor có grants, 20 password secrets và journal hợp lệ. Auto mode chỉ `sporthub_development`, không manual UNKNOWN. Command có thể tạo Football, 20 USER/ranks và một current UPCOMING season (360 phút khi được cấu hình); không tạo teams/tournaments/results/snapshots/ADMIN. Owner authorization cần riêng cho demo writes và actor grants. Không bật opt-in, chạy command hoặc tạo DB mới trong audit.

## Regression authorization và Finalization

Bỏ role bypass có thể khiến OWNER/ADMIN có role nhưng thiếu exact grant nhận 403. Existing roles không tự được backfill khi boot, kể cả role ADMIN bị trống mapping có chủ ý. Không tự cấp quyền để “sửa” 403. Custom admin cần cả VIEW_ROLES + VIEW_PERMISSIONS để mở editor; MANAGE_ROLE_PERMISSIONS để lưu, UPDATE_USER_ROLES để đổi role user khác; self-elevation bị chặn. STAFF có VIEW_USERS/MANAGE_TOURNAMENTS/MANAGE_MATCHES trong defaults kế thừa; owner cần chốt scope nhân sự.

Backend JWT events kiểm tra active/credential version và thay role/permission bằng DB current state mỗi request. Guard admin khóa/check lại current grant khi mutation; UI decoded JWT có thể stale, login lại cập nhật navigation. Chưa test revocation/concurrent grant updates bằng real MySQL.

Owner-approved throwaway plan: đăng ký USER, provision exact ADMIN riêng, GET admin với/thiếu từng grant, 401 anonymous/inactive/credential change, 403 grant revoked, 409 expected-set conflict, self-elevation denial, xác nhận không xóa quyền hidden/custom. Không thử bằng manual_manager hoặc dữ liệu nghiệm thu.

Finalization fallback **Disabled**, LifecycleScheduler options **false**; current appsettings không đặt enable flags, đã kiểm tra tên keys/safe flags, không đọc local secret overrides. Guide dùng process flags Disabled để tránh opt-in còn sót, không sửa config riêng. `ControlledManualSandbox` có source support nhưng cần Development/exact target/user/sport/season/approval + permission/evidence gates; không tự bật. Scheduler chỉ ACTIVATE/CLOSE đến CLOSING trong isolated target được phép, **không tự Finalize/reset**. Preview/readiness không cấp quyền; Season 1 không replay.

## Git readiness và assets

Initial inventory: 188 status entries (Git rút gọn một số directories), 143 untracked file entries khi enumerate; working tree kế thừa nhiều task. Staging không có file. Không reset/revert/stash/commit/push. Không thể khẳng định fresh clone tương đương working tree này cho tới owner review/commit các dependencies hợp lệ.

| Giữ trong source/PR sau review | Giữ local/không đưa Git |
|---|---|
| Backend/frontend source, helpers, tests và permission catalog/matrix | .env thật, User Secrets, tokens, credentials |
| Migration 18 + Designer, V003–V005 và csproj EmbeddedResource | Private DB dumps/backups, metadata/DEFINER evidence |
| npm package.json + app package-lock, test fixtures không secret | node_modules, bin/obj, dist, logs, local tools cache |
| Docs/operations/audits và config example rỗng | .local-database, journal/registry/authority.lock, scenario artifacts |
| 10 PNG `frontend/sporthub-user/src/assets/ranks/` + rank-assets/shared emblem | Runtime uploads; original Rank.zip không phải build dependency |

10 file tồn tại: `sat.png`, `dong.png`, `bac.png`, `vang.png`, `bachkim.png`, `lucbao.png`, `kimcuong.png`, `caothu.png`, `daicaothu.png`, `thachdau.png`. Mapping tier dùng import tương đối alias `@/assets/ranks/`, không path tuyệt đối owner. Tất cả assets hiện **untracked, không ignored**; Git chưa bảo đảm clone có ảnh. Không xóa ZIP/ảnh. ZIP không cần cho Vite build khi PNG/source được commit đầy đủ.

`.env` path hiện ignored bởi `.gitignore`, `git ls-files` không có `.env`; `git log --all -- <.env paths>` không tìm thấy commit path này trong local refs. **Không đọc file hoặc historical blobs chứa secrets**. Đây không chứng minh chưa từng commit key dưới appsettings/file tên khác hoặc remote refs chưa fetch; lịch sử key thật theo filename khác chưa kiểm tra nội dung. Nếu owner nghi key đã push, cần security review/rotation riêng; audit không sửa credential hoặc tự clean history.

Tracked-path inventory không có env/dump/log/registry/bin/obj/node_modules/dist artifacts. Không nhầm class `SourceBackup.cs` trong test source với backup dữ liệu. Browser `.browser.mjs` hiện dùng Playwright ở local tools directory, không phải dependency được npm ci cài; browser harness trên máy mới cần setup tools riêng và **NOT_VERIFIED**, không bắt buộc để chạy app.

## Verification mới trong lượt này

| Lệnh/phạm vi | Kết quả |
|---|---|
| `dotnet build ...SportHub.API.csproj -c Release --no-restore` | PASS, 0 warnings, 0 errors |
| `dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj -c Release --no-restore` với OutDir local và MySQL opt-in tắt | 434 PASS, 1 SKIP, 0 FAIL |
| `node --test --test-concurrency=1 tests/*.test.mjs` | 214 PASS, 0 FAIL |
| `npm.cmd run build` trong frontend app | PASS |
| `git diff --check` | PASS sau cập nhật docs/config mẫu; chỉ có cảnh báo Git chuẩn hóa LF/CRLF |
| Secret placeholders `.env.example` | PASS: sensitive fields empty, không copy từ .env |
| Fresh DB/migration/startup/auth/browser real | NOT_EXECUTED |

OfflineSchemaExportTests xác minh 18 migrations, last id đúng, GenerateScript không mở connection, không CREATE DATABASE/SET GLOBAL, supplemental table tạo một lần; model snapshot và chain tests PASS. Không có migration SQL thực thi. Logs mới `fresh-*.tmp.log` ignored, không chứa secret thật do audit không lấy chúng. Không lấy tests của lượt trước thay lượt mới.

## Bàn giao và điều kiện kiểm chứng còn thiếu

Hướng dẫn từng bước tại [fresh-clone-setup.md](../operations/fresh-clone-setup.md): clone đủ source → prerequisites/restore/build → private config → STOP xin approval DBA exact fresh target → schema18 → inspect inventory/grants/DEFINER → startup bootstrap → React → register/login → provision ADMIN riêng → optional demo. Mỗi bước lỗi dừng, không cấp thêm quyền hoặc replay DDL để ép PASS.

Trước khi claim fresh-install PASS cần owner phê duyệt một throwaway DB riêng và kiểm chứng: empty provenance, case/collation/InnoDB, 18 migrations từ 0, exact 34 tables/23 triggers/FK/index inventory, trigger side effects/definers, binary logging compatibility, least-privilege runtime, bootstrap lặp/custom preservation, register/login/ADMIN provisioning, frontend CORS/HTTPS/local uploads và 401/403/409 scenarios. Chạy lại startup không nhân user/roles/grants; protected databases unchanged. Không tự tạo throwaway target hoặc cấp authorization Stage B từ báo cáo này.

**Files thay đổi của lượt audit:** README.md (gồm encoding), .gitignore, backend `.env.example`, docs/operations/fresh-clone-setup.md (mới), docs/operations/development-database-quickstart.md (banner), docs/audits/roles-permissions-seeder-ui-audit-report.md (đính chính JWT), báo cáo này (mới). Những modified/untracked khác là trạng thái kế thừa, không bị ghi đè.
