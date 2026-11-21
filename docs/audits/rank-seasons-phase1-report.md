# Rank Seasons Phase 1 — Database & Domain

Ngày kiểm chứng: **2026-11-15** (Asia/Bangkok).

```text
MODULE_CODE_COMPLETE: YES
PHASE1_CODE_COMPLETE: YES
DATABASE_INITIALIZED: YES
MYSQL_TESTED: YES
PHASE2_READY: YES (contract đã chốt; tích hợp Match vẫn là dependency chưa triển khai)
```

## 1. Source và bảo toàn thay đổi có trước

- Đã fetch `origin/develop`; HEAD và origin/develop cùng commit `317bc120eaa2069b6a108356a83ed4e0fa41f6ed` (`Merge venue court schedule into develop`).
- Tạo nhánh `feat/rank-seasons` từ commit này. Không commit, push, merge, reset hoặc xóa nhánh.
- Trước khi làm việc, working tree có sửa `backend/SportHub.API/SportHub.API/appsettings.json`. Giữ nguyên nội dung người dùng đã sửa; không đưa credential vào báo cáo.
- SDK 10.0.401; runtime EF Core 10.0.11; provider thực tế **Oracle MySql.EntityFrameworkCore 10.0.9**, không phải Pomelo; `dotnet-ef` 10.0.13. Không đổi/hạ phiên bản package.

## 2. Hiện trạng rank và các module liên quan

Tái sử dụng `UserSportRank`, `Sport`, `User`, `RankTier`, `UserSportRankRepository` và `UserSportRankService`. `EloRatingService` hiện có vẫn dùng K-factor 32, không bị sửa. Không tạo bảng rank hiện hành hoặc bộ Elo thứ hai; không ghi vào `UserSportRanks` trong kiểm chứng MySQL.

Ngưỡng tier hiện tại được trích xuất nguyên vẹn vào `RankTierCalculator`: IRON <100, BRONZE <200, SILVER <300, GOLD <400, PLATINUM <500, EMERALD <600, DIAMOND <700, MASTER <800, GRANDMASTER <900, CHALLENGER từ 900. Service hiện hành gọi component này; regression test kiểm tra mọi biên ngưỡng qua chính service.

`Matches`, `MatchParticipants`, Tournament không phải EF entities. `TournamentBracketStore` truy cập schema supplemental bằng SQL trực tiếp. Không tạo receipt trận đấu, không thêm SeasonId vào Match, không sửa schema Match/Tournament/Team, không scheduler/UI/finalize hàng loạt.

Leaderboard hiện có: repository phá hòa bằng Wins giảm dần, controller sắp lại bằng UpdatedAt tăng dần. Giữ nguyên API này. **Contract cuối mùa**: RatingPoints giảm dần, UserId tăng dần, vị trí liên tiếp 1..N, không dùng dense-rank và không giới hạn top 50.

## 3. Entity và Fluent API mới

| Entity | Nội dung và ràng buộc |
| --- | --- |
| `RankSeason` / `RankSeasons` | Id int PK; SportId FK; SeasonNumber dương; Name varchar(150) required; StartAt < EndAt; Status varchar(30) chuyển enum/string; ResetRatio decimal(3,2), default và CHECK đúng 0.50; ClosedAt nullable; CreatedAt, UpdatedAt nullable; Version int default 1, application-managed concurrency token. |
| `UserSeasonRankResult` / `UserSeasonRankResults` | Id int PK; SeasonId, UserId FK; FinalRating; FinalTier varchar(30), dùng enum hiện có; FinalPosition dương; RankedMatches/Wins/Losses/Draws không âm; NextSeasonInitialRating = FLOOR(FinalRating * 0.50); ArchivedAt. Không chứa mật khẩu/token hoặc bản sao User. |

Quan hệ `RankSeason.Sport -> Sports`, `UserSeasonRankResult.Season -> RankSeasons.Results`, `UserSeasonRankResult.User -> Users` đều **RESTRICT**. Thêm hai DbSet và hai configuration riêng; không đổi tên bảng/cột hiện có.

Indexes:

- Unique `(SportId, SeasonNumber)`.
- Unique nullable generated `OccupiedSportId`: trả SportId khi ACTIVE/CLOSING, NULL khi UPCOMING/CLOSED. MySQL cho nhiều NULL nhưng chỉ một occupied slot mỗi Sport.
- `(SportId, StartAt, EndAt)` phục vụ tra cứu lịch.
- Unique `(SeasonId, UserId)` và `(SeasonId, FinalPosition)`; index UserId cho FK.

Có **9 CHECK constraints**, ba FK mới, sáu secondary indexes mới. MySQL trên máy dùng `lower_case_table_names=1`, nên physical names hiển thị `rankseasons`, `userseasonrankresults`, `users`, `sports`; EF vẫn giữ tên model PascalCase.

Các timestamp mới dùng `datetime(6)`. Domain yêu cầu input UTC, từ chối Local/Unspecified; converter gắn DateTimeKind.Utc khi đọc MySQL. Không thay convention timestamp của entity cũ. Đã kiểm tra round trip UTC thật.

## 4. Domain, concurrency và idempotency

- Lifecycle chỉ cho `UPCOMING -> ACTIVE -> CLOSING -> CLOSED`; cả 16 cặp trạng thái được unit test. Không skip/backward/reopen CLOSED.
- Khoảng mùa là **[StartAt, EndAt)**. Cho phép mùa liền kề; mọi loại chồng lấn, kể cả containment, bị từ chối trong cùng Sport, bất kể status.
- `RankSeasonRepository` là entry point tạo/chuyển trạng thái: transaction READ COMMITTED, `SELECT ... FROM Sports WHERE Id=@id FOR UPDATE`, sau đó mới đọc lại các mùa và validate/ghi/commit. Khóa parent tồn tại nên an toàn ngay cả khi Sport chưa có mùa nào. Hai Sport có khóa riêng.
- SeasonNumber, SportId và khoảng thời gian không có public setter hoặc API reschedule. Writer tương lai phải dùng cùng khóa Sport; không tách validation và SaveChanges thành hai transaction.
- Unique occupied slot bảo vệ thêm ở database, kể cả concurrent direct SQL. ACTIVE và CLOSING dùng chung slot.
- `Version` tăng khi domain transition và được EF đưa vào UPDATE predicate. Đã kiểm tra stale update phát sinh `DbUpdateConcurrencyException` với provider thật; không dùng SQL Server rowversion/TIMESTAMP tự sinh.
- Snapshot có private setters. SaveChanges sync/async từ chối sửa snapshot đã lưu. Unique season/user từ chối INSERT trùng; trigger `TR_UserSeasonRankResults_Immutable` từ chối UPDATE/upsert cập nhật snapshot tại database. Finalize phải dùng INSERT thuần, không UPDATE, REPLACE, DELETE/reinsert hoặc INSERT IGNORE để che lỗi.
- `SeasonRatingCalculator` chỉ tính thuần `decimal.Floor(finalRating * 0.50m)`, kể cả rating âm legacy. Không chạy reset hàng loạt. FinalTier giữ giá trị cuối mùa; tier khởi tạo mùa kế tiếp phải tính lại từ rating mới.
- Repository Phase 1 từ chối persist CLOSED; bước này chỉ thuộc transaction finalize Phase 2. Pure entity hỗ trợ quy tắc CLOSING -> CLOSED để kiểm thử và tái sử dụng sau.

## 5. Migration và sửa lỗi baseline

Migration mới: **`20261115123059_AddRankSeasonsAndSeasonResults`**.

Up chỉ tạo hai bảng trên, các constraints/indexes của chúng và trigger immutable snapshot. Down chỉ xóa trigger rồi hai bảng theo thứ tự phụ thuộc. Có regression test kiểm tra scope của cả Up/Down; không ALTER/DROP bảng module khác trong migration mới.

Snapshot trên develop đã thiếu các relationship của Team/TeamMember/TeamInvitation và metadata auth/role có từ các migration trước. Baseline trước thay đổi: build thành công nhưng hai migration tests fail (expected chain cũ, snapshot không dựng được navigation Team.Members). Đã sửa snapshot hiện hành và cập nhật expected chain, sau đó scaffold bằng EF. Các ALTER auth và index Role scaffold lại do snapshot cũ đã được loại khỏi migration **mới**, vì chain cũ đã chứa đúng các thao tác đó. Không sửa file migration/designer cũ. Snapshot mới khớp source, không pending model changes.

Đã review SQL do EF sinh trước khi chạy. Với Oracle provider thực tế, generated column được phát SQL dưới dạng virtual; model khai báo rõ `stored: false`, tương thích unique index đã kiểm thử. Trigger dùng một câu SIGNAL, có dấu kết thúc để SQL export cũng hợp lệ, không cần DELIMITER cho câu đơn.

## 6. EF-managed và supplemental tables

**22 EF-managed business tables** sau Phase 1:

```text
Users, UserProfiles, Roles, UserRoles, Permissions, RolePermissions,
Sports, UserSportRanks, Conversations, Messages,
venues, courts, court_schedules, court_prices, time_slots,
venue_staff_assignments, court_use_sessions,
Teams, TeamMembers, TeamInvitations,
RankSeasons, UserSeasonRankResults
```

Cộng `__EFMigrationsHistory` là **23 bảng** trong sporthub sau migration.

13 bảng nghiệp vụ còn thuộc supplemental SQL/DBML, không được EF chain này tạo:

```text
bookings, booking_details, booking_participants, payments, reviews,
tournaments, tournament_rounds, tournament_teams, tournament_team_members,
matches, match_participants, vouchers, voucher_usages
```

`DATABASE_INTEGRATION.md` và supplemental export còn ghi trạng thái cũ 15 bảng, bao gồm legacy `teams`, `team_members`. Source develop hiện đã có EF Team/TeamMember/TeamInvitation; không replay export này vì có thể trùng `teams` hoặc tạo schema team khác convention EF. Các bảng supplemental không cần cho Phase 1, nên **không chạy** supplemental SQL, complete-develop-schema.sql hoặc reconciliation script. Tournament/Booking cần kiểm chứng riêng khi tích hợp phase sau.

## 7. Kết nối, preflight và migration thực tế

Đích đã xác minh trước DDL: **localhost:3306 / sporthub / MySQL 8.0.46 / MySQL80 Running**. Không kết nối hoặc sửa `sporthub_db`, `sporthub_integrated` hay database khác.

Đã kiểm tra appsettings, appsettings.Development, User Secrets và biến môi trường liên quan. Connection hiệu lực đến từ appsettings.json do người dùng đã chỉnh sẵn; Development JSON và User Secrets không có connection override, không có environment connection override trong phiên chạy.

Thứ tự ưu tiên thấp -> cao ở factory: appsettings.json -> appsettings.{Environment}.json -> User Secrets (Development) -> environment variables -> command-line args. Environment chọn DOTNET_ENVIRONMENT trước ASPNETCORE_ENVIRONMENT, default Development cho EF factory. Đã sửa đường dẫn factory để đọc config đúng khi chạy từ repository root; không đổi credential hoặc cấu hình Production. Runtime vẫn dùng WebApplication configuration chuẩn.

Preflight trả về **0 bảng, 0 migration history**. Không có dữ liệu cũ cần backup; không giả định rỗng trước khi kiểm tra. Không dùng EnsureCreated, EnsureDeleted hoặc database drop. EF `dbcontext info`, `migrations list`, `database update` đều chạy thành công qua tooling chính thức.

Migration history sau apply, theo thứ tự:

```text
20260907092958_InitialCreate
20260907135558_AddUserAuthenticationTables
20260908141017_AddPermissionAuthorization
20261003013323_AddDefaultMatchDurationMinutesToSport
20261019060429_ConfigureUserSportRankAndSupportChat
20261103092135_IntegrateVenueCourtSchedule
20261103100447_AddVenueStaffAndCourtOperations
20261109150352_EnforceUniqueRoleName
20261110033455_AlignAuthStringLengths
20261110043709_AddTeamsAndMembers
20261110053053_AddTeamInvitations
20261115123059_AddRankSeasonsAndSeasonResults
```

Không ghi/sửa migration history thủ công. Không thay thế database bằng một database thử nghiệm khác.

## 8. Kết quả kiểm chứng trên sporthub

| Kiểm thử | Kết quả thực tế |
| --- | --- |
| A — nhiều Sport | PASS: fixture Badminton và Football cùng có Season 1 ACTIVE độc lập. |
| B — số mùa trùng | PASS: MySQL 1062, unique sport/number; không lưu row trùng. |
| C — overlap và occupied slot | PASS: repository từ chối overlap; MySQL 1062 khi ACTIVE mới trong lúc mùa cùng Sport CLOSING. |
| D — snapshot | PASS: INSERT trùng bị 1062; UPDATE bị trigger từ chối với 1644; snapshot đầu vẫn 351/GOLD và next rating 175. |
| E — FK | PASS: Sport/User/Season không tồn tại bị 1452; xóa fixture parent đang được tham chiếu bị 1451. |
| F — reset/tier | PASS: 350->175, 351->175, 400->200, 1000->500; tier 175=BRONZE, 500=EMERALD. Chỉ tính thuần. |
| G — consistency | PASS: 12/12 migrations applied; không pending migration/model change; ba FK RESTRICT, indexes, chín CHECK và trigger được kiểm tra trên information_schema. |
| CHECK constraints | PASS: season number=0, EndAt=StartAt, ratio=0.75, status sai/closed thiếu ClosedAt; position=0 và từng bộ đếm âm đều bị 3819. |
| Concurrent overlap create | PASS: hai DbContext cùng tạo khoảng trùng, đúng một thành công, request còn lại bị domain từ chối sau khóa. |
| Concurrent active slot | PASS: hai direct UPDATE cạnh tranh cùng Sport, đúng một ACTIVE thành công. |
| Concurrent snapshot | PASS: hai INSERT cùng season/user, đúng một thành công. |
| Optimistic concurrency | PASS: context stale bị DbUpdateConcurrencyException. |
| Shared entities | PASS: đọc Users, Sports, UserSportRanks bằng model hiện tại; không ghi RatingPoints. |

Fixture prefix: **`rs_p1_f4906a70170c460da53e88ac379e3ccd`**.

- User ID: **1**; email thuộc miền `example.test`, password hash fixture không dùng đăng nhập.
- Sports ID: **1 (Badminton), 2 (Football)**, tên đều có prefix riêng.
- Season IDs được ghi nhận khi cleanup: **1, 2, 4, 6, 7, 8**.
- Snapshot IDs: **1, 5**.
- Negative INSERT/UPDATE/DELETE tests được rollback. Các race cần transaction độc lập nên fixture được commit tạm thời.
- Cleanup cuối chạy trong transaction: snapshot theo SeasonId/UserId -> seasons theo recorded IDs/prefix -> sports theo recorded IDs/prefix -> user theo ID/username. Đã xác minh không còn fixture. Không xóa toàn bảng hoặc reset AUTO_INCREMENT; ID có khoảng trống do các thử nghiệm thất bại là bình thường.
- Việc chuyển CLOSED trong verifier chỉ tác động mùa fixture không có UserSportRank; không finalize hoặc reset tài khoản thật.
- Inventory chỉ đọc sau cleanup xác nhận cả **22 bảng nghiệp vụ đều 0 rows**, chỉ `__EFMigrationsHistory` có 12 rows. Không còn dữ liệu thử nghiệm.

## 9. Build và regression

- `dotnet restore SportHub.sln`: thành công bằng dependency chính thức.
- `dotnet build SportHub.sln -c Release --no-restore`: thành công, **0 warnings, 0 errors**.
- xUnit backend: **113 passed, 0 failed, 1 skipped / 114 cases**, gồm domain rules, reset biên int, toàn bộ tier thresholds qua service, lifecycle, snapshot immutability, migration scope và snapshot consistency.
- Test MySQL module cũ được skip bởi attribute của nó vì yêu cầu disposable database `sporthub_module2_verify_*` và supplemental tables. Không dùng kết quả skip làm bằng chứng module đó đã được kiểm chứng MySQL.
- `SportHub.ModuleTests` HTTP runner được build nhưng không chạy: runner này tự tạo/xóa database `sporthub_audit_*`, ngoài giới hạn chỉ thao tác sporthub của task. Không thay đổi runner cũ để nới bảo vệ.
- Trình `SportHub.RankSeasons.Verify` đã build và chạy trực tiếp trên sporthub; không dùng InMemory làm bằng chứng FK/unique/concurrency. InMemory chỉ phục vụ regression service tính tier và SaveChanges guard trong unit tests.

## 10. Contract Phase 2 và dependency Phase 3

1. Mọi writer season lấy cùng khóa Sport trong transaction READ COMMITTED; nhiều Sport phải khóa theo SportId tăng dần. Re-read season sau khóa, kiểm tra status/version; không dùng dữ liệu từ trước khóa.
2. Chuyển ACTIVE -> CLOSING dừng nhận ranked match mới. Việc nhận/áp dụng kết quả match phải chia sẻ khóa/barrier này khi Phase 3 triển khai. Phase 1 chưa có Match EF entity, SeasonId trên Match hoặc receipt xử lý kết quả; **chưa có căn cứ để finalize các trận thật**.
3. Finalize chỉ CLOSING, sau khi dependency Match xác nhận mọi kết quả hợp lệ đã xử lý. Đọc toàn bộ UserSportRanks của Sport theo RatingPoints DESC, UserId ASC; tính vị trí liên tiếp. Chốt contract người tham gia/ranked counters từ Match trước triển khai xử lý thật; không tự gán lịch sử Match vào mùa.
4. Trong cùng transaction: insert snapshot trước -> áp dụng rating mới và tính lại RankTier -> ghi CLOSED/ClosedAt và tăng Version -> commit. Khi lỗi, rollback cả snapshot/reset/status. Không tách reset và snapshot thành nhiều commit.
5. Khi retry thấy CLOSED, trả kết quả snapshot hiện có và không reset lần hai. CLOSING kèm snapshot bất ngờ hoặc unique conflict phải abort/reconcile, không overwrite hoặc bỏ qua để tiếp tục reset. Không triển khai retry bằng cách chạy lại một phần ngoài transaction.
6. `ResetRatio` cố định 0.50. `FinalTier` là tier cuối mùa; tier tiếp theo = RankTierCalculator.Calculate(SeasonRatingCalculator.Calculate(FinalRating)). Không thay Elo/K-factor.
7. Bản Phase 1 chưa có endpoint quản trị lifecycle, scheduler, finalize service hoặc MatchResult processing. `PHASE2_READY: YES` chỉ nói nền tảng/schema/domain và contract transaction đã sẵn sàng; không có nghĩa Match integration hoặc finalize đã được triển khai.

## 11. Giới hạn và cách chạy lại an toàn

- Overlap được bảo vệ bởi validation **sau khóa row MySQL**, không có exclusion constraint cho interval tại MySQL. Privileged raw SQL/direct DbSet insert có thể bỏ qua interval rule; mọi writer nghiệp vụ phải sử dụng repository/khóa đã định nghĩa. Unique ACTIVE/CLOSING vẫn được DB bảo vệ độc lập.
- Trigger chặn UPDATE snapshot, không phải cơ chế chống quản trị viên DELETE/REPLACE. Phase 2 contract cấm các thao tác đó; cleanup fixture là thao tác xóa có chủ đích và giới hạn đúng IDs.
- MySQL DDL không rollback toàn chain. Script dừng khi migration lỗi; không tự drop/recreate hoặc sửa history. Với schema có sẵn, chế độ Migrate backup qua mysqldump vào `.local-database/rank-seasons-*/sporthub.sql` trước mọi DDL, rồi từ chối schema nonempty còn pending/unknown migration để yêu cầu review. Không tự đoán tương thích với schema legacy.
- Database hiện chỉ có các bảng EF cần thiết. Supplemental Tournament/Booking và HTTP integration của những module này chưa được kiểm chứng bởi Phase 1.
- Script từ chối connection có database khác chính xác `sporthub`, không in connection string/secret. Chạy từ repo root:

```powershell
# Chỉ đọc inventory và migration history, không tạo fixture/DDL:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase1.ps1 -InspectOnly

# Kiểm chứng fixture + cleanup, không migration:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase1.ps1

# Preflight/backup cần thiết -> EF database update -> kiểm chứng fixture + cleanup:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase1.ps1 -Migrate
```

## 12. File thay đổi

```text
SportHub.sln
backend/SportHub.API.Tests/DatabaseMigrationTests.cs
backend/SportHub.API.Tests/RankSeasonDomainTests.cs
backend/SportHub.API/SportHub.API/Data/AppDbContext.cs
backend/SportHub.API/SportHub.API/Data/AppDbContextFactory.cs
backend/SportHub.API/SportHub.API/Data/RankSeasonWriteLock.cs
backend/SportHub.API/SportHub.API/Data/Configurations/RankSeasonConfiguration.cs
backend/SportHub.API/SportHub.API/Data/Configurations/UserSeasonRankResultConfiguration.cs
backend/SportHub.API/SportHub.API/Domain/Ranking/RankSeasonRules.cs
backend/SportHub.API/SportHub.API/Domain/Ranking/RankTierCalculator.cs
backend/SportHub.API/SportHub.API/Domain/Ranking/SeasonRatingCalculator.cs
backend/SportHub.API/SportHub.API/Entities/RankSeason.cs
backend/SportHub.API/SportHub.API/Entities/UserSeasonRankResult.cs
backend/SportHub.API/SportHub.API/Enums/RankSeasonStatus.cs
backend/SportHub.API/SportHub.API/Migrations/20261115123059_AddRankSeasonsAndSeasonResults.cs
backend/SportHub.API/SportHub.API/Migrations/20261115123059_AddRankSeasonsAndSeasonResults.Designer.cs
backend/SportHub.API/SportHub.API/Migrations/AppDbContextModelSnapshot.cs
backend/SportHub.API/SportHub.API/Program.cs
backend/SportHub.API/SportHub.API/Repositories/Interfaces/IRankSeasonRepository.cs
backend/SportHub.API/SportHub.API/Repositories/RankSeasonRepository.cs
backend/SportHub.API/SportHub.API/Services/UserSportRankService.cs
scripts/verify-rank-seasons-phase1.ps1
tests/SportHub.RankSeasons.Verify/SportHub.RankSeasons.Verify.csproj
tests/SportHub.RankSeasons.Verify/Program.cs
docs/audits/rank-seasons-phase1-report.md
```

`appsettings.json` còn hiện trong git status vì thay đổi có trước của người dùng, không phải thay đổi do task này. SQL review sinh trong `.local-database/` được Git ignore.

Tham chiếu semantics MySQL: [UNIQUE indexes và NULL](https://dev.mysql.com/doc/refman/8.0/en/create-index.html), [locking reads](https://dev.mysql.com/doc/refman/8.0/en/innodb-locking-reads.html), [CHECK constraints](https://dev.mysql.com/doc/refman/8.0/en/create-table-check-constraints.html). Các kết luận PASS ở trên dựa vào thực thi trên sporthub, không chỉ suy luận từ tài liệu.
