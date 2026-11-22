# SportHub — Legacy ADMIN Credential Remediation

20/11/2026 · `feat/rank-seasons` · offline source/history review.

**SOURCE REMEDIATED; PUSH BLOCKED — OWNER REUSE/ROTATION REVIEW REQUIRED.** Hardcoded privileged login và ADMIN mutations đã bị gỡ khỏi working-tree `test_api.ps1`. Entry script hiện fail closed trước mọi request. Không biết credential lịch sử từng được dùng cho tài khoản thật hoặc còn hiệu lực; không tuyên bố PUSH_READY.

**Reconcile legacy Seeder ngày 20/11/2026: MATCH.** Credential ADMIN trong lịch sử script khớp demo account trong `DevelopmentSeeder` cũ, không còn là trường hợp chưa biết nguồn provisioning. Password dùng chung cho bốn demo roles cũng MATCH. Trạng thái database/account hiện tại và reuse bên ngoài vẫn **INCONCLUSIVE**; source demo intent không tự đóng rotation review.

## Đối chiếu legacy Seeder — không đưa identity/password/hash ra báo cáo

| Nội dung so sánh | Kết quả | Bằng chứng |
|---|---|---|
| ADMIN identity + password trong script với legacy DevelopmentSeeder | **MATCH** | Cùng cặp literal trong hai source versions, so sánh nội bộ không xuất values |
| Password script với defaults của demo USER / OWNER / ADMIN trong Seeder ban đầu | **MATCH** | `23bedf303a38100dbde2c2cc532719a2d8d7e8df`: ba account calls |
| Password script với defaults của cả bốn demo USER / OWNER / STAFF / ADMIN | **MATCH** | `24f538d279166062f299d0b9650d12751c5f9e6f`: bốn account calls; STAFF được bổ sung |
| Non-ADMIN demo identity + password với ADMIN script pair | **NOT_MATCH** | Identity khác; chỉ password default dùng chung. Không được hiểu thành password của các role khác không khớp |
| Source legacy hash-before-save | **MATCH** | `SeedUserAsync` gọi `IPasswordHasher<User>.HashPassword(user,password)` trước SaveChanges cho user mới |
| Legacy account bootstrap trong DevelopmentSeeder working tree hiện tại | **NOT_MATCH** | Đã thay bằng opt-in demo USER builder đọc password callback/config; không còn seed ADMIN/OWNER/STAFF cố định |
| Current database passwords, trạng thái account, default-password reuse ngoài demo | **INCONCLUSIVE** | Không đọc hash/secret store, kết nối DB hoặc thử login |

`git blame --line-porcelain -L 58,59 HEAD -- test_api.ps1` gán cả hai dòng ADMIN login cho `24f538d279166062f299d0b9650d12751c5f9e6f`. `merge-base --is-ancestor` với `develop`: **MATCH**. Commit thêm script đồng thời sửa legacy Seeder thêm account thứ tư. Program tại hai commits legacy có gọi DevelopmentSeeder trong Development. Đây là bằng chứng source demo bootstrap và script được thiết kế đi cùng; không chứng minh một lần seed/login nào đã thực sự chạy trên database cụ thể.

Đã review cả bảy files Data/Seed hiện có; history DevelopmentSeeder có hai commits nêu trên, DataSeeder có sáu versions reachable gồm rename từ `Data/DataSeeder.cs` ở `8d6fe6c05b3b096357eeca5c64fe55cf103d6f3f` và bản đầu `166b1b656f48ca512ef86dc673711edf7098c3ae`. Các versions DataSeeder đó không tạo User/hash password, chỉ dữ liệu nghiệp vụ. Historical SportSeeder không tạo account; RoleSeeder/PermissionSeeder tạo role/catalog/mappings, không tạo User. Không sửa Seeder đang hoạt động.

Helper legacy chỉ hash/set password khi identity chưa tồn tại; existing identity được giữ password và có thể bổ sung roles. Vì vậy ngay cả source MATCH cũng không đủ suy ra hash của một account tồn tại hoặc account trùng tên hiện tại. Salted hash trong DB không phải bằng chứng default password an toàn khi input đã công khai trong Git; không so sánh trực tiếp hash với plaintext.

Owner xác nhận script được đồng đội push rồi merge. Local cached origin refs bên dưới phù hợp với thông tin đó; không truy cập remote để xác minh trạng thái hiện thời.

## Lịch sử exposure, không tiết lộ values

Path: `test_api.ps1`, ADMIN login ban đầu ở dòng 58–59. So sánh credential pairs trong memory, chỉ xuất commit IDs, refs và booleans; không username/password/token hoặc hash của credential. Không đọc `.env`/User Secrets.

- Commit đưa file và pair này vào lịch sử: **`24f538d279166062f299d0b9650d12751c5f9e6f`**.
- Commit sửa file sau đó nhưng vẫn giữ pair: **`6926049f56d201fc8c077fe7a570112573fabcd1`**.
- `git log --all --follow --name-status` ghi nhận hai commits trên (A rồi M), không có rename trong lịch sử reachable được kiểm tra. “Đầu tiên” ở đây là trong history/refs local đang có; không suy ra toàn bộ objects/ref đã từng tồn tại ở nơi khác.

Các local branch refs chứa commit exposure; committed tip của mỗi ref còn pair đó tại thời điểm kiểm tra (working tree hiện đã sửa, chưa commit):

```text
refs/heads/develop
refs/heads/feat/auth-user-sport
refs/heads/feat/rank-seasons
refs/heads/feat/team-management
```

Các **remote-tracking refs được cache local** cũng reachable tới commit và committed tip chứa pair:

```text
refs/remotes/origin/develop
refs/remotes/origin/feat/auth-user-sport
refs/remotes/origin/feat/booking-payment-review
refs/remotes/origin/feat/customer-support-chat
refs/remotes/origin/feat/huy_tournament-rounds-matches
refs/remotes/origin/feat/rank-management
refs/remotes/origin/feat/rank-seasons
refs/remotes/origin/feat/team-management
refs/remotes/origin/feat/venue-court-schedule
```

Đây là evidence từ local remote-tracking refs, mạnh hơn chỉ thấy commit trên branch local. **Không fetch hoặc truy vấn GitHub**, nên live remote state, visibility/public access và việc người khác đã lấy credential là NOT_VERIFIED. Không nói “chưa từng lên remote”; sửa working tree không loại exposure lịch sử. Không sửa history, refs hoặc force-push.

## Logic cũ và cách xử lý

ADMIN flow cũ: POST `/api/auth/login`, lấy bearer token, GET users/roles; PUT user status và roles; POST/PUT/DELETE admin sports. Script không tự tạo/hash ADMIN; reconcile đã chứng minh credential MATCH legacy demo Seeder. Tuy nhiên không có ownership attestation cho database phía sau API. **Demo test intent** khác **an toàn mutation trên target thực tế**: localhost URL không chứng minh database được duyệt.

Đã loại ADMIN request body, login call, token/header variables, phụ thuộc ADMIN reads và các mutations:

| Method | Route template đã gỡ |
|---|---|
| POST | `/api/auth/login` (ADMIN branch) |
| GET | `/api/admin/users` |
| PUT | `/api/admin/users/{fixtureId}/status` |
| PUT | `/api/admin/users/{fixtureId}/roles` |
| GET | `/api/admin/roles` |
| POST | `/api/admin/sports` |
| PUT | `/api/admin/sports/{fixtureId}` |
| DELETE | `/api/admin/sports/{fixtureId}` |

Các USER register/login/profile/password-change scenarios được giữ dưới guard. Reconcile lần này thay **sáu literal password request fields** bằng hai biến password tổng hợp từ GUID theo run; login sau đổi password dùng biến mới. Code sinh password cũng nằm sau unconditional throw, không được thực thi trong audit. Không thay credential của account nào; không sửa fixture C#/frontend hoặc logic authentication/Seeder.

Trước reconcile, USER reference scenarios còn dùng literal default. Source hiện tại không còn fixed password request fields hoặc privileged identity literal trong operational runner (**NOT_MATCH**); cả hai generated password references và login dùng password mới đều **MATCH** với cấu trúc mong muốn. Không tuyên bố purge values khỏi các historical commits hoặc mọi synthetic fixture khác. Rotation/revoke vẫn cần nếu default từng được dùng thật/reuse.

Vì không có API-to-database attestation đáng tin cậy, **toàn bộ legacy entrypoint bị quarantine**, không chỉ ADMIN block. Statement thực thi đầu tiên là unconditional throw `SPORTHUB_LEGACY_API_TEST_DISABLED`. Guard nằm ngoài try/catch cũ; không có runtime switch, credential fallback, environment opt-in hoặc localhost exception. Chạy bình thường hoặc dot-source đều dừng trước requests; audit không thử chạy hai cách đó, chỉ xác minh AST. Synthetic code dưới guard là reference, không phải executable test được cấp phép hiện tại.

Không còn đường thực thi mutation/API request qua entrypoint hiện tại. Không cung cấp cơ chế bật ADMIN tests ở script này. Nếu cần phục hồi, thiết kế/review riêng runner sở hữu database + actual effective target/fixture evidence, credential theo run hoặc secure runtime input và explicit authorization; **một flag/URL localhost/password env không đủ chứng minh database**. Không sửa backend hoặc thêm endpoint attestation trong nhiệm vụ này.

## Dependencies và automation

Search working tree bằng filename reference (bỏ `.git`, `.env`, ignored private/build/dependency directories) không thấy CI workflow, npm script, setup guide hoặc PowerShell automation nào gọi legacy runner. Trước remediation chỉ audit report tham chiếu nó; sau remediation thêm offline regression đọc source file, không invoke/dot-source. Không thay package.json, CI hoặc auth business services.

Không thể chứng minh không có scheduled job/external automation ngoài repository. Những caller bên ngoài nếu có sẽ nhận lỗi fail-closed thay vì tiếp tục mutate; owner cần cập nhật chúng riêng. Không tự khởi chạy để tìm caller.

## Offline regression và kết quả

File mới: `scripts/tests/legacy-credential-safety.tests.ps1`, không dùng Pester/dependency mới. Chạy:

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File scripts/tests/legacy-credential-safety.tests.ps1
```

**Kết quả mới sau reconcile: PASS 18 offline checks; 13 operational scripts scanned; target runner NOT executed.** Trước reconcile là 14 checks; không dùng kết quả cũ thay lần chạy này.

- Parser kiểm tra syntax, guard là first unconditional Throw, không có parameter defaults/begin/process/dynamic preamble, using preload hoặc top-level trap chặn guard.
- Assert ADMIN login/token/header pipeline và `/api/admin/` không còn trong runner; synthetic USER scenarios còn nguyên các thành phần cần thiết.
- AST credential scanner kiểm tra literal assignments cho biến privileged và hashtable chứa fixed identity + secret hoặc privileged request + literal secret. Negative self-tests dùng dữ liệu synthetic chỉ parse, không execute; runtime env references không bị coi là literal credential.
- Regression mới kiểm tra mọi password/oldPassword/newPassword/confirmNewPassword request field của legacy runner không nhận fixed literal; có synthetic positive/negative parser tests cho rule này.
- Scan operational `.ps1` lấy từ Git filenames; bỏ test fixtures và ignored local directories, không đọc secret stores. Khi có finding chỉ in **file, line, type**, không statement/values. Scope là common PowerShell AST patterns, không phải proof phát hiện mọi encoding/alias/dynamic dataflow có thể có.
- Source syntax/static validation và credential scan: PASS. `git diff --check`: PASS. Whitespace check riêng new test file/report: PASS.
- Không chạy `test_api.ps1`, API/browser/DB tests, migration, Seeder hoặc login thật. Không rerun backend/frontend full suites vì không đổi backend/frontend; kết quả 434/214 trước đây không được ghi thành lần chạy mới.

## Rotation và blocker còn lại

1. Owner xác minh pair lịch sử có từng dùng cho account thật, sandbox persistent hoặc nơi khác không. Nếu có hoặc không thể loại trừ reuse: **rotate/revoke tại mọi nơi đã dùng** và xác minh quyền/phiên còn hiệu lực theo chính sách; không chỉ đổi literal trong source. Không gửi credential cũ/mới vào chat hoặc report.
2. Nguồn provisioning đã **MATCH** legacy demo Seeder. Owner vẫn cần xác nhận mọi instance demo còn tồn tại đã đổi default hoặc vô hiệu, và không có account thật reuse; lưu attestation không chứa secret để đánh giá đóng blocker. Chỉ xác nhận “đây là demo Seeder” không đủ chứng minh default không còn được dùng.
3. Đánh giá exposure Git/history với owner/repository administrators. Không tự rewrite history hoặc force-push; chưa có authorization xử lý lịch sử. Remote live state vẫn chưa kiểm chứng.

**Source-level blocker đã sửa. Owner reuse/rotation blocker vẫn OPEN.** Không tự cấp PUSH_READY hoặc quyền thao tác database/finalization từ kết quả static test.

Owner cần kiểm tra cả bốn identity demo legacy theo role **USER / OWNER / STAFF / ADMIN**, ưu tiên account có quyền quản trị, cùng mọi account/instance từng dùng lại default. Không in identity/password ở đây theo yêu cầu. Nếu vẫn dùng default: owner đổi credential hoặc vô hiệu account theo phạm vi đã duyệt. Không mặc định reset account hiện tại chỉ vì trùng tên với demo cũ: current demo USER opt-in dùng password config riêng, trạng thái/hash thực tế chưa kiểm chứng. Không đề xuất replay Seeder để rotate hay sửa roles.

## Files thay đổi và an toàn

- `test_api.ps1`: unconditional fail-closed guard; bỏ privileged credential/login/mutations, giữ synthetic reference scenarios.
- `scripts/tests/legacy-credential-safety.tests.ps1`: static safety regression mới.
- `docs/audits/final-git-pre-push-audit-report.md`: trạng thái mới và bổ sung candidate paths.
- Báo cáo này: history metadata, mitigation, test evidence và owner action.

Candidate inventory sau remediation: **215 = 68 modified + 147 untracked**; 0 staged/deleted. Không xóa `.env`, ZIP, fixtures hoặc dữ liệu. Không đổi credentials thật, authentication/authorization nghiệp vụ, Finalization/Scheduler, Season 1 hay Git history. Ignored audit metadata `.local-database/legacy-admin-remediation/history.json` chỉ chứa IDs/refs/booleans, không credential values.
