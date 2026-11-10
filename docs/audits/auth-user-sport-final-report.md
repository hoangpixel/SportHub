# SportHub — Final Auth/User/Role/Permission/Sport

Ngày chốt: **2026-11-10**. Nhánh `feat/auth-user-sport`, HEAD `2d8b95c`. Không commit/push/merge và không nâng cấp database dùng chung.

## 1. Kết luận và Definition of Done

| Mức | Kết luận | Bằng chứng / điều kiện |
| --- | --- | --- |
| **A — MODULE_CODE_COMPLETE** | **Đạt phạm vi chức năng đã kiểm thử từ source hiện tại** | 101 ca runner/API và service frontend thật, 20 frontend unit/component tests, 7 schema/seeder checks đều pass. API chẩn đoán build từ source hiện tại chỉ bỏ bootstrap Swagger; không dùng DLL API cache. Không phát hiện P0/P1 chức năng còn chưa xử lý trong phạm vi đã duyệt. |
| **B — PR_READY** | **Chưa đạt — BLOCKED_BY_ENVIRONMENT (R01)** | Chưa restore/build chính thức với Swagger 10.3.0 do socket NuGet bị chặn. Không lấy API chẩn đoán hoặc kết quả cache để công bố Official Release Pass. Có thể review source/Draft PR; chưa đánh dấu ready-to-merge. |
| **C — DEPLOYMENT_READY** | **Chưa đạt** | **AWAITING_DATABASE_COPY** cho rehearsal/backup/restore dữ liệu nhóm; **AWAITING_TEAM_APPROVAL** cho rollout permission Support; production configuration chưa được xác minh. |

Việc hoàn tất mã chức năng không đồng nghĩa đã xác nhận dependency/Swagger ở Release hoặc dữ liệu deployment. Đợt này khắc phục và chạy test, không mở thêm vòng audit hay thêm Team/TeamMembers, Venue, Booking, Tournament, Rank hoặc Support nghiệp vụ.

## 2. Chức năng đã có và đã xác minh

- **Authentication:** register validate/normalize username-email, hash password, tạo profile/default USER atomic; duplicate kể cả cạnh tranh trả 409. Login username/email, kiểm tra password/status; JWT signature/issuer/audience/expiry/nbf/HS256; thiếu token 401, thiếu quyền 403.
- **JWT hiện hành:** mỗi authenticated request đọc account và grants từ DB; gỡ role/permission cũ khỏi principal trước khi thêm grants hiện tại. Ban/inactive/deleted user và credential version đổi sau password change bị từ chối. Backend không coi localStorage/claim snapshot phía UI là quyền hợp lệ.
- **User:** get/update profile, password confirmation và old-password validation, self/admin avatar theo đúng ID, admin CRUD/filter/search/page, status/role update có quyền riêng, chống inject ADMIN/status qua body, xóa user tham chiếu trả 409 và giữ history hiện hữu.
- **Role/Permission:** create/list/detail và cập nhật grants theo API thực tế hiện có; validate unknown/null/duplicate, atomic write, unique Role.Name và seed lặp không khôi phục grants admin đã gỡ. Không tạo thêm role delete/rename API khi chưa có yêu cầu.
- **Sport:** CRUD/search/status filter/page, duration số nguyên dương, create status/update giữ status khi bỏ qua, icon upload/URL validation, FK restrict/conflict 409; DTO tích hợp giữ DefaultMatchDurationMinutes.
- **Frontend auth:** đổi password xóa session trước thông báo rồi login; invalid/expired token không render ProtectedRoute. Avatar admin gửi đúng target; service Sport giữ duration/status/page contract. Input icon trong SportsPage thực tế đã được bọc bởi `canUpdateSport`; nhận định cũ về user chỉ CREATE_SPORT chọn icon không được coi là lỗi đã chứng minh và không cần sửa UI này.

Luồng live mới dùng **frontend services thật + HTTP thật** trên database dùng riêng: register → USER login → `/users/me` → admin API 403; ADMIN login/admin API 200; đổi password/logout/login mới; JWT cũ 401; BANNED/INACTIVE 401; role/permission thay đổi áp dụng trên token còn hạn; SSR ProtectedRoute chặn expired token. Không gọi đây là browser E2E.

## 3. Các việc cuối cùng đã thực hiện

| Thay đổi mới của đợt cuối | File / lý do |
| --- | --- |
| Bổ sung 15 giới hạn cột còn thiếu, giữ cấu trúc tích hợp | `Data/AppDbContext.cs`: username/email/hash, profile strings, role/permission description/name, sport name/icon/status. Explicit cascade cho profile/junctions giữ nguyên hành vi trước. Không refactor AppDbContext hoặc thêm quan hệ Team. |
| Migration bổ sung, không sửa lịch sử | `20261110033455_AlignAuthStringLengths.cs` + designer và snapshot do EF scaffold: chỉ thu hẹp các cột theo giới hạn đã chốt. Preflight bắt buộc trước upgrade DB cũ. `EnforceUniqueRoleName` và mọi migration trước đó giữ nguyên. |
| DTO đồng bộ DBML | `DTOs/Role/RoleRequests.cs`: description tối đa 255 thay vì 200. |
| Runner chạy đúng API vừa build | `tests/SportHub.ModuleTests/Program.cs`: lấy API cạnh runner thay vì hardcode bin/Debug, kiểm tra MVID, ghi đường dẫn assembly; chạy/capture live frontend-service check khi được bật. |
| Tests nguồn mới | `ModelContractChecks.cs`, `ModuleSuite.cs`: thêm 2 ca mapping và preflight; `frontend/.../tests/auth-api.e2e.mjs`: live service/API lifecycle. |
| Lệnh Release không đổi version | `tests/Run-ReleaseValidation.ps1`, `NuGet.Release.config`: obj/output mới riêng từng run, workspace APPDATA/config/package cache, assert assets Swagger 10.3.0, build Release rồi chạy đúng runner mới và frontend tests/build. `Run-ModuleTests.ps1` chuyển tiếp sang workflow này; `-Offline` bị từ chối. |
| Preflight đầy đủ hơn | `preflight-role-name.sql`: thêm blank/trim/whitespace, kể cả tab; `preflight-auth-string-lengths.sql`: tìm dữ liệu vượt giới hạn trước migration mới. Không xuất nội dung PasswordHash, chỉ ID và độ dài. |
| Contract rollout Support | JSON ma trận `.proposed`, SQL dry-run đọc và SQL apply `.proposed` có approval guard; chưa chạy apply. Không sửa controller/service/constants của thành viên Support. |

Các sửa bảo mật và frontend từ những đợt trước được giữ lại, không viết lại module. Hai lỗi R04/R05 đã được giữ nguyên và chạy lại test. Không dùng lại các báo cáo cũ như bằng chứng Release mới.

## 4. Fluent API và relationships

Hợp đồng API cần reviewer lưu ý (giữ các response DTO cũ trừ endpoint được sửa ở vòng đầu):

| Contract | Hành vi hiện tại |
| --- | --- |
| Register/Login | Register 201 `{id,username,email,role}`, duplicate 409; login 200 với accessToken/userId/username/email/avatarUrl/roles/permissions; sai credentials/inactive/banned 401. |
| Password | `PUT /api/users/me/password`: password mới 8–100, bắt buộc confirmPassword hoặc confirmNewPassword khớp; alias đồng thời phải cùng đúng. Sau 200 token cũ 401 và frontend yêu cầu login lại. |
| Admin avatar | `PUT /api/admin/users/{id}/avatar`, policy UPDATE_USER, multipart field `file`, trả AdminUserResponse; sửa việc UI trước đó gửi nhầm self avatar. Không thêm API mới trong đợt cuối. |
| Admin user fields | Roles/status trong body phải qua quyền UPDATE_USER_ROLES/UPDATE_USER_STATUS tương ứng; delete referenced user/Sport 409. Username/email chỉ thiết lập khi create theo API hiện hành. |
| Sport | Create nhận status (default ACTIVE), duration bỏ qua vẫn 60. Update null/bỏ status giữ giá trị hiện có; duration ≤0 trả 400 thay vì tự đổi 60; duration bỏ qua vẫn theo default contract 60. |
| Pagination | Page 1-based, size 1–100; response items/totalItems/totalPages/page/size giữ nguyên. |
| Upload | Chỉ JPG/JPEG/PNG/WEBP ≤5MB, body limit 6MB; invalid file 400, body quá giới hạn 413. URL mới có owner ID trong folder; legacy/external image không tự xóa khi không chứng minh ownership. |
| JWT/deploy | Token trước thay đổi thiếu credential_version phải login lại. Ngoài Development cần key riêng ≥32 byte, cùng key trên các instance; CORS cần origins thật. |

Contract nội bộ hiện tại: IUserRepository thêm DeleteIfUnreferencedAsync; IImageStorageService.DeleteAsync nhận folder ownership; RoleSeeder trả newRoleIds và PermissionSeeder nhận chúng. Caller hiện có đã đồng bộ; implementation/mock/caller từ nhánh khác cần review khi tích hợp.

| Entity | PK / unique | Scalar bounds / nullability | FK / delete behavior |
| --- | --- | --- | --- |
| User | Id int auto; unique Username, Email | Username 100, Email 150, PasswordHash 255 required; Status int hiện hữu; CreatedAt required | UserRoles collection; Profile optional ở phía user; reference Rank/Support giữ nguyên. |
| UserProfile | Id int auto; UserId unique | FullName 150, Phone/Gender 20, AvatarUrl 500, Address 255, City 100 optional; DateOfBirth nullable | Required UserId → User; one-to-one; cascade dependent profile. |
| Role | Id int auto; Name unique | Name 50 required, Description 255 optional; CreatedAt required hiện hữu | UserRoles/RolePermissions collections. |
| Permission | Id int auto; Name unique | Name 100 required, Description 255 optional, CreatedAt required | RolePermissions collection. |
| UserRole | Id int auto; unique (UserId,RoleId) | Cả FK required; CreatedAt required hiện hữu | User/Role one-to-many; cascade junctions. |
| RolePermission | Id int auto; unique (RoleId,PermissionId) | Cả FK required; CreatedAt required | Role/Permission one-to-many; cascade junctions. |
| Sport | Id int auto; Name unique | Name 100/Status 30 required; IconUrl 500 optional; duration int non-null, service >0 | Rank references Restrict; giữ contract với module khác. |

Đã kiểm tra metadata từ source mới, schema MySQL tạo mới, unique index thật của Roles và migration history. Mô hình/snapshot không còn pending changes sau migration.

**Khác DBML được giữ có chủ đích để tương thích:** physical table/column PascalCase hiện hữu, UserStatus int thay vì varchar, DateOfBirth datetime(6) thay vì date, Sport.Description longtext thay vì text; một số timestamps/duration non-null mạnh hơn DBML. Đổi tên toàn schema, chuyển status và cắt phần time/description cũ cần quyết định schema chung và migration dữ liệu riêng; đợt này không tự thực hiện. VARCHAR có length và required/optional của strings hiện đã khớp phạm vi chốt. DeleteBehavior DBML không ghi rõ được giữ theo model/migrations hiện hữu; không tự đổi FK của Rank/Support.

## 5. Build/test thực tế ngày chốt

| Kiểm tra | Kết quả thực chạy |
| --- | --- |
| Quyền NuGet.Config cá nhân | `Get-Acl` bị AccessDenied; không đủ quyền kết luận ACL máy bị cấu hình sai. Không sửa cấu hình hệ thống. |
| NuGet metadata chính thức | Web tool đọc flat-container index, có **10.3.0**; không gán nhầm thành version không tồn tại. [Official version index](https://api.nuget.org/v3-flatcontainer/swashbuckle.aspnetcore/index.json). |
| Kết nối từ workspace | curl cổng 443 failed; Node fetch `EACCES`; restore ghi **NU1301: socket forbidden by access permissions (api.nuget.org:443)**. |
| Official restore | Script dùng `tests/NuGet.Release.config`, APPDATA/obj/packages trong workspace: **BLOCKED_BY_ENVIRONMENT**, exit 1. Không đọc config cá nhân và không hạ version. |
| Official Release build/tests | **Chưa chạy qua restore thành công, không Pass.** Script dừng trước build/test; không chạy DLL cũ. Official vulnerability audit cũng chưa được xác nhận. |
| Fresh-source diagnostic build | **Pass, 0 warnings/errors.** Compile toàn bộ source module/migrations/controllers/services cùng runner hiện tại; bản tạm chỉ bỏ registration/UseSwagger/UI trong bootstrap vì chưa có package 10.3.0. Không thay project ứng dụng và không dùng Swashbuckle 10.2.3 thay thế. **Không phải Official Release Pass.** |
| HTTP integration runner nguồn mới | **101 Pass, 0 Fail, 0 Skipped:** 100 ca C# + 1 ca Node live frontend-service/API gồm 6 đoạn kiểm tra. API nằm trong output Release riêng của bản chẩn đoán, MVID `984aed48-04f9-411b-b26b-f60093cb5661`; không dùng API bin/Debug cũ. |
| Frontend unit/component/SSR | **20 Pass, 0 Fail, 0 Skipped**, `npm test`. |
| Frontend build | **Pass**, `npm run build`; warning bundle >500KB. Node tests còn warning package thiếu type module. |
| Current-source schema/seeder checks | **7 Pass, 0 Fail, 0 Skipped**, MySQL riêng; compile AppDbContext/entities/migrations/seeders hiện tại không có Swagger. Build schema probe có 3 NU1603 do cache resolve Microsoft.Extensions 10.0.13 thay minimum 10.0.11; không gọi đây là official application build. |
| Diff | `git diff --check` không lỗi whitespace; chỉ có warning LF/CRLF theo cấu hình Git sẵn. |

Không chạy lại DLL cache cũ để tuyên bố code mới Pass. Không dùng `OfflineValidation.targets` để công bố Release. Console runner là test executable có assertion/nonzero exit, không phải VSTest adapter; không tính `dotnet test` không discover tests là thành công kiểm thử. Browser E2E, Azure thật, production config và dữ liệu nhóm chưa được chứng nhận.

Nguồn và lệnh diagnostics/logs được giữ trong gói bàn giao cuối; diagnostic host chỉ nhằm chứng minh chức năng hiện hành, không được deploy thay API chính thức.

## 6. R01–R05

| ID | Trạng thái cuối | Việc còn cần |
| --- | --- | --- |
| R01 | **BLOCKED_BY_ENVIRONMENT** | Chạy script official trên Windows có mạng; restore/build đúng 10.3.0 và test DLL Release vừa tạo. Không đổi csproj để vượt blocker. |
| R02 | **AWAITING_DATABASE_COPY** | Fresh DB và fixture upgrade/preflight pass; chưa có bản sao DB nhóm được phép dùng để chứng minh deployment. |
| R03 | **AWAITING_TEAM_APPROVAL** | Ma trận/dry-run/apply proposal đã có; chưa grant quyền mới cho role cũ, chưa sửa nghiệp vụ Support. |
| R04 | **Đã sửa, xác minh nguồn mới** | API password change → logout xóa token trước thông báo → login mới; JWT cũ 401. Live services và component tests pass. |
| R05 | **Đã sửa, xác minh nguồn mới** | Missing/malformed/expired/future token không render ProtectedRoute; redirect login giữ destination; valid token vẫn hoạt động. |

## 7. Migration và backup/recovery

Trên MySQL riêng đã chạy nguyên preflight SQL, tạo mới tất cả migrations từ source và rehearsal fixture schema cũ hợp lệ. Fixture lỗi có duplicate theo collation case-insensitive, tên 60 ký tự, space/tab đầu-cuối được phát hiện; preflight mới bắt 10 field vượt giới hạn ở bảng cũ và không sửa dữ liệu. Cấu trúc Role.Name thật sau migrate là varchar(50), IX_Roles_Name unique, history ghi đủ migrations.

Trước nâng cấp DB nhóm, owner cần:

1. Ghi server/version/SQL mode, migration history, schema/collation/index thực tế, counts dữ liệu và grants; xác nhận đúng database.
2. Backup nhất quán và **restore thử** vào database riêng. Chưa restore thử thì chưa đủ điều kiện triển khai.
3. Trên bản sao chạy [role preflight](../../tests/preflight-role-name.sql) và [string-length preflight](../../tests/preflight-auth-string-lengths.sql). Mọi result set phải rỗng. Nếu có bất thường, dừng và thống nhất sửa dữ liệu; không tự truncate/merge/xóa role hoặc association.
4. Bật strict SQL mode, chỉ một migration runner và dừng role writes trong cửa sổ nâng cấp. Rehearsal cả EnforceUniqueRoleName và AlignAuthStringLengths; đo lock time, so schema/history/counts/grants, smoke login/profile/admin/Sport.
5. Chỉ apply shared DB sau xác nhận backup/rehearsal/dữ liệu. Task này chưa làm và không tự thực hiện bước đó.
6. Khi lỗi, kiểm tra schema/history trước retry: MySQL DDL có implicit commit, ALTER có thể đã commit còn index/history chưa xong. Down không khôi phục giá trị bị cắt; dùng backup đã thử hoặc phương án recovery được owner duyệt. Không tự chèn history để bỏ qua lỗi.

Không thay đổi migration cũ. Fixture mới do tests tạo được cleanup; service MySQL80 và dữ liệu hiện hữu không bị dừng/sửa.

## 8. Contract tích hợp Support và Git

Source hiện tại vẫn có VIEW_SUPPORT/MANAGE_SUPPORT và Support endpoints kiểm tra role. Cached branch Support `2789450` chuyển sang 8 granular permission; current catalog chưa chứa các tên mới. Default grants chỉ cấp cho role mới nên role cũ không tự nhận chúng — đây là chủ ý bảo toàn thay đổi admin, không tự mở rộng quyền.

- [Ma trận đề xuất](../../tests/support-permission-matrix.proposed.json): USER/OWNER chỉ customer create/view-own/view/send; STAFF queue/assigned/assign/update/view/send; ADMIN đủ nhóm quyền đề xuất. Đây là **đề xuất, chưa được duyệt**; custom roles không tự nhận default.
- [Dry-run](../../tests/support-permissions-dry-run.sql) chỉ đọc, bind JSON matrix; test fixture báo 22 pairs thiếu trong current catalog, số grants không đổi.
- [Apply proposal](../../tests/support-permissions-apply.proposed.sql) chưa được thực thi. Guard yêu cầu approval flag rõ ràng, catalog/role đủ; chỉ thêm pair còn thiếu trong transaction. Owner phải review/dry-run/backup, export các pair thực sự thêm và test chạy lặp trước dùng; recovery chỉ được gỡ grants do rollout tạo, không xóa thay đổi admin sau đó.
- Giữ tên `UPDATE_CONVESATION_STATUS` theo cached contract trong đề xuất; nếu sửa chính tả phải chốt tất cả constants/policy/frontend/data. Cached USER defaults còn thiếu CREATE_CONVERSATION trong khi endpoint cần quyền đó; owner Support quyết định trước rollout.

`git fetch origin develop feat/auth-user-sport` vẫn bị chặn ghi `.git/FETCH_HEAD`; không merge để thử và không xác nhận remote mới nhất. Local feature/develop cùng HEAD; cached Rank/Support/Venue/Booking có shared files cần hợp nhất DI, AppDbContext/snapshot/Permissions/seed/caller signatures, không ghi đè file nguyên khối. `IUserService`/`ISportService` contracts giữ nguyên; `IUserRepository`/image storage/seeder signatures đã được đồng bộ với caller hiện tại. Module khác thêm FK phải review delete safety; không thêm quan hệ Team trong task.

## 9. Các quyết định/giới hạn còn lại

Ngoài R01/R02/R03, giữ NEEDS_DECISION cho đồng bộ tên/kiểu toàn schema, last-admin protection, public inactive Sport, username/email namespace, quyền UI của custom roles. Không phát hiện P1 mới từ icon picker: UI đã có canUpdateSport guard. Quyền DB áp dụng ngay ở API nhưng UI JWT snapshot có thể cần login lại để refresh menu. Không coi menu/localStorage là authorization.

Azure thật, full image decoder/AV, garbage collection khi thay ảnh đồng thời và tải nhiều instance chưa được kiểm thử deployment. Upload hiện kiểm tra size/signature/format, không chứng nhận mọi file đã decode được. Giữ các giới hạn này công khai; không thêm package hoặc phát triển module ngoài phạm vi để che blocker.

## 10. Các bước người dùng cần chạy

Trên Windows có SDK .NET 10, Node/npm và MySQL 8 executables, có kết nối NuGet:

```powershell
# Từ root repo, chuẩn bị dependencies frontend theo lockfile nếu máy chưa có.
Push-Location frontend/sporthub-user
npm ci
Pop-Location

powershell -NoProfile -ExecutionPolicy Bypass -File tests/Run-ReleaseValidation.ps1 -StartIsolatedMySql
# MySQL cài ở vị trí khác: thêm -MySqlHome 'D:\Tools\MySQL'
```

Script dùng workspace NuGet config/APPDATA, obj/output mới, không sửa hệ thống. Chỉ khi resolve đúng Swagger 10.3.0, build Release, 101 ca runner/live frontend-API và frontend tests/build đều thành công mới in RELEASE_VALIDATION_PASS. Nó không dùng database nhóm; MySQL/data/test DB riêng được cleanup theo ownership. Logs/hashes giữ trong `.local-database/release-<GUID>`. Không dùng `-Offline`; wrapper cũ hiện từ chối override đó. Sau đó owner thực hiện R02/R03 theo quy trình phê duyệt riêng.

## 11. Commit allowlist và PR đề xuất

Danh sách đường dẫn chính xác: [auth-user-sport-commit-files.txt](auth-user-sport-commit-files.txt). Đây là allowlist để người dùng review/stage sau này, không phải lệnh commit đã chạy. Loại ba thay đổi có trước: `docs/NET phân công.docx`, deleted `docs/requirements/project-requirements.md`, untracked `docs/requirements/luồng hoạt  động.docx`. Các báo cáo lịch sử và offline-override files được giữ trên máy, không đưa vào allowlist chốt; source/required tests/scripts và báo cáo cuối có trong list.

Commit message đề xuất:

```text
fix(auth): finalize user permissions, session revocation and sport validation
```

PR title: **Finalize Auth/User/Role/Permission/Sport security and integration contracts**

PR description:

> Enforce current database account/permissions for JWT requests and dedicated permissions for admin role/status fields. Validate registration/password/profile/Sport inputs, replace role grants atomically, preserve intentional admin grant removals, and protect referenced users/Sports from destructive deletes. Repair avatar targeting and logout/ProtectedRoute behavior after password revocation.
>
> Add bounded mappings for the seven scoped entities and additive migrations for unique Role.Name and string limits. Existing migration history and Rank/Support relationships are preserved. Preflight and owner-approved backup/rehearsal are required before shared-database upgrades. Provide read-only Support grant planning and a guarded, unexecuted rollout proposal.
>
> Validation: fresh-source diagnostic API 101 cases passed, frontend 20 tests/build passed, schema/seeder 7 checks passed. Diagnostic bootstrap omits Swagger; it is not official Release validation. Official 10.3.0 restore remains BLOCKED_BY_ENVIRONMENT (NuGet socket denied). AWAITING_DATABASE_COPY and AWAITING_TEAM_APPROVAL remain deployment gates. Run Run-ReleaseValidation.ps1 before marking ready-to-merge. No Team/TeamMembers or other feature module was implemented.

Kết luận: phần chức năng Auth/User/Role/Permission/Sport đã chốt bằng kiểm thử source mới; phần build chính thức và deployment còn phụ thuộc môi trường/owner, không được đánh dấu hoàn thành thay.
