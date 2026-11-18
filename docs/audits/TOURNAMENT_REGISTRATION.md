# Tournament & Registration - Đạt

**Trạng thái 18/11/2026: Đã triển khai luồng cấu hình → đăng ký PENDING → duyệt/từ chối → dữ liệu APPROVED trên nhánh Đạt; build, unit test, API/JWT/MySQL thật PASS. UI đã nối API và build PASS, chưa được xác minh tương tác bằng browser vì công cụ không xác định được URL an toàn. Roster/rank và bracket/scheduling đầy đủ vẫn theo phân công Nghĩa/Huy. Chưa áp migration lên DB ứng dụng.**

## 1. Nhánh, phạm vi và bảo toàn

- Repo thực tế theo environment: `D:\Sporthub_.Net\SportHub`, không phải đường dẫn khác trong nội dung yêu cầu. Toàn bộ thao tác từ repo gốc.
- Nhánh local đã có ngay khi bắt đầu: `feat/dat-tournament-registration`; giữ nguyên, không tạo lại, không reset/rebase/merge. HEAD `317bc120eaa2069b6a108356a83ed4e0fa41f6ed`, trùng `origin/develop` sau fetch. Chưa có nhánh Đạt trên origin lúc rà soát.
- Đã chạy `git status --short`, `git branch -a`, `git stash list` và `git fetch origin`. Fetch cần quyền ghi FETCH_HEAD; lần có quyền thành công.
- Trước khi sửa chỉ có untracked: `docs/audits/`, hai Word yêu cầu và `sporthub-api/`. Giữ nguyên tất cả; không sửa Word/audit Booking/appsettings/lockfile. Thư mục `sporthub-api/` chứa hai repository Java, không phải backend .NET đang build.
- Stash giữ nguyên: `stash@{0}: On feat/booking-payment-review: local lockfile before develop merge`.
- Không có AGENTS.md tại repo, các thư mục cha được kiểm tra và cây source liên quan. Không git add/commit/push, không merge Booking hoặc nhánh Huy.
- Đọc nhánh `origin/feat/huy_tournament-rounds-matches` tại `082e5bd12b8db38f772fd1bf6e4688c096c66e0a`: tree giống HEAD tại thời điểm rà soát (`ac053de1bf3cf4aef562fce823bc0c6541f6c60d`). Không cần nhập nhánh này để làm đăng ký.

## 2. Nguồn và phần có từ trước

- Đọc mục 6–7 của `docs/requirements/phân công lại NET.docx`: Đạt sở hữu `tournaments`, `tournament_teams`, UC09 đăng ký, Q08 và TC18 phần đăng ký; Hoàng sở hữu Team; Huy sở hữu rounds/matches/lịch; Nghĩa sở hữu roster/rank/result/history.
- Đọc mục 3.2 của `docs/requirements/luồng hoạt động.docx`: cấu hình giải/môn/địa điểm/thời gian/maxTeams, đội trưởng gửi PENDING, BTC duyệt APPROVED rồi Huy ghép vòng/trận.
- Đọc `docs/database/sporthub.dbml` và các nhận định Tournament tại `docs/audits/TIEN_DO_DAT_SAU_MERGE.md` (phần schema Team và Tournament). Audit cũ mô tả đúng giới hạn tại thời điểm đó; không sửa lịch sử audit Booking.
- Đã có EF Team/TeamMember/TeamInvitation, owner_user_id logic tương ứng `Teams.OwnerUserId` / `TeamMembers.TeamRole` trong schema vật lý của Hoàng, quyền VIEW_TOURNAMENTS / REGISTER_TOURNAMENT / MANAGE_TOURNAMENTS, current-account JWT validation và policy hiện tại.
- Đã có GET Tournament, raw SQL bracket/schedule/result và giao diện Tournament/Bracket. Chưa có entity/migration hai bảng của Đạt, create/update/register/review thực sự; trang public chọn đội mock và admin fallback mock khi API rỗng/lỗi. GET cũ còn tự tạo dữ liệu demo/đội/APPROVED trong DB.
- Test Tournament cũ chỉ kiểm tra constructor controller, không chứng minh registration. Không dùng test đó thay cho UC09/TC18.
- Booking không phải blocker của cấu hình/đăng ký/xét duyệt. Xếp sân và conflict Booking–Match của Huy không được gộp vào phần hoàn thành ở đây.

## 3. Phần vừa hoàn thiện

### Backend và schema

- Entity/configuration `Tournament` và `TournamentTeam` ánh xạ đúng hai bảng chung `tournaments` / `tournament_teams`, không tạo bảng/route registration thứ hai. FK Team dùng bảng vật lý `Teams` của Hoàng, không tự tạo bảng `teams`/đội/thành viên khác.
- Migration `backend/SportHub.API/SportHub.API/Migrations/20261118122419_AddTournamentRegistration.cs` chỉ tạo hai bảng và index/FK của chúng. Unique `(tournament_id, team_id)` bảo vệ trùng cả ở DB. Down chỉ xóa hai bảng mới.
- Snapshot cũ thiếu quan hệ Team và chưa đồng bộ metadata các migration Auth/Role đã có. Đã khôi phục metadata để scaffold, cập nhật snapshot theo model; loại các AlterColumn Auth/Role và index Roles đã được migration cũ xử lý khỏi migration mới. Không sửa lại migration Team/Auth cũ, không chạy lại ALTER của module khác. Test snapshot và chuỗi migration đã qua.
- Giữ nguyên URI GET `/api/tournaments` và `/api/tournaments/{id}`, chuyển sang service đọc EF, không seed demo trong GET. API rỗng trả rỗng, API lỗi không được thay bằng mock.
- `TournamentRegistrationService` kiểm tra permission claim thật (hoặc ADMIN) ngoài policy hiện tại; create cần MANAGE_TOURNAMENTS. Update/review cần quyền đó và đúng `created_by`, trừ ADMIN. OWNER không được tự ý quản lý giải khác nhờ policy bypass sẵn có.
- Cấu hình tên/mô tả, môn active, địa điểm active nếu chọn, ngày giải/đăng ký, maxTeams, phí decimal(12,2), thời lượng trận. Ngày là ngày lịch Việt Nam UTC+7, hạn đăng ký gồm trọn ngày cuối; cửa sổ chưa cấu hình không được đăng ký. Ngày sai thứ tự/fee âm hoặc quá 2 số lẻ bị từ chối. Validation decimal độc lập locale vi-VN/en-US.
- Cấu hình `entry_fee` KHÔNG tạo payment, không xác nhận đã thu, không nối cổng thanh toán. Không coi APPROVED là chứng từ thu tiền.
- Captain là chủ đội `OwnerUserId` hoặc thành viên ACTIVE có `TeamRole=CAPTAIN`; cần REGISTER_TOURNAMENT, đội ACTIVE, đúng môn, đúng thời hạn và giải UPCOMING chưa có bracket. Hồ sơ mới luôn PENDING. Trùng kể cả hồ sơ REJECTED bị 409; chưa thêm resubmit/cancel ngoài yêu cầu.
- Pending có thể vượt số chỗ để BTC lựa chọn; số chỗ dùng số APPROVED, không dùng tổng hồ sơ. Khi đã đầy APPROVED, chặn hồ sơ mới và duyệt tiếp. Không cho giảm maxTeams dưới số APPROVED, không đổi môn sau khi có hồ sơ.
- Register/review/update/generate bracket qua HTTP dùng cùng khóa row giải: transaction READ COMMITTED + `SELECT * FROM tournaments WHERE id = @id FOR UPDATE`. Count APPROVED và chuyển trạng thái nằm trong transaction giữ khóa; hai reviewer ở hai DbContext/HTTP request không thể cùng lấy chỗ cuối. Unique key là lớp bảo vệ trùng bổ sung, không dùng lock in-memory thay cho DB lock.
- User đăng nhập chỉ xem hồ sơ của đội mình sở hữu/thành viên active; manager đúng giải xem toàn bộ. Anonymous không đọc hồ sơ PENDING/REJECTED. Public chỉ xem config và danh sách APPROVED. Backend không tin flag canManage ở UI.

### Giao diện

- `frontend/sporthub-user/src/components/tournaments/TournamentWorkspace.jsx` dùng lại Card/Button/Field/RemoteState và ngôn ngữ thiết kế hiện có. Có list/search, chi tiết, form create/update, chọn đội captain đúng môn, gửi đăng ký, xem trạng thái, duyệt/từ chối, danh sách đã duyệt.
- Nối trang `/tournaments`, `/tournaments/:id`, `/admin/tournaments` và phần đăng ký tại `/admin/tournaments/:id` với API thật qua `services/tournamentService.js`. Guest được nhắc đăng nhập; action manager/captain bật theo quyền và dữ liệu server. Có trạng thái loading/empty/error/retry/busy, không alert giả thành công.
- Giữ phần bracket/scheduling/result của Huy; bỏ fallback mock ở trang Tournament thực, số đội/fee/số trận không tự bịa 8 đội, 500.000đ hay 7 trận. Nút generate bị khóa khi không đúng quyền, đã có bracket hoặc không đủ đúng 8 APPROVED theo implementation Huy hiện tại.
- Build UI PASS; chưa được kiểm tra click/visual/responsive thực tế. Không có screenshot chứng minh UI PASS.

## 4. Hợp đồng bàn giao Huy

| Mục đích | Nguồn hiện tại |
| --- | --- |
| Lấy tournamentId | GET `/api/tournaments`, trường `id` |
| Config giải | GET `/api/tournaments/{id}`: sportId, venueId, startDate/endDate, registrationStart/end, maxTeams, entryFee, bracketType, matchDurationMinutes, breakDurationMinutes, autoGenerateBracket, isRanked, min/maxRatingPoints, rankEligibilityRule |
| Danh sách đầu vào đã duyệt | GET `/api/tournaments/{id}/approved-teams` hoặc `TournamentRegistrationService.ApprovedTeamsAsync(id)`; chỉ APPROVED, sắp seedNumber rồi id |
| Định danh | `teamId` = `Teams.Id`; `id` trong response APPROVED = `tournament_teams.id`. Hai ID không thể đổi chỗ |
| FK ghép trận theo DBML/source Huy | `matches.tournament_team1_id/tournament_team2_id` nhận id hồ sơ, không nhận teamId trực tiếp |
| Khóa ghi | Gọi `BeginWriteAsync(tournamentId)` trước đọc danh sách/ghi vòng-trận trong cùng transaction/context; kiểm tra quyền giải rồi `HasBracketAsync` |

Response hồ sơ gồm `id, tournamentId, teamId, teamName, registrationStatus, seedNumber, registeredAt`. GET chi tiết có approvedTeamsCount và canManage/registrationLocked. Không cần API thứ hai cho bảng tournament_teams.

Điều chỉnh tối thiểu tại adapter Huy: `TournamentBracketStore` chỉ SELECT hồ sơ APPROVED; join `Teams` đúng schema Hoàng. `TournamentBracketController` dùng khóa giải + quyền quản lý theo giải, bỏ fallback userId=1, không regenerate khi đã có rounds/matches, yêu cầu đúng 8 APPROVED cho SINGLE_ELIMINATION hiện có. GET bracket trả [] nếu giải tồn tại nhưng chưa có rounds/matches, thay vì đòi schema Huy để mới đăng ký được.

**Quy tắc khóa:** source cũ chưa có quy tắc reset/unlock an toàn (còn DELETE rồi generate lại). Bản này chọn chặn thay đổi cấu hình/nộp/duyệt khi bất kỳ row rounds hoặc matches của giải đã tồn tại; không tự xóa bracket để mở đăng ký lại. Test MySQL xác minh khóa khi có round. Đạt–Huy cần thống nhất quy trình reset/bracket draft, ai được mở khóa, điều kiện dữ liệu trận/roster có thể reset; hiện chưa có endpoint unlock. Không cần quyết định này để vận hành luồng đăng ký trước bracket.

Huy còn cần bàn giao migration rounds/matches và kiểm thử bracket 8 đội đầy đủ/scheduling trên schema tích hợp; migration Đạt không tạo bảng của Huy. Giải maxTeams khác 8 vẫn cấu hình/đăng ký/xét duyệt được, nhưng chưa có generator nhiều kích thước. Không nhận kết quả/rank/scheduling là phần vừa hoàn thành của Đạt.

## 5. Minh chứng UC09 / Q08 / TC18

### UC09 - phần đăng ký của Đạt

- Source: `backend/SportHub.API/SportHub.API/Controllers/TournamentsController.cs` và `Services/TournamentRegistrationService.cs`; Team/captain dùng entity Hoàng, không tái triển khai tạo đội/thành viên.
- API create/update, gửi PENDING, xem hồ sơ theo phạm vi, APPROVED/REJECTED và public APPROVED đã chạy thật với JWT + MySQL. UI đã nối các API này nhưng chỉ có bằng chứng build, không có bằng chứng tương tác browser.

### Q08 - truy vấn thật, không phải DBML/mock

Nguồn: `backend/SportHub.API/SportHub.API/Services/TournamentRegistrationService.cs:218` (`Registrations`) và `backend/SportHub.API/SportHub.API/Services/TournamentRegistrationService.cs:232` (`ApprovedTeamsAsync`). LINQ composable lọc `RegistrationStatus == "APPROVED"` tại database, join Teams lấy tên, order seed/id; không tải PENDING/REJECTED về rồi lọc client.

SQL dưới đây thực sự được EF phát khi HTTP test gọi endpoint APPROVED (trích `api.stdout.log` của run PASS, khoảng dòng 2213; parameter binding ẩn giá trị theo cấu hình log mặc định):

```sql
SELECT `t`.`id` AS `Id`, `t`.`tournament_id` AS `TournamentId`,
       `t`.`team_id` AS `TeamId`, `t0`.`Name` AS `TeamName`,
       `t`.`registration_status` AS `RegistrationStatus`,
       `t`.`seed_number` AS `SeedNumber`, `t`.`registered_at` AS `RegisteredAt`
FROM `tournament_teams` AS `t`
INNER JOIN `Teams` AS `t0` ON `t`.`team_id` = `t0`.`Id`
WHERE (`t`.`tournament_id` = @id) AND (`t`.`registration_status` = 'APPROVED')
ORDER BY `t`.`seed_number`, `t`.`id`;
```

Đã sửa lỗi provider không dịch được filter sau DTO positional constructor bằng projection object initializer; bằng chứng không chỉ EF InMemory mà cả MySQL và HTTP thật đều PASS.

### TC18 - tách đúng phạm vi

| Nhánh kiểm tra | Owner | Mức kiểm tra/kết quả |
| --- | --- | --- |
| Chủ đội/captain active nộp đúng môn trong hạn → PENDING | Đạt, dùng Team Hoàng | Unit + MySQL + HTTP PASS; captain member riêng có unit test |
| User khác/thành viên thường không được đại diện đội | Đạt | Unit + MySQL + HTTP PASS |
| Trùng tournament/team, kể cả hai request đồng thời | Đạt | Unit + MySQL race PASS; HTTP duplicate 409 PASS |
| Hết hạn/chưa mở, hạn gồm trọn ngày Việt Nam | Đạt | Unit PASS; expired MySQL + HTTP 409 PASS |
| Không đúng môn, thiếu permission hoặc quản lý sai giải | Đạt | Unit + MySQL + HTTP 400/403 PASS |
| Hai duyệt đồng thời chỉ còn 1 chỗ | Đạt | Hai DbContext MySQL và hai HTTP request: đúng một 200, một 409; tổng APPROVED=maxTeams |
| Duyệt/từ chối, không review lại; không lộ hồ sơ ngoài phạm vi | Đạt | Unit + MySQL + HTTP PASS |
| Bàn giao chỉ có APPROVED, giữ phân biệt teamId/id hồ sơ | Đạt | MySQL + HTTP PASS; có PENDING/REJECTED làm đối chứng |
| Có round thì chặn nộp/duyệt/sửa giải | Đạt–Huy | MySQL fixture test PASS; fixture round tối thiểu, không tuyên bố đã test bracket hoàn chỉnh |
| Chốt roster, snapshot rank, kiểm tra min/max/ALL_MEMBERS | Nghĩa | Chờ module Nghĩa; không được đánh TC18 rank PASS từ các test đăng ký này |

Các field isRanked/rank limits được lưu/đọc theo DBML để bàn giao, không có logic snapshot/eligibility giả. APPROVED hiện có nghĩa duyệt đăng ký, chưa phải xác nhận đủ điều kiện rank hay đã thu tiền. Cần Nghĩa nối kiểm tra roster/rank trước nghiệm thu toàn bộ giải ranked.

## 6. Cách kiểm chứng và triển khai an toàn

- Chạy từ repo gốc: `./tests/Run-TournamentValidation.ps1`. Mặc định dùng MySQL đã cài tại Program Files/MySQL/MySQL Server 9.6; có thể truyền `-MySqlHome`. Script không đọc credentials appsettings, khởi tạo mysqld riêng trong `.local-database/tournament-validation-<guid>/mysql`, port loopback ngẫu nhiên, database tên `sporthub_tournament_verify_<guid>`. Không dùng instance/cổng/database sporthub_db của ứng dụng.
- Script build solution, migrate từ zero, rollback riêng migration Tournament rồi migrate lại trên DB test, chạy xUnit, mở API Testing bằng env connection riêng, login JWT thật, chạy HTTP E2E, npm test/build. Environment được khôi phục ở finally; mặc định tắt process test sau khi xong. `-KeepServer` chỉ dành cho kiểm tra UI tiếp theo và phải tắt các process test sau đó.
- Backend: `backend/SportHub.API.Tests/TournamentRegistrationTests.cs` (13 case); `TournamentRegistrationMySqlTests.cs` (một scenario tích hợp nhiều assertions, bao gồm race/cycle migration/lock bracket). Test MySQL từ chối connection không có prefix database test.
- HTTP: `frontend/sporthub-user/tests/tournament-api.e2e.mjs`; chỉ chạy khi script cung cấp URL API test. Tài khoản/password trong fixture là dữ liệu test được tạo trên DB cô lập, không phải tài khoản thật.
- Chưa migration ứng dụng: trước khi triển khai cần backup + xem __EFMigrationsHistory và schema thực tế. Nếu trước đây đã tạo tournaments/tournament_teams bằng SQL thủ công, phải đối chiếu/adopt lịch sử migration cho chính hai bảng đó; không chạy CREATE mù hoặc tạo bảng khác để né xung đột. Không tự áp migration lên sporthub_db để thử.
- Browser: Vite test đã chạy với VITE_API_BASE_URL trỏ API cô lập; browser access host không khả dụng, native Edge bị policy dừng vì không xác định được URL hiện tại. Dừng Computer Use ngay, không dùng Playwright/DevTools hay công cụ khác để vượt chặn. Chưa có smoke test UI, screenshot, hoặc đánh giá mobile trực quan.

## 7. Nhật ký kết quả - 18/11/2026 (Asia/Saigon)

- Run PASS cuối: `.local-database/tournament-validation-efc15b5c63224f1d92305ba5c698150e/`. DB test `sporthub_tournament_verify_074d3758bed94d718e74aa11ad789f57` trên mysqld riêng, không phải sporthub_db.
- `backend-build.log`: build solution PASS, 0 warnings/errors. `backend-tests.log` và file TRX: 74 tests, 73 PASS, 1 SKIP; test SKIP là MySqlReservationConcurrencyStaffScopeAndCheckIn của Booking/Court cần bộ fixture riêng, không phải Tournament.
- `tournament-http.log`: `TOURNAMENT_HTTP_PASS: 30 checked responses`; HTTP race 200/409; danh sách public APPROVED đúng 2; tournamentId kiểm chứng=4. `api.stdout.log` có SQL thật Q08 và khóa/count ở backend.
- `frontend-tests.log`: 38/38 node test PASS (suite Auth/Team hiện có; không gán nhầm đây là test UI Tournament). `frontend-build.log`: Vite production build PASS, còn cảnh báo bundle >500kB có từ cấu trúc app hiện tại; không sửa bundling ngoài phạm vi.
- Các lần chạy trước có lỗi môi trường TLS Windows trong sandbox, decimal Range theo locale và projection DTO của provider; đã khắc phục/kiểm chứng lại. Run PASS trên dùng quyền chạy test ngoài sandbox để Windows TLS hoạt động, vẫn chỉ vào DB test riêng.
- UI: chưa xác minh tương tác do chặn Computer Use, không ghi UI PASS. Cần smoke test thủ công các trang public/admin, cả desktop/mobile, và bổ sung ảnh giao diện thật khi công cụ khả dụng.
- Chờ Huy: schema migration rounds/matches, bracket 8 đội hoàn chỉnh, quy trình reset/unlock và scheduling/conflict. Chờ Nghĩa: roster/rank eligibility/TC18 rank, result/TC19/history. Chờ nhóm triển khai migration có kiểm soát lên DB đích sau review; không có blocker Booking cho phần đăng ký đã kiểm chứng.
- Thay đổi là working tree trên nhánh Đạt; không stage/commit/push. Giữ nguyên stash, appsettings, Word và audit cũ.
- Kết thúc kiểm chứng: đã dừng Vite test, xác minh command line/PID rồi tắt đúng API test và mysqld cô lập của run PASS; không tắt dịch vụ MySQL ứng dụng. Giữ log/TRX/datadir test trong .local-database để đối chiếu, không xóa dữ liệu ứng dụng. git diff --check PASS; nhánh/stash cuối phiên không đổi.


- Khắc phục lỗi 500 khi tạo giải đấu: Trong TournamentRegistrationService.HasBracketAsync, bảng matches đã tồn tại trong schema dự án nhưng chưa có cột 	ournament_id (chờ migration của Huy). Đã đổi điều kiện kiểm tra sang information_schema.columns với column_name = 'tournament_id', tránh exception Unknown column 'tournament_id' in 'where clause'. Đã kiểm chứng POST /api/tournaments trả về HTTP 201 Created thành công.
