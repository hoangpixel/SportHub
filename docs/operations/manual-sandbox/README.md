# Sandbox thực hành — chuẩn bị offline, chờ owner phê duyệt

**Phân biệt phiên bản:** tài liệu này là legacy manual path **17 EF + external V003–V005**. Fresh Development mới dùng [EF-managed chain 18](../development-database-quickstart.md); không chạy SQL bổ sung riêng lần nữa. Manual database đang UNKNOWN không được auto-seed/migrate 18 hoặc adopt tự động.

Chỉ `localhost:3306/sporthub_manual_test`. **Các lệnh dưới đây CHƯA được chạy.** Không cho phép thực thi vì file hướng dẫn đã tồn tại. Owner phê duyệt riêng sử dụng container rỗng/accounts/schema/grants/bootstrap/seed/startup trước khi thao tác. Không root trong API/EF connection; không clone/đọc/ghi ba protected DB, không legacy E2E runner, không Stage B/finalization/scheduler.

## 1. DBA xác nhận container rỗng do owner tạo — Workbench, từng block

Owner đã xác nhận ngày 19/11/2026: database này do owner vừa tạo, 0 bảng; hai accounts chưa tồn tại. Đây là provenance attestation của owner, **chưa phải kết quả DB verification của Codex hoặc authorization ghi**. Mở [01-dba-create.sql](01-dba-create.sql), dùng saved DBA connection tự quản trị, TCP localhost:3306. Xác nhận MySQL **8.0.46**, `lower_case_table_names=1`, đúng một schema target và **0 tables/views/triggers/routines/events**. Owner ghi lại thời điểm/approval reference cho việc dùng container rỗng này. Nếu có object/dữ liệu không rõ nguồn gốc, STOP, không tự nhận hoặc cleanup. File không còn CREATE DATABASE; không DROP/recreate. Execute từng block, STOP khi lỗi; CREATE USER không dùng IF NOT EXISTS và account đã tồn tại vẫn BLOCKED.

Với `log_bin=1`, `log_bin_trust_function_creators=0`, **không dùng limited deploy account chạy migrations**. Dùng one-time DBA SQL deployment tại bước 3, chỉ sau approval riêng cho DBA identity đã có đủ quyền tạo trigger dưới binary logging. Không cấp global SUPER mới, không SET GLOBAL/SESSION sql_log_bin hoặc đổi trust flag (server còn có protected DBs). Nếu không có existing approved DBA capability thì deployment vẫn BLOCKED.

Expected: database mới rỗng, hai account mới:

- `sporthub_manual_deploy@localhost`: limited DDL/DML chỉ sandbox, không API, không global/GRANT OPTION. Không đủ cho trigger deployment với policy hiện tại; có thể để account locked nếu không cần sử dụng, do DBA quyết định riêng. Không đưa credential này vào runtime hoặc tự nâng quyền.
- `sporthub_manual_demo@localhost`: ban đầu USAGE; runtime table grants cấp sau schema.

`IDENTIFIED BY RANDOM PASSWORD` trả generated passwords trong private Workbench result grid. Owner lưu trong password manager; không export/screenshot/log hoặc paste vào terminal command. Khi helper hỏi, nhập **ẩn** đúng password tương ứng. Không dùng root hoặc Stage A credentials trong helper. DBA session có thể có quyền rộng, **không phải runtime quyền**.

## 2. Owner cấu hình Development secrets — PowerShell tại repo root

Kiểm tra port 5170 chưa có listener; nếu có, dừng để xác định service, **không tự kill**. Không transcript/verbose HTTP tracing. Các command parameter bên dưới không chứa password.

```powershell
Get-NetTCPConnection -LocalPort 5170 -State Listen -ErrorAction SilentlyContinue
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
# Remove stale process overrides so reviewed User Secrets win. Only this terminal is affected.
Remove-Item Env:ConnectionStrings__DefaultConnection -ErrorAction SilentlyContinue
Remove-Item Env:Jwt__E2ETtlSeconds -ErrorAction SilentlyContinue
$env:RankSeasons__Finalization__Mode = 'Disabled'
$env:RankSeasons__LifecycleScheduler__Enabled = 'false'
$env:DemoSeed2026__Enabled = 'false'
$env:AzureStorage__ConnectionString = ''
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\manual-sandbox-owner.ps1 -Action Configure -OwnerApproved
```

Expected: `Development User Secrets configured; duration=360 ... opt-in OFF ... Disabled`. Helper hỏi runtime DB password và **owner-chosen demo password 12–100 ký tự**, ghi 20 password keys qua JSON stdin vào `dotnet user-secrets set`, không argv/log. Demo dùng cùng supplied development password để thuận tiện, không hardcoded; có thể chỉnh từng key bằng Manage User Secrets nếu cần unique passwords. Giữ password này để login. User Secrets là Development storage, không phải encrypted production vault.

Helper tạo JWT key mới riêng, đặt issuer/audience, Azure disabled, CORS localhost:5173, 360 phút. Nó merge User Secrets hiện có của **project API**, không sửa `.env`/appsettings và không kết nối DB ở Configure. Trong Manage User Secrets, owner xóa `Jwt:E2ETtlSeconds` **nếu key cũ tồn tại**: override này chỉ hợp lệ cho E2E cũ, không đặt TTL override trên manual sandbox. Không thay lifetime validation. Cần owner chấp thuận việc đổi local configuration này. Không chạy Configure lại sau seed nếu không muốn thay JWT/demo login secrets.

Kiểm tra bằng **Manage User Secrets** trong editor private, không `dotnet user-secrets list` ra terminal. Nếu có environment/CLI overrides khác cho `DemoSeed2026__*`, `RankSeasons__*`, ConnectionStrings/JWT/Azure, phải review/clear chúng trong các terminal API/seed; không dùng launch profile cũ. `RemoteSigned` chỉ cho child process chạy local reviewed helper, không đổi policy toàn máy; nếu organization policy chặn, **STOP**, không nới GPO.

## 3. DBA triển khai đúng schema, rồi grants

Owner cần .NET 10 SDK và compatible `dotnet-ef` **10.0.x**. Packages EF thực tế 10.0.11, MySQL provider 10.0.9; CLI **10.0.13** đã xuất thành công với SDK **10.0.401**, không cần downgrade chỉ vì lệch patch. Helper kiểm tra major/minor 10.0, không pin exact patch. Không dùng runtime account để migrations.

Sau Configure, owner có thể xuất SQL **offline**, không chạy database update:

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\manual-sandbox-owner.ps1 -Action ExportSchema -OwnerApproved
Get-FileHash .\.local-database\manual-sandbox-schema\17-ef.sql -Algorithm SHA256
```

Expected: `.local-database/manual-sandbox-schema/17-ef.sql`, chain 0 → `20261117102249_AddRankSeasonFinalizationAudit`; existing export không bị ghi đè. Design-time factory chỉ tạo context, không Open/Migrate/EnsureCreated; helper không start host hay nhận DBA credential. Review generated SQL có đúng 17 history inserts, chỉ source migrations, không USE/protected-schema reference/destructive database command; giữ hash và source version. Action Migrate cũ giờ **từ chối trước prompt/connection**. Không chạy EF database update bằng runtime/deploy/root connection.

ExportSchema chạy explicit Release build `--no-restore`, rồi EF script `--no-build -- --offline-schema`. Factory ở path này không đọc appsettings/User Secrets/.env; chỉ dùng non-secret offline.invalid descriptor, không Open hoặc auto-detect server. Lỗi build/tool/context sẽ hiện exit code và diagnostics đã redact (secret-store actions vẫn không in output). Nếu cached assets thiếu: STOP để owner review dependency restore riêng; helper không tự restore/network hoặc đổi NuGet config/permissions. Nếu thấy “NuGet.Config … Access denied” ở implicit build cũ, không kết luận version mismatch; kiểm tra Release build offline trước. Không xóa export đã có để replay.

**Điểm phê duyệt ghi:** DBA review exported SQL rồi dùng existing approved administrative Workbench connection, chỉ selected target schema `sporthub_manual_test`. Chạy `SELECT DATABASE(),CURRENT_USER(),@@port,@@log_bin,@@log_bin_trust_function_creators;`, xác minh lại container vẫn rỗng và quyền effective cần cho binary-log trigger creation. Không có DBA capability phù hợp thì STOP; tên account DBA không tự chứng minh quyền.

DBA triển khai exported EF SQL một lần. **Workbench delimiter review là bắt buộc:** generated provider script có thể không chứa client DELIMITER cho compound triggers. Với mỗi CREATE TRIGGER, DBA chuẩn bị private Workbench copy: đặt `DELIMITER $$` trước trigger, thay **chỉ terminator ngoài cùng** bằng `$$` (`END;` thành `END$$` với BEGIN/END), rồi `DELIMITER ;`; giữ nguyên body và internal semicolons. Simple SIGNAL trigger cũng cần correct outer terminator. Không split mù theo `;`, không đổi business definition/DEFINER hoặc đánh dấu history bằng tay. So body với source và review copy trước execution. Nếu không xác định chắc command boundaries, STOP để DBA dùng deployment client bảo toàn EF command boundaries; không chạy thử trên database. Bản raw export/hash giữ nguyên. MySQL DDL không atomic: lỗi/ngắt → dừng, lưu last statement/actual partial state, không replay từ đầu, DROP/reset hoặc fake migration history.

DBA Workbench xác minh `SELECT COUNT(*) FROM sporthub_manual_test.__EFMigrationsHistory;` = **17**. Có 21 migration source files nhưng csproj loại 4 historical files; dùng compiled chain, không chạy `migrations.sql`/`migrations_clean.sql` cũ hoặc tạo migration mới.

Sau đó **cùng approved DBA Workbench connection**, chọn default schema bằng UI **sporthub_manual_test**. Chạy `SELECT DATABASE(), CURRENT_USER(), @@port;` và xác nhận target/identity. Mở, review và chạy **một lần theo thứ tự**, giữ DELIMITER blocks nguyên:

1. `docs/database/versions/V003__ranked_match_provenance.sql`
2. `docs/database/versions/V004__team_elo_registration.sql`
3. `docs/database/versions/V005__season_receipt_sequence.sql`

Đây là proposed manual DBA deployment trên schema mới, cần approval riêng ngoài historical header “guarded verifier”; không sửa guards/script gốc hoặc gọi verifier. V003 cần six supplemental tables absent; V004 backfill chạy trên tables mới rỗng. **Không chạy** `supplement-integrated-schema.sql`, `complete-develop-schema.sql` hoặc `reconcile-existing-sporthub-db.sql`: chúng không thuộc chain 17 EF + V003–V005 của demo này.

DBA chạy [04-dba-review-metadata.sql](04-dba-review-metadata.sql), rồi SELECT đầu [02](02-dba-runtime-grants.sql): **17 migrations / 34 InnoDB base tables / 23 triggers**. Đối chiếu exact inventory/body với source; review timing/event/order, SQL_MODE, charset/collations, actual DEFINER/effective grants và FK/trigger dependencies. Không specified DEFINER thì identity tạo trigger trở thành DEFINER: với workflow này thường là DBA, **không phải runtime/deploy**. Không tự approve privileged DEFINER vì body match; owner/DBA phải chấp nhận context riêng. Không drop/revoke privileges của definer làm orphan/broken triggers. Nếu không chấp nhận context đó, STOP để review một definer-specific deployment riêng, không rewrite headers tự động. Private definitions/DEFINER/grants giữ local, không Git/report công khai. Unknown object/body, cross-schema dependency, missing visibility hoặc counts sai → STOP trước grants/startup.

Sau review/approval metadata, execute runtime grant blocks 02. Runtime có SELECT sandbox + table-specific DML; **không CREATE/ALTER/TRIGGER/ADMIN/GRANT OPTION**, không write snapshot/finalization/VOID audits. Không schema-wide runtime ALL hoặc quyền ở DB khác. Đây là proposal chưa live-tested; lỗi không cho phép tự mở rộng grants. DBA one-time broad capability không trở thành API privilege.

Workbench **runtime connection mới** xác minh:

```sql
SELECT DATABASE(), CURRENT_USER(), @@port;
SHOW GRANTS;
```

Expected `sporthub_manual_test`, `sporthub_manual_demo@localhost`, 3306 và grants đúng 02, không inherited/global write/admin grants/roles. Nếu khác: **BLOCKED**, không startup. Không test quyền bằng cách thử ghi protected DB.

## 4. Bootstrap trước seed — một lần startup có chủ đích

Giữ demo opt-in OFF, trong terminal đã cấu hình ở bước 2:

```powershell
dotnet run --project backend/SportHub.API/SportHub.API/SportHub.API.csproj --configuration Release --no-launch-profile --urls http://localhost:5170
```

**Writes cần owner duyệt:** API normal startup transaction tạo missing USER/OWNER/STAFF/ADMIN Roles, Permissions.All, RolePermissions mặc định **chỉ cho roles vừa tạo**. Không accounts/sports/migrations/demo seed. Không tự grant MANAGE_RANK_SEASONS/FINALIZE_RANK_SEASONS. Scheduler Disabled worker chỉ ghi log, không tick DB. Development có thể tiếp tục serve dù Auth bootstrap lỗi; **log “Không thể khởi tạo…” là BLOCKED**, không coi “Now listening” là bootstrap PASS.

Terminal thứ hai ở repo root, sau khi owner kiểm tra đúng process/config sandbox, đăng ký actor qua API thật:

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\manual-sandbox-owner.ps1 -Action RegisterActor -OwnerApproved
```

Chọn private manager password 12–100 ký tự, lưu password manager. Request POST localhost `/api/auth/register`, server hash password + UserProfile + USER link. Expected chỉ in `ActorUserId=N`, không token/password. Không dùng username user01 để bootstrap; `manual_manager` là **tài khoản vận hành riêng**, nên database sẽ có **21 users** sau demo seed, trong đó 20 demo users. Nếu 409 existing actor, dừng review, không adopt/re-register/reset password. Dừng API bằng **Ctrl+C ở terminal của chính process vừa mở** trước bước DBA tiếp theo.

DBA mở [03-dba-bootstrap-actor.sql](03-dba-bootstrap-actor.sql), thay `@manual_actor_id=0` bằng N thực tế. Chạy SELECT và review exact username/status, 4 base roles, 3 management permission definitions, 0 Sports/Seasons. Execute transaction statements, kiểm tra affected rows (1 role, 1 grant, 2 user-role links, 1 Football), rồi DBA issue `COMMIT;` riêng; mismatch/error thì `ROLLBACK;`, stop. Ghi FootballSportId=S và ActorUserId=N.

Actor có USER + **STAFF** để vượt đúng React Tournament role gate (không bypass); STAFF có existing standard permission set bao gồm MANAGE_TOURNAMENTS/MANAGE_MATCHES, không chỉ hai quyền này. Extra dedicated MANUAL_SEASON_MANAGER role cấp **chỉ MANAGE_RANK_SEASONS** cho actor, không sửa shared USER/STAFF. **Không FINALIZE_RANK_SEASONS**, không ADMIN. Sau grants phải login mới để JWT có current claims; API vẫn kiểm tra current DB grants.

Sau bootstrap transaction đã COMMIT thành công, DBA bỏ ba privileges chỉ cần cho lần startup đầu; chạy riêng ngoài transaction (DCL có implicit commit):

```sql
REVOKE INSERT ON sporthub_manual_test.Roles FROM 'sporthub_manual_demo'@'localhost';
REVOKE INSERT ON sporthub_manual_test.Permissions FROM 'sporthub_manual_demo'@'localhost';
REVOKE INSERT ON sporthub_manual_test.RolePermissions FROM 'sporthub_manual_demo'@'localhost';
SHOW GRANTS FOR 'sporthub_manual_demo'@'localhost';
```

Runtime còn SELECT và DML cần cho account/rank/team/match/lifecycle, không quyền viết định nghĩa role/permission. Startup sau chỉ được kiểm tra baseline đã đủ; nếu source/config mới cần thêm permission hoặc role thì sẽ BLOCKED, DBA review bootstrap riêng, không tự grant lại.

## 5. Seed một lần, 360 phút

Đặt N/S bằng actual IDs; approval reference là quyết định owner thật, không để ví dụ placeholder:

```powershell
$actorId = [int](Read-Host 'Reviewed ActorUserId')
$sportId = [int](Read-Host 'Reviewed FootballSportId')
$approvalRef = Read-Host 'Actual owner approval reference'
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\manual-sandbox-owner.ps1 -Action EnableSeed -OwnerApproved -ActorUserId $actorId -SportId $sportId -ApprovalReference $approvalRef
Remove-Item Env:DemoSeed2026__Enabled -ErrorAction SilentlyContinue
dotnet run --project backend/SportHub.API/SportHub.API/SportHub.API.csproj --configuration Release --no-launch-profile -- --seed-demo-2026
if ($LASTEXITCODE -ne 0) { throw 'BLOCKED: preserve registry/partial state; do not retry or cleanup.' }
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\manual-sandbox-owner.ps1 -Action DisableSeed -OwnerApproved
```

Expected `20 accounts, 20 registered ranks, 1 UPCOMING season`, EndAt khoảng **now + 360 phút**, registry COMPLETE tại `.local-database/manual-functional-sandbox/registry.json`. Ghi SeasonId/EndAt. Không activate/finalize tự động. UNKNOWN/IN_PROGRESS/`.pending` hoặc mismatch: giữ evidence, dừng để review exact IDs, không directory mới/cleanup. Opt-in OFF lại trước mọi normal startup.

## 6. API + React và TC01

Terminal API ở repo root, Development env như bước 2 (không còn connection override, seed Disabled):

```powershell
dotnet run --project backend/SportHub.API/SportHub.API/SportHub.API.csproj --configuration Release --no-launch-profile --urls http://localhost:5170
```

Startup vẫn kiểm tra/bổ sung missing Auth baseline nếu có; nếu sandbox chuẩn thì expected không thêm records mới. Không automatic migrations/demo/scheduler/finalize. HTTP local có UseHttpsRedirection: không đặt HTTPS redirect port từ launch profile/env cũ; nếu môi trường bắt buộc HTTPS thì cấu hình/trust cert và dùng URL đó đồng bộ, không sửa middleware.

Terminal React:

```powershell
Set-Location .\frontend\sporthub-user
$env:VITE_API_BASE_URL = 'http://localhost:5170/api'
npm.cmd run dev -- --host localhost --port 5173 --strictPort
```

Expected API localhost:5170, React `http://localhost:5173` (strictPort không tự chuyển port/CORS). Không chạy npm install nếu dependency chưa được owner duyệt; nếu missing, chuẩn bị dependencies riêng rồi quay lại. Mở React, bắt đầu **TC01 Login user02** bằng supplied demo password. Manager dùng manual_manager/private password, vào `/admin/rank-seasons` và `/admin/tournaments`.

Tiếp tục [17 test cases và 8-team recipe](../rank-seasons-development-demo-2026-guide.md#3-test-cases-theo-thứ-tự): owner activate ngay trước EndAt, tạo/approve rosters, chơi 7 trận qua API/UI, chờ **6 giờ thật từ lúc seed** rồi Close và GET Preview. Real CLOSED/reset/snapshot/audit/no-double-reset vẫn **BLOCKED** bởi manual-sandbox finalization policy; không đổi mode/allowlist để ép chạy. Setup hướng dẫn này không cấp quyền finalize hoặc Stage B.

## Khi BLOCKED

Existing DB/account → dừng review, không IF NOT EXISTS/DROP/reuse. EF/tool/partial DDL/trigger error (kể cả binlog privilege) → DBA review exact new-target state; không global trust setting/grant tùy tiện hoặc replay. Missing bootstrap/grants → xem log và current DB rows/permission assignment, không auto ADMIN. 401 → login đúng credential mới; 403 → review current grants/JWT, không tự nâng quyền. Port/HTTPS/CORS → sửa đúng local configuration sau review, không đổi principal/target. Seed fail → preserve registry, không retry tự động. Mọi expected output trên là **chưa được live kiểm chứng trong lượt chuẩn bị offline**.
