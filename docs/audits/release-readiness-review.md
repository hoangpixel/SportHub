# Release Readiness Review — Auth/User/Role/Permission/Sport

Ngày: 2026-11-09. Nhánh `feat/auth-user-sport`, HEAD `2d8b95c`. Review toàn bộ thay đổi hiện có so với HEAD, không phát triển thêm tính năng và không sửa code ứng dụng trong vòng review này.

## Kết luận

**NO-GO cho PR được đánh dấu sẵn sàng merge/release. Có thể dùng gói này để mở Draft PR với blocker công khai.** Chưa xác minh được restore/build sạch bằng Swagger 10.3.0; frontend chưa xử lý đầy đủ token bị thu hồi sau đổi mật khẩu; nâng cấp schema/permissions của các feature branch cần bước dữ liệu rõ ràng. Không phát hiện cách vượt policy bằng permission cũ trong JWT qua các probe đã chạy.

Không commit, stage, push, merge, reset hoặc apply migration lên database nhóm. Chỉ tạo một báo cáo mới này và artifacts review trong `.local-database/release-readiness-20261109`. Các probe database dùng MySQL riêng, loopback, database GUID, đã drop và dừng server; service `MySQL80` hiện hữu vẫn Running.

## 1. Dependency chính thức: chưa Pass

| Kiểm tra thực chạy | Kết quả | Ý nghĩa |
| --- | --- | --- |
| `dotnet restore SportHub.sln` | Exit 1; access denied đọc `%APPDATA%/NuGet/NuGet.Config` | Môi trường chặn cấu hình NuGet cá nhân. |
| `dotnet build SportHub.sln --configuration Release --no-restore` | Exit 0, 0 warnings/errors | **Không đánh dấu Pass dependency chính thức**: assets cũ thực tế resolve Swagger 10.2.3. |
| Restore riêng với official NuGet source và obj mới | Exit 1, NU1801/NU1101/NU1900 | Không tải được service index nuget.org; cache thiếu 10.3.0; vulnerability audit cũng chưa chạy được. Không kết luận package không tồn tại trên NuGet. |
| Release build với obj mới, `--no-restore` | Exit 1, 2 errors | Chặn ở dependency chưa restore; chưa đủ bằng chứng để kết luận source compile lỗi với 10.3.0. |

Lần thử isolated dùng `OfficialReview.props` chỉ đổi đường dẫn obj theo tên project, không override PackageReference. `NuGet.official.config` chỉ trỏ `https://api.nuget.org/v3/index.json`. Không import/chạy `OfflineValidation.targets`, không đổi version Swagger trong vòng review này. `dependency-evidence.json` lưu cả assets cũ 10.2.3 và yêu cầu isolated `[10.3.0, )` chưa resolve.

**Cách gỡ blocker:** chạy trên máy/CI có quyền đọc NuGet.Config và kết nối NuGet, dùng obj sạch cho từng project, restore/build Release không có override. Xác nhận assets resolve 10.3.0, chạy kiểm thử với đúng DLL Release, rồi chạy vulnerability audit. Không dùng lại kết quả `--no-restore` dựa trên assets 10.2.3 để đóng blocker.

## 2. Migration EnforceUniqueRoleName

Đã review migration/designer/snapshot: chỉ đổi `Roles.Name` longtext → varchar(50) và tạo `IX_Roles_Name` unique; Down bỏ index và mở lại longtext. Không sửa migration lịch sử. Probe dùng schema tới `20261019060429_ConfigureUserSportRankAndSupportChat` trên database mới riêng rồi nâng cấp:

| Fixture | Quan sát thực tế |
| --- | --- |
| USER/ADMIN hợp lệ, không trùng, dài ≤50 | Nâng cấp thành công, giữ cả hai role. |
| Hai role tên DUPLICATE | CREATE INDEX lỗi; cột **đã là varchar(50)**, migration history chưa ghi migration mới. |
| Một tên 60 ký tự, session SQL mode không strict | Migration chạy xong nhưng tên **bị cắt còn 50**. Đây là tái hiện mất dữ liệu trong fixture, không phải dữ liệu nhóm. |

MySQL DDL có implicit commit; không được xem cả migration nhiều câu lệnh là transaction có thể rollback trọn vẹn. [MySQL: implicit commits](https://dev.mysql.com/doc/refman/8.0/en/implicit-commit.html).

Điều kiện trước khi nâng cấp DB đang dùng:

1. Backup đã kiểm tra restore; chạy rehearsal trên bản sao DB và ghi lại thời gian khóa bảng. Dừng/serialize role writes và chỉ một migration runner.
2. Xác nhận schema thực sự có `Roles`, `Name`, đúng migration history/charset/collation; không nhầm DBML snake_case với schema EF hiện hữu. Kiểm tra trạng thái nâng cấp dở (`varchar(50)` nhưng thiếu index/history).
3. Chạy `tests/preflight-role-name.sql`: không tên >50 và không trùng theo collation unique index thực tế. Kiểm tra thêm tên rỗng/whitespace, trailing spaces và quy tắc normalize của hệ thống. Không tự truncate/rename/merge role hoặc xóa association.
4. Xác nhận strict SQL mode ở connection chạy migration; strict mode không thay thế preflight. Duplicate/collation collision vẫn có thể làm bước tạo index thất bại sau bước ALTER.
5. Quyết định xử lý bất thường và recovery trước khi apply. Down không khôi phục tên đã bị cắt; sửa DB dở phải dựa trên schema/history đã kiểm tra và backup, không blindly chạy lại.
6. Sau migration kiểm tra unique index, row counts, role-permission/user-role associations, login/admin policies và pending model changes. Không tự apply lên database nhóm trong review này.

## 3. Compatibility hiện tại và cached feature branches

Chỉ so sánh được các ref đang lưu local. `git fetch origin develop feat/auth-user-sport` vẫn bị từ chối ghi `.git/FETCH_HEAD`; không tuyên bố remote mới nhất hoặc đã thử merge.

| Thành phần | Trạng thái ở working tree hiện tại | Khi tích hợp branch khác |
| --- | --- | --- |
| Program.cs | Giữ DI Rank/Support/CurrentUser; thêm JWT event/filter; seed transaction; ngoài Development fail startup khi seed lỗi | Giữ các DI mới của Booking/Venue và middleware riêng, không ghi đè Program bằng nguyên file của một nhánh. Cần secret/connection/CORS trên mọi instance. |
| AppDbContext/snapshot | Quan hệ Rank/Chat giữ nguyên; chỉ Role.Name/index thay đổi | Venue branch thêm entities/FKs/defaults/migrations; cần hợp nhất model và snapshot, kiểm tra migration order. Không tự generate migration làm drop bảng của module khác. |
| IUserRepository | Các method Support đang dùng (`GetByIdAsync`) giữ nguyên; thêm DeleteIfUnreferencedAsync, implementation hiện tại đầy đủ | Caller cũ không đổi; implementation/fake mới phải implement method mới. Khi thêm FK Venue/Booking phải review hành vi xóa và bảo toàn references. |
| IImageStorageService | Hai implementation và ba controller hiện tại đã đổi đồng bộ | Signature DeleteAsync(url,folder) là breaking change cho caller/implementation cũ. UploadAsync còn hai tham số nhưng chỉ nhận avatars/ID hoặc sports/ID; không phải storage generic cho module mới. Cached Venue/Booking chưa có caller upload venue mới; không khẳng định đã xảy ra lỗi upload venue. |
| RoleSeeder | Task<List<int>> trả role mới, caller await cũ có thể bỏ qua return | Program hợp nhất phải giữ IDs và transaction. Không gọi standalone RoleSeeder rồi bỏ qua IDs trước PermissionSeeder. |
| PermissionSeeder | Yêu cầu newRoleIds; preserve admin grants, không tự cấp quyền mới cho role cũ | Caller một tham số ở các branch cũ sẽ không compile nếu giữ nguyên sau merge. Các permission mới cần migration dữ liệu/bootstrap có chủ đích, không chỉ sửa defaults. |

Cached refs đã đọc:

- Rank `82fd630`: controller/service/entities hiện tại đã có chức năng tương ứng; giữ UserId ClaimTypes.NameIdentifier và AllowAnonymous của public rank endpoints. Chưa build một cây đã tích hợp branch đó vì không merge trong review.
- Support `2789450`: có policy granular thay cho role checks, thay `VIEW_SUPPORT/MANAGE_SUPPORT` bằng CREATE/VIEW/ASSIGN/SEND permissions. **Rủi ro tích hợp có căn cứ:** seeder hiện tại không cấp permission mới cho role đã tồn tại. Probe xác nhận quyền mới không tự có grants. Nếu chỉ ghép policy/default arrays rồi deploy vào DB cũ, role cũ có thể nhận 403. Cần explicit grant migration/approval policy bảo toàn chỉnh sửa admin. Cached USER defaults của branch Support còn thiếu CREATE_CONVERSATION trong khi endpoint tạo yêu cầu quyền này; cần owner Support xác nhận/sửa khi tích hợp.
- Venue `a1a09ad`: thay Program/AppDbContext/snapshot/Permissions/seed và thêm factory design-time, migrations, tests. Giữ factory và connection cấu hình ngoài; hợp nhất snapshots; các FK User/Sport mới hiện là Restrict trong cached model, nhưng cần chạy integration trên cây hợp nhất.
- Booking `ddd2277`: có DI IBookingRepository/IBookingService mới; không được mất khi hợp nhất Program. Chưa runtime test cây hợp nhất.
- Team/Tournament `6df3fda`: cached branch chỉ thay DBML trong diff riêng; chưa có implementation/caller để chứng minh runtime compatibility.

Support hiện tại trong working tree vẫn có các endpoint `[Authorize(Roles=...)]`. JWT event cập nhật role từ DB nên việc gỡ role có hiệu lực. **Gỡ permission nhưng giữ STAFF role không tự khóa endpoint chỉ kiểm tra role.** Đây là policy của module hiện tại, không phải permission cũ trong token vượt qua policy. Không tuyên bố toàn bộ Support đã dùng permission-based authorization.

## 4. CurrentAccountJwtEvents và hiệu năng

Flow đã kiểm tra: token phải qua signature/issuer/audience/lifetime/HS256; event đọc user ID, load user hiện hành, reject tài khoản thiếu/inactive/banned hoặc credential version sai, xóa toàn bộ claim của RoleClaimType và `permission` trên identity rồi chỉ thêm role/permission từ DB. Policies yêu cầu authenticated user và exact claim `permission`. Không có claims transformation thứ hai trong Program hiện tại.

Probe trực tiếp dùng implementation thật + MySQL riêng, principal có ADMIN và MANAGE_ROLE_PERMISSIONS cũ nhưng DB chỉ USER: hai grants cũ bị loại bỏ. Khi xóa toàn bộ role permissions trong DB, principal mới không còn permission. Kết hợp với bằng chứng HTTP/JWT 98 ca của vòng trước, chưa phát hiện stale-permission bypass trong các policy thuộc phạm vi. Probe vòng này dùng assemblies đã build trước với Swagger 10.2.3; **không thay thế release validation dependency chính thức**.

DbCommandInterceptor đo được:

- Event load account = **1 SELECT** với JOIN Profile → UserRoles → RolePermissions → Permissions; không có lazy loading/N+1 trong đoạn này.
- Event + UserService.GetCurrentUserAsync = **2 SELECT**, dù cùng scoped DbContext: LINQ FirstOrDefaultAsync vẫn gửi query lần hai.
- 100 lần handler tuần tự, loopback MySQL fixture nhỏ: median **2.763 ms**, p95 **4.658 ms**. Đây không phải HTTP benchmark/load test hoặc SLO Production.

JOIN trả lặp dữ liệu User/Profile theo số grants, có tracking/materialization. Không gọi mọi nested Include là Cartesian explosion giữa sibling collections; shape hiện tại chủ yếu tăng theo tổng grants mỗi role. EF mặc định single-query khi chưa cấu hình split. [EF Core single/split queries](https://learn.microsoft.com/en-us/ef/core/querying/single-split-queries).

Rủi ro chưa đo: p95/p99 khi nhiều role/grants, concurrency, DB xa hoặc mất kết nối. Tất cả request có token hợp lệ phụ thuộc DB; kể cả endpoint AllowAnonymous có bearer header vẫn có thể chạy authentication. Thay đổi quyền giữa thời điểm event query và action vẫn có race ở request đang chạy; không hứa thu hồi request đã được authorize. Nếu tối ưu, ưu tiên projection/no-tracking chuyên biệt và tái sử dụng account trong request; không thêm cache quyền nhiều phút làm mất tính thu hồi.

## 5. Frontend sau contract

Đã chạy lại **6 unit tests pass**, **Vite build pass**, warning bundle lớn. Thêm 9 assertions bằng Vite SSR/service adapter và thực thi submit-handler trích nguyên từ component với dependency mock; cả 9 chạy thành công, trong đó có assertions **xác nhận lỗi hiện tại**, không phải 9 acceptance tests tất cả chức năng đúng. Không chạy browser E2E hoặc Azure thật.

| Luồng | Kết quả review |
| --- | --- |
| Login | Service trim identifier, lưu token API; password không bị trim; probe pass. Backend official-build E2E còn bị chặn. |
| Phân quyền | authz không nhận token hết hạn/lỗi và không merge quyền storage; 6 unit tests pass. ProtectedRoute vẫn chỉ kiểm tra token có tồn tại, SSR tái hiện expired token vẫn render child. API vẫn chặn; đây là frontend guard có trước, chưa đồng bộ với helper mới. |
| Dynamic role | Role custom có VIEW_USERS được API policy chấp nhận nhưng admin AccessRoute hardcode ADMIN/OWNER/STAFF; SSR xác nhận bị chặn. Có trước đợt sửa, không phải regression mới. Chốt quyền UI nếu tiếp tục hỗ trợ custom role. |
| Password | Hai confirmation aliases khớp; min 8–100 đúng. Handler thành công vẫn giữ token/localStorage và không điều hướng login, trong khi backend nay thu hồi token. **Regression contract đã xác nhận**. Cần thông báo đăng nhập lại, xóa session và điều hướng có chủ đích sau success. |
| Avatar | Service admin gọi đúng `/admin/users/{id}/avatar`, không self; probe pass. Self/avatar flow dùng multipart đúng tên file. Local API upload đã test vòng trước; chưa browser E2E/Azure. |
| Sport | Probe xác nhận duration 0 không bị đổi thành 60, status create giữ INACTIVE, update bỏ status thành null, page 0→1 và status filter đúng. Upload icon vẫn cần UPDATE_SPORT; user chỉ CREATE_SPORT có thể tạo xong nhưng bước upload sau đó 403 nếu UI cho chọn icon — kiểm tra source/policy, chưa tái hiện browser. |
| Quyền đổi trong DB | API cập nhật ngay; menu vẫn đọc JWT snapshot. `/me` có quyền mới nhưng helper không dùng snapshot đó; có thể còn nút cũ hoặc thiếu nút mới tới login lại. Rủi ro UX đã biết, không backend privilege bypass. |

## 6. Backlog P0/P1/P2 và mức độ bằng chứng

| ID | Mức độ | Vấn đề còn lại | Bằng chứng / nguồn gốc | Cách đóng |
| --- | --- | --- | --- | --- |
| R01 | P1 blocker | Restore/build chính thức 10.3.0 và audit dependency chưa xác minh | Đã chạy và fail do môi trường; build dùng assets cũ exit 0 là false assurance | Clean official restore/Release build/test/audit trên CI có mạng. |
| R02 | P1 blocker nâng cấp | Migration có thể partial DDL/truncate nếu dữ liệu không hợp lệ | Đã tái hiện trên MySQL riêng; chưa biết DB nhóm có dữ liệu lỗi không | Preflight/collation/strict mode/backup/rehearsal/recovery. Không tự apply. |
| R03 | P1 blocker tích hợp Support | Permission granular mới không được grant cho role cũ; USER cached defaults thiếu CREATE_CONVERSATION | Static cached branch + runtime seeder probe; chưa merge/deploy branch | Owner thống nhất explicit grant migration và test role cũ/customized. |
| R04 | P1 blocker frontend contract | Đổi password xong giữ JWT đã bị thu hồi | Đã thực thi handler bằng mock, đối chiếu backend revocation; do thay đổi contract đợt trước | Xóa session/điều hướng login sau success; thêm test và E2E. |
| R05 | P1 | ProtectedRoute cho token hết hạn render page | SSR tái hiện; guard có trước, không API bypass | Dùng isAuthenticated/getAuthClaims ở guard; test navigation. |
| R06 | P2 | Custom role có permission bị chặn bởi role whitelist UI | SSR tái hiện; có trước | Quyết định permission-first navigation và test custom roles. |
| R07 | P2 | Query lặp và overhead JOIN/tracking | Query count/thời gian fixture đã đo; tải Production chỉ là rủi ro dự đoán | Projection/tái sử dụng request account nếu cần, benchmark theo tải thật. |
| R08 | P2 | Test runner hardcode API bin/Debug, dotnet test không discover console suite | Đã đọc source; chưa chứng minh test đúng Release DLL | Runner nhận configuration/API path, kiểm tra hash và CI chạy console suite tường minh. |
| R09 | P2 | Azure, full decoder/AV, concurrent image orphan chưa kiểm chứng | Known scope/coverage gap; chưa chứng minh exploit | Test Azure thật; nếu threat model yêu cầu thì decode/re-encode/scan và garbage collection. |
| R10 | P2 | Multi-instance seed race/permission rollout | Nguy cơ từ Any→Insert/only-new-role grants, chưa chạy startup race | Serialize seed/migration và explicit rollout permissions. |
| R11 | P2 | Merge model/snapshot/caller signatures, origin CORS/secret chung | Cached source overlap được xác nhận; conflict/production failure chưa tái hiện | Fetch mới, integration branch riêng theo owner, giữ DI/FKs và chạy tests đầy đủ. |

**P0:** chưa phát hiện P0 mới được chứng minh trong phạm vi review; không đồng nghĩa đã chứng nhận toàn hệ thống an toàn. R02 có thể gây mất dữ liệu nếu bỏ qua điều kiện deploy nhưng chưa có bằng chứng dữ liệu nhóm đang bị ảnh hưởng. Các mục NEEDS_DECISION cũ (last-admin, public inactive Sport, username namespace) vẫn chưa được tự chọn phương án.

## 7. Gói review và ranh giới thay đổi

[Tải gói diff/nội dung đầy đủ](../../.local-database/release-readiness-20261109/sporthub-release-review.zip). Thư mục giải nén gồm:

- `git-status-short.txt`, `git-status-full.txt`, `git-diff-stat.txt`, `git-branches.txt`: trạng thái thật tại lúc đóng gói, gồm cả thay đổi có trước.
- `task/complete-task.patch`: diff đầy đủ mọi file của task, cả file mới dưới dạng new-file patch; `tracked-task.patch` riêng file tracked.
- `task/new-files/`: nguyên nội dung file mới chưa được Git theo dõi, giữ byte/hash; `manifest.json` là allowlist task và SHA256.
- `pre-existing-user-changes/`: patch binary/text và DOCX mới có trước, **tách khỏi task patch/allowlist**. Không đưa thư mục này vào commit task.
- `evidence/`: log official restore/build, dependency resolution, frontend tests/build, backend/frontend probes và nguồn diagnostics (không có credential thật/token).
- `package-manifest.json`: hashes toàn gói; package được kiểm tra đủ file và reverse-apply check của task patch bằng `git apply --check --reverse` (không apply thay đổi).

Ba thay đổi có trước được loại khỏi allowlist task: modified `docs/NET phân công.docx`, deleted `docs/requirements/project-requirements.md`, untracked `docs/requirements/luồng hoạt  động.docx`. File trùng tên trong task hiện có vẫn cần reviewer kiểm tra nội dung; đây là phân loại theo baseline phiên làm việc, không suy đoán tác giả từng dòng nếu người dùng đã sửa chồng sau đó.

Vòng review này chỉ thêm báo cáo Release Readiness; năm file audit trước giữ nguyên. Không dùng `git add .` để stage đợt sửa. Khi người dùng quyết định tạo commit, dùng allowlist đã review và kiểm tra staged diff riêng; hiện chưa stage bất kỳ file nào.
