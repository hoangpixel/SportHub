# Rank Seasons Phase 2 — Snapshot, Finalize & 50% Elo Reset

Ngày kiểm chứng: **2026-11-15**, múi giờ báo cáo Asia/Bangkok.

```text
PHASE2_CODE_COMPLETE: YES
MYSQL_TESTED: YES
FINALIZE_IDEMPOTENCY_VERIFIED: YES
ROLLBACK_VERIFIED: YES
FIXTURES_CLEANED: YES
PRODUCTION_FINALIZE_ENABLED: NO
```

## 1. Source và phạm vi

- Nhánh giữ nguyên: `feat/rank-seasons`.
- Baseline: `18f39e0cbe9be5611eef6bf7e13858dbf982f549` — `feat(rank-seasons): implement season domain and database schema`.
- Working tree ban đầu sạch. Không checkout/rebase/reset, commit, push hoặc merge.
- Không sửa appsettings, credential cá nhân, entity/schema/migration Phase 1, Team, Booking hoặc Tournament. Không thêm migration; migration cuối vẫn `20261115123059_AddRankSeasonsAndSeasonResults`.
- Dùng .NET SDK 10.0.401, EF Core 10.0.11 và Oracle MySql.EntityFrameworkCore 10.0.9 hiện có. Không đổi/hạ package; project verifier mới tham chiếu cùng API và EF version.
- Không thêm finalize endpoint, scheduler, BackgroundService, UI, thông báo hoặc Match Result integration. Program chỉ đăng ký DI, không chạy finalize.

## 2. Kiến trúc finalize

`IRankSeasonFinalizeService` / `RankSeasonFinalizeService` điều phối một unit of work trên **AppDbContext hiện có**, dùng lại `RankSeasonWriteLock`, lifecycle entity, `UserSeasonRankResult`, `SeasonRatingCalculator` và `RankTierCalculator` của Phase 1.

`SeasonFinalizationPlan` là logic domain thuần: chụp đầy đủ rating/tier/statistics trước reset, sắp RatingPoints DESC rồi UserId ASC, tạo vị trí liên tiếp 1..N, sau đó áp dụng rating mới/tier/counters. Không giới hạn top 50, không tạo rank cho người chưa đăng ký Sport. Plan kiểm tra sai Sport, user trùng, tier không hợp lệ và counters âm trước khi persist bất kỳ snapshot nào.

`SeasonFinalizeResult` trả SeasonId, SportId, outcome, số snapshot và ClosedAt. Outcomes:

| Outcome | Hành vi |
| --- | --- |
| Finalized | Snapshot/reset/CLOSED đã commit cùng nhau. |
| AlreadyFinalized | Đọc số snapshot và ClosedAt hiện có; không ghi, không gọi gate, không reset lại. |
| NotFound | Season không tồn tại. |
| InvalidState | UPCOMING hoặc ACTIVE; không finalize. |
| MatchCompletionBlocked | Gate chưa xác nhận điều kiện hoàn tất. |
| IntegrityConflict | Season đổi Sport bất thường, CLOSING đã có snapshot, hoặc rank input không hợp lệ; không reset tiếp. |

Lỗi persistence, cancellation hoặc gate exception được propagate sau rollback; không chuyển lỗi thành thành công và không retry ngầm một phần công việc.

## 3. Transaction sequence và khóa

1. Yêu cầu relational provider, không có transaction ambient và không có thay đổi chưa lưu trong DbContext. Service là unit of work độc lập; không gom SaveChanges của caller vào finalize.
2. Xóa cache tracking không có thay đổi; đọc **chỉ SportId** để định tuyến khóa. Không dùng status/rating đọc trước khóa.
3. Bắt đầu transaction **READ COMMITTED**.
4. Khóa Sport bằng `RankSeasonWriteLock.AcquireAsync` (`SELECT ... Sports ... FOR UPDATE`).
5. Khóa/đọc lại Season bằng `SELECT ... RankSeasons ... FOR UPDATE`. Kiểm tra SportId, status, snapshot bất thường và completion gate bên trong transaction.
6. Đọc toàn bộ UserSportRanks của đúng Sport, tạo plan với một timestamp UTC dùng chung.
7. INSERT thuần toàn bộ snapshot, `SaveChangesAsync` lần thứ nhất; **chưa commit**.
8. Áp dụng reset cho đúng các rank vừa snapshot; chuyển CLOSING -> CLOSED bằng domain method hiện có; `SaveChangesAsync` lần thứ hai.
9. Commit một lần. Mọi lỗi trước commit rollback cả snapshot, rank, statistics, timestamps và Version. Rollback không dùng cancellation token đã bị hủy.
10. Clear tracker ở cuối để các entity reset đã rollback không bị SaveChanges của lần gọi sau ghi nhầm. Đã kiểm tra retry an toàn trên cùng DbContext sau fault.

Lock order: **Sport -> Season -> rank/snapshot writes**. Không static lock/semaphore. Tác vụ nhiều Sport trong tương lai phải lấy SportId tăng dần. Không chờ trận đấu kết thúc trong finalize transaction; gate chỉ kiểm tra bằng chứng đã sẵn sàng.

## 4. Idempotency, snapshot và reset

- Hai request cùng Sport serialize tại row lock. Request thứ hai đọc Season sau khóa; nếu request đầu đã commit, nhận AlreadyFinalized.
- CLOSED return trước gate/plan/SaveChanges, nên retry bằng gate runtime đang từ chối vẫn trả kết quả đã hoàn tất, không halve lần hai.
- CLOSING có bất kỳ snapshot nào trả IntegrityConflict. Không tiếp tục từ archive một phần, không INSERT IGNORE/REPLACE/upsert hoặc DELETE/reinsert để che lỗi.
- Unique `(SeasonId, UserId)` / `(SeasonId, FinalPosition)`, Version concurrency token và immutable trigger Phase 1 giữ nguyên. UPDATE snapshot thật bị trigger từ chối với MySQL 1644.
- Snapshot giữ FinalRating, FinalTier, FinalPosition, RankedMatches, Wins/Losses/Draws, NextSeasonInitialRating và ArchivedAt trước reset.
- Rank hiện hành nhận `floor(finalRating * 0.50m)`, tính lại tier bằng calculator có sẵn, bốn counters về 0, UpdatedAt UTC. CreatedAt giữ nguyên. Không sửa Elo/K-factor.
- Ví dụ đã thực thi: 350->175, 351->175, 1000->500, 400->200, 0->0, 1->0, -1->-1, -351->-176, int.MinValue->-1073741824, int.MaxValue->1073741823.
- CLOSED, ClosedAt, UpdatedAt và Version được ghi trong cùng transaction. Mùa fixture khởi tạo CLOSING ở Version 3, finalize lên đúng Version 4; retry không tăng tiếp.
- Timestamp từ TimeProvider được chuẩn hóa xuống microsecond, phù hợp `datetime(6)`. Kết quả trả về, ArchivedAt, UpdatedAt và ClosedAt khớp chính xác sau round trip; converter UTC của Phase 1 giữ nguyên.

## 5. Completion gate và fail-closed

`ISeasonMatchCompletionGate.IsCompleteAsync` nhận SeasonId, SportId, khoảng mùa và Version sau khóa. Runtime DI qua `AddRankSeasonFinalization` đăng ký duy nhất **UnavailableSeasonMatchCompletionGate**, luôn trả false; không có setting/environment flag để mở bypass và không có implementation luôn true trong API assembly.

Verifier cho phép finalize bằng `FixtureMatchCompletionGate` **internal trong project kiểm chứng**, không đưa vào DI của API. Gate này chỉ chấp thuận Season/Sport có ID và tên được registry sở hữu, tập rank khớp hoàn toàn recorded IDs/UserId/SportId và các User cũng khớp tên fixture. Season không có rank vẫn phải qua gate. Không dùng gate này cho dữ liệu khác.

Production **không thể kích hoạt finalize qua API/scheduler hiện có**. Việc một dependency Match thực sự hoàn tất chưa được kiểm chứng/triển khai trong Phase 2. Unit test xác minh registration runtime luôn từ chối; integration test xác minh CLOSING và mùa rỗng đều bị default gate chặn mà không đổi dữ liệu.

## 6. MySQL preflight và bảo vệ dữ liệu

- Đích hiệu lực đã kiểm tra: **localhost:3306 / sporthub / MySQL 8.0.46**.
- Dùng AppDbContextFactory và thứ tự configuration hiện hành; không thay credential/config. Verifier từ chối database khác chính xác `sporthub`, host ngoài localhost/127.0.0.1/::1 hoặc port khác 3306 **trước khi mở connection**.
- Đã đọc inventory, 12 migration IDs, RankSeasons/UserSeasonRankResults, immutable trigger BEFORE UPDATE/SIGNAL và pending model changes trước fixture writes.
- Trước kiểm thử: 22 bảng nghiệp vụ đều 0 rows; `__EFMigrationsHistory` có 12 rows. Đây là kết quả inspection mới, không dùng giả định từ Phase 1.
- Không chạy DDL/migration update, DROP, TRUNCATE, EnsureCreated/EnsureDeleted hoặc sửa history. Không kết nối database `sporthub_db`, `sporthub_integrated` hay database khác.
- Sau kiểm thử/cleanup và sau recovery idempotent: cả 22 bảng nghiệp vụ vẫn **0 rows**, migration history vẫn **đúng 12 rows/IDs ban đầu**, trigger còn nguyên, không pending model changes.

## 7. Kết quả MySQL fixture tests

Script chạy hoàn chỉnh: `scripts/verify-rank-seasons-phase2.ps1`.

| Test | Kết quả và bằng chứng |
| --- | --- |
| A — reset 50% | PASS: ba rank 350/351/1000 thành 175/175/500; tier mới đúng; counters=0; không tạo rank cho user fixture chưa đăng ký. |
| B — snapshot | PASS: rating/tier/statistics/vị trí/next rating và UTC timestamp khớp bản trước reset; UPDATE bị trigger từ chối. |
| C — Sport độc lập | PASS: Football giữ nguyên cả season ACTIVE/version và mọi field rank, kể cả CreatedAt/UpdatedAt/statistics. |
| D — finalize hai lần | PASS: lần hai AlreadyFinalized, snapshot vẫn 3, rating/version/timestamps không đổi. |
| E — concurrent finalize | PASS: hai DbContext/transaction độc lập cho outcomes **Finalized, AlreadyFinalized**; chỉ 3 snapshot và một lần reset. Test giữ khóa Sport ở request đầu trong khi request thứ hai bắt đầu. |
| F — rollback | PASS: interceptor kiểm tra **3 snapshot đã hiện diện trong transaction MySQL**, rồi throw trước SQL ghi reset/CLOSED. Sau rollback: 0 snapshot, rating/statistics/version/status CLOSING như cũ. SaveChanges tiếp không rò reset; retry cùng context hoàn tất. |
| G — invalid finalize | PASS: thiếu Season, UPCOMING, ACTIVE, CLOSING bị default gate từ chối, cancellation, caller có pending changes và CLOSING có archive một phần đều bị chặn; không reset. |
| H — ranking | PASS: 65 users, top rating đứng đầu, 64 người bằng điểm xếp theo UserId tăng dần; vị trí 1..65, không top-50 truncation. |
| I — edges | PASS: zero/odd/negative/int boundaries đều đúng; Sport rỗng không tạo rank/snapshot, finalize fixture thành CLOSED rồi retry idempotent. |
| J — regression | PASS: Auth login/invalid password, User/Sport reads, UserSportRankService Elo change, Team/Invitation repository projections, Venue ownership read và Support create/send/read/authorization trên MySQL trong transaction rollback. Không chạy API startup seeders. |

Runner nhóm các test trên thành **7 cases: 7 passed, 0 failed**. Đây là kiểm chứng MySQL thật, không dùng InMemory làm bằng chứng transaction/unique/FK/locking.

Lần chạy đầu tìm ra sai khác timestamp DateTime 100 ns với MySQL datetime(6); đã sửa **implementation** để trả timestamp đúng precision lưu trữ, rồi thêm clock fixture luôn có phần dưới microsecond để kiểm tra chắc chắn. Fixture của lần thất bại cũng đã cleanup. Sau sửa, toàn bộ suite đã pass, kể cả regression J bổ sung; các log thất bại được giữ, không đổi expectation để che lỗi.

## 8. Release build, xUnit và kiểm tra model

- `dotnet restore SportHub.sln`: thành công, dependency chính thức.
- `dotnet build SportHub.sln -c Release --no-restore`: **0 warnings, 0 errors**.
- `dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj -c Release --no-build --no-restore`: **126 passed, 0 failed, 1 skipped / 127 cases**.
- 13 cases Phase 2 mới kiểm tra snapshot trước reset, tier/statistics, negative/int boundary, thứ tự/vị trí 65 users, invalid input không reset một phần, empty plan và default DI gate.
- Bộ Phase 1 vẫn kiểm tra UserSportRankService/tier thresholds, lifecycle, immutability, migration scope/snapshot; bộ module Venue/Court/Schedule hiện có cũng chạy.
- Legacy MySQL test cần `sporthub_module2_verify_*` vẫn **SKIPPED**, không ghi là PASS. Script từ chối nếu SPORTHUB_TEST_MYSQL đang bật test này để tránh vô tình truy cập database ngoài phạm vi.
- Không chạy SportHub.ModuleTests runner cũ tự tạo/xóa `sporthub_audit_*`; project đó chỉ được build. Regression J là smoke ở repository/service với transaction rollback, không thay thế toàn bộ HTTP/E2E suite Team/Invitations.
- EF tooling `migrations has-pending-model-changes`: **không có thay đổi model**. Không tạo hay apply migration mới.

## 9. Fixture registry, cleanup và recovery

Run hoàn chỉnh cuối:

```text
Prefix: rs_p2_fa63bf56ca81459da8cc9d89c168f14a
Evidence directory:
.local-database/rank-seasons-phase2/20261115-131917_40d6e27b1b13489a9dddb03541c5e657/
```

`registry.json` chứa đầy đủ IDs và tên sở hữu; `results.json` chứa before/after inventory, migration IDs, kết quả từng case, cleanup status. Toàn bộ thư mục `.local-database` được Git ignore; không chứa connection string/JWT key/token trong các artifact của Phase 2.

| Dữ liệu đã tạo trong run này | Số lượng | IDs |
| --- | --- | --- |
| Users | 88 | 172..259 |
| Sports | 16 | 31..46 |
| RankSeasons | 17 | 39..55 |
| UserSportRanks | 174 | 337..510 |
| Snapshot đã commit hoặc archive bất thường fixture | 82 | Các ID trong 177..261, có khoảng trống do rollback; danh sách đầy đủ trong registry. |
| Dữ liệu regression J rollback | 7 rows | userprofiles, teams, teammembers, venues, teaminvitations, conversations, messages: mỗi bảng có fixture ID 1, đã rollback. |

Các group reset/race/rollback/invalid/ranking/edges/empty/regression dùng Sport/User riêng. Chỉ các rank có recorded IDs trong fixture mới đi qua gate kiểm chứng. Password hash/Elo thay đổi trong smoke J chỉ thuộc fixture và được rollback; key JWT sinh tạm trong RAM, không dùng credential thật và không log token.

Cơ chế cleanup:

1. Journal ID trước commit các fixture transaction; ghi file `.next` rồi replace để tránh registry bị ghi dở. Snapshot finalize được phát hiện lại bằng **cả owned SeasonId và owned UserId** khi cleanup/recovery, kể cả client không nhận được kết quả commit.
2. Validate database/prefix, ID/name/email và rank identity. Lấy khóa parent Sport/User; từ chối nếu có rank/season/snapshot ngoài registry phụ thuộc fixture.
3. Kiểm tra incoming FK từ các bảng khác trước khi xóa, kể cả quan hệ có thể cascade. Dependency bất thường khiến cleanup abort và giữ registry để xử lý, không xóa theo SportId chung.
4. Xóa đúng snapshot IDs -> rank IDs -> season IDs -> sport IDs -> user IDs trong một transaction; không xóa toàn bảng, không reset AUTO_INCREMENT.
5. Xác minh không còn ID hoặc prefix của run; commit và ghi `Cleaned=true`. Kiểm tra toàn inventory/history sau đó khớp trước test.

Đã gọi lại `-RecoverRegistryFile` trên registry đã cleanup và thành công idempotent, không thay đổi dữ liệu hoặc history. Đây là kiểm tra lặp recovery trên registry sạch; không tuyên bố đã mô phỏng kill tiến trình/đứt mạng giữa commit. Chế độ recovery dùng cùng ownership validation/cleanup đã chạy trên fixture thực tế trong finally.

## 10. Lệnh và artifacts

```powershell
# Preflight, Release build, xUnit, MySQL fixtures + cleanup, EF model check:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase2.ps1

# Chỉ inventory/migration/trigger/model, không fixture writes hoặc DDL:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase2.ps1 -InspectOnly

# Recovery chỉ đúng registry đã ghi nhận trong workspace:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase2.ps1 -RecoverRegistryFile '.local-database/rank-seasons-phase2/20261115-131917_40d6e27b1b13489a9dddb03541c5e657/registry.json'
```

Log validation đầy đủ cuối: `.local-database/rank-seasons-phase2/validation-20261115-201907-900.log`.

Recovery evidence: `.local-database/rank-seasons-phase2/20261115-132119_bc636b64eb614d9fbd7562e9100de6d2/results.json`.

InspectOnly và recovery không chạy suite finalize, nên artifact riêng của những chế độ này ghi `MysqlTested=false`/0 cases; đây không phải thất bại của suite đầy đủ. `MYSQL_TESTED: YES` trong báo cáo này dựa trên results.json của run 7 cases phía trên.

Lần gọi script đầu trong sandbox bị chặn đọc NuGet.Config cá nhân; đã chạy lại qua escalation đúng script được auto-review cho phép. Không cần đổi cấu hình NuGet/credential hoặc dùng DLL cache cũ để kết luận thành công. Không còn blocker môi trường.

## 11. Contract Phase 3 và rủi ro còn lại

1. Thực hiện Match/Season provenance và receipt/result idempotency trước khi thay default gate. Không suy luận trận hoàn tất từ schema supplemental hiện có hoặc gán lịch sử Match vào Season tự động.
2. Tất cả ranked writers — Match Result, Elo updates, đăng ký/tạo rank và thao tác rank khác — phải lấy cùng khóa Sport trước khi đọc trạng thái/cập nhật rank. Thứ tự SportId tăng dần -> Season -> rank rows theo UserId tăng dần -> receipt/snapshot writes; giữ đến commit.
3. Gate Phase 3 phải đọc bằng chứng đã commit/nhất quán trong transaction hiện tại sau khóa, xác minh mọi trận hợp lệ đã xử lý và không có writer còn có thể vượt barrier. Gate không chờ trận đấu kết thúc. CLOSING là bước riêng dừng nhận trận mới.
4. **UserSportRankService.ApplyEloChangeAsync và CreateUserSportRankAsync hiện chưa phối hợp khóa này.** Phase 2 không tuyên bố an toàn với concurrent Match Result thật; default gate chặn production vì dependency này.
5. Public/Admin finalize API hoặc scheduler chỉ được xem xét sau khi gate/Match locking và các kiểm chứng riêng của Phase 3 hoàn tất. Phase 2 không có đường API/Scheduler để activate finalize thật.
6. Với lỗi commit không rõ kết quả, caller phải đọc/retry bằng SeasonId trên context/transaction mới; CLOSED trả AlreadyFinalized. Không tự halve lại bên ngoài service và không bỏ qua integrity/unique conflict.
7. CLOSING có archive một phần phải được điều tra; không sửa/xóa lịch sử thật trong retry. CLOSED từ service được bảo đảm atomic, nhưng Phase 2 không thêm archive manifest để phát hiện mọi kiểu sửa/xóa lịch sử bởi quản trị viên SQL ngoài hệ thống.
8. Service yêu cầu clean DbContext và tự clear tracking; caller không đặt thao tác khác chưa lưu hoặc ambient transaction chung vào operation này. Số người chơi rất lớn có thể làm transaction dài; đã kiểm chứng correctness ở 65 người, chưa benchmark quy mô production.
9. Không mở production gate chỉ vì suite fixture pass. Coverage regression J là smoke; các API/Auth permission matrix/Team invitation mutation và supplemental Tournament/Booking cần E2E riêng khi tích hợp.

## 12. Files thay đổi

```text
SportHub.sln
backend/SportHub.API/SportHub.API/Program.cs
backend/SportHub.API/SportHub.API/DTOs/Rank/SeasonFinalizeResult.cs
backend/SportHub.API/SportHub.API/Domain/Ranking/SeasonFinalizationPlan.cs
backend/SportHub.API/SportHub.API/Services/Interfaces/IRankSeasonFinalizeService.cs
backend/SportHub.API/SportHub.API/Services/Interfaces/ISeasonMatchCompletionGate.cs
backend/SportHub.API/SportHub.API/Services/RankSeasonFinalizeService.cs
backend/SportHub.API/SportHub.API/Services/UnavailableSeasonMatchCompletionGate.cs
backend/SportHub.API/SportHub.API/Services/RankingServiceCollectionExtensions.cs
backend/SportHub.API.Tests/RankSeasonFinalizeDomainTests.cs
scripts/verify-rank-seasons-phase2.ps1
tests/SportHub.RankSeasons.Phase2.Verify/SportHub.RankSeasons.Phase2.Verify.csproj
tests/SportHub.RankSeasons.Phase2.Verify/Program.cs
tests/SportHub.RankSeasons.Phase2.Verify/DatabaseInspection.cs
tests/SportHub.RankSeasons.Phase2.Verify/FixtureRegistry.cs
tests/SportHub.RankSeasons.Phase2.Verify/FinalizeSuite.cs
tests/SportHub.RankSeasons.Phase2.Verify/ModuleRegression.cs
docs/audits/rank-seasons-phase2-report.md
```

appsettings.json, toàn bộ migrations/model snapshot, Phase 1 entities/configuration và thuật toán Elo/K-factor không thay đổi.
