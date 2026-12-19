# Rank Seasons Phase 3 — Match Integration & Elo Consistency

Ngày kiểm chứng: **2026-11-15**, Asia/Bangkok.

```text
PHASE3_CODE_COMPLETE: YES (phạm vi fail-closed đã được người dùng xác nhận)
MYSQL_TESTED: YES
MATCH_PROVENANCE_VERIFIED: YES
RANKED_RESULT_IDEMPOTENCY_VERIFIED: YES (FIXTURE_POLICY_ONLY)
MATCH_GATE_VERIFIED: YES (CONTROLLED_FIXTURE_CONTRACT; runtime default vẫn từ chối)
FIXTURES_CLEANED: YES
PRODUCTION_FINALIZE_ENABLED: NO
PRODUCTION_RANKED_RESULT_ENABLED: NO
```

Các trạng thái YES về Elo/gate là kết quả thực thi engine bằng policy giới hạn ở fixture, **không phải** xác nhận policy Team Elo production. Người dùng đã chọn: **giữ fail-closed, policy chỉ dành cho fixture**. Team average, phân bổ delta và hòa chưa được chốt; các chức năng production phụ thuộc những quyết định này vẫn BLOCKED, không được tính là PASS.

## 1. Source và bảo toàn dữ liệu

- Giữ nhánh `feat/rank-seasons`; baseline `aa8f1146ecd54dc141f48758b8fd9bbd134877c5` — `feat(rank-seasons): implement transactional season finalization`.
- Working tree ban đầu sạch. Không checkout/reset/rebase, commit, push hoặc merge.
- Không sửa credential, appsettings, EloRatingService/K-factor, migration/designer/model snapshot cũ hoặc schema Team/Booking.
- SDK 10.0.401, EF Core 10.0.11, Oracle MySql.EntityFrameworkCore 10.0.9 hiện có; không đổi/hạ package.
- Không thêm frontend, scheduler, finalize endpoint, auto-finalize hay thông báo.

## 2. Lifecycle baseline đã kiểm tra

| Bước | Source ban đầu | Sau Phase 3 |
| --- | --- | --- |
| Tạo Tournament/đăng ký Team | Chỉ có demo SQL trong GET; chưa có service/API nghiệp vụ tạo giải, approve registration và chốt roster hoàn chỉnh. | Không xây lại Tournament/Team management. Bỏ demo writes trong GET để tránh tạo dữ liệu ngoài ý muốn và SQL legacy sai cột Teams. |
| Tournament roster | DBML/SQL có tournament_team_members nhưng store không tạo/chốt roster thực tế. | Start yêu cầu selected UserIds thuộc snapshot tournament roster đã tồn tại; không lấy TeamMembers hiện hành. |
| Generate bracket | Tạo fixed 8-team single elimination; trước đó DELETE matches/rounds khi gọi lại, không có transaction đầy đủ. | Transaction và Sport lock, quyền hiện tại MANAGE_TOURNAMENTS, đúng 8 registrations APPROVED; từ chối nếu đã có match, không xóa/regenerate lịch sử. |
| Schedule | Có Court/Booking conflict checks; trước đó có thể reset status về SCHEDULED. | Quyền MANAGE_MATCHES, Sport -> Court lock, conditional update chỉ SCHEDULED chưa start/chưa bound season. Booking dependency cũ vẫn cần tích hợp riêng. |
| Start | Chưa có thao tác rõ ràng. | Thêm explicit POST start; không dựa vào scheduled_start_at để tự coi trận đã bắt đầu. |
| Result | UPDATE scores/COMPLETED và advance bracket; chưa Elo/receipt/idempotency/atomic transaction. Endpoint chỉ yêu cầu đăng nhập, fallback user ID 1. | Delegate sang RankedMatchService, permission policy + current DB authorization, transaction result/Elo/audit/advance, conflict khi retry khác score. Bỏ fallback ID 1. |
| Participants/RatingProcessedAt | Chưa được ghi đầy đủ trong luồng result. | Freeze selected participants ở start, chuyển PENDING -> WIN/LOSS một lần; processed marker chỉ ghi sau audit/Elo trong cùng transaction. |

Không tạo hệ thống Match hoặc Elo thứ hai. Các bước tạo/approve Tournament registration còn thiếu được ghi là dependency, không giả định đã có.

## 3. Database thực tế và schema ownership

Preflight mới trên **localhost:3306 / sporthub / MySQL 8.0.46** cho thấy 22 bảng nghiệp vụ EF đều 0 rows, `__EFMigrationsHistory` có đúng 12 migrations. Cả sáu bảng Tournament/Match cần thiết đều chưa tồn tại. Không giả định rỗng từ báo cáo cũ.

Đã áp dụng script versioned:

`docs/database/versions/V003__ranked_match_provenance.sql`

SHA256 khi áp dụng: `557D36A39C39743546FEEC0510FDE846C7DFBE64120F19097BFABB1127F64CDE`.

Script lấy đúng sáu CREATE TABLE canonical từ supplemental hiện có:

```text
tournaments
tournament_rounds
tournament_teams
tournament_team_members
matches
match_participants
```

Không chạy toàn bộ supplemental export, không tạo `teams`/`team_members` trùng. **22 bảng nghiệp vụ EF giữ ownership cũ; 6 bảng trên thuộc supplemental SQL**, không thêm vào AppDbContext. Sau thay đổi có 28 bảng nghiệp vụ + EF history = **29 bảng**. EF vẫn 12 migrations; không ghi history thủ công và không có pending model changes.

`matches` bổ sung:

- `rank_season_id` nullable FK -> RankSeasons.Id, RESTRICT.
- `rank_season_version` nullable: version ACTIVE lúc start.
- `start_roster_count` nullable: số participants đã freeze.
- `started_by` nullable FK -> Users.Id, RESTRICT.
- `rating_policy` varchar(100) nullable: định danh policy thực sự đã xử lý rating.

Match timestamps dùng datetime(6). Không backfill/gán lịch sử cũ vào Season. Sport của Tournament/Season được kiểm tra lại dưới Sport/Season lock trong transaction; FK Season đơn không tự chứng minh cùng Sport.

Đã kiểm tra trên information_schema: năm cột provenance, **21 FK của sáu bảng**, unique receipt `(match_id,user_id)` và hai trigger mới. Trigger:

- `TR_matches_provenance_immutable`: chặn đổi identity, Tournament/round/teams, Season/version, actual_start_at, started_by, roster count sau start; chặn đưa về SCHEDULED và ghi lại result đã COMPLETED.
- `TR_match_participants_immutable`: chặn đổi identity/created_at; chỉ cho cập nhật audit khi row còn PENDING; row đã xử lý không được UPDATE lại.

Snapshot immutable trigger Phase 1 giữ nguyên. Không disable trigger trong implementation/test.

## 4. Khởi tạo và recovery schema

`-InitializeSchema` chỉ tạo schema khi **cả sáu bảng đều absent**. Target guard kiểm tra exact database sporthub và loopback host:3306 trước connection. Nếu đã có business data, mysqldump phải backup thành công trước DDL. Lần chạy thực tế không có business data nên không cần backup dữ liệu; inventory trước/sau và SQL đã review được lưu.

Nếu đã có đủ sáu bảng, tool chỉ verify version columns/FKs/index/triggers. Partial hoặc incompatible installation bị từ chối, không tự ALTER, rename, drop/recreate hay sửa history. MySQL DDL không rollback toàn file; hướng dẫn forward repair/application rollback và fixture recovery nằm trong:

`docs/database/versions/V003__ranked_match_provenance.md`.

Không áp dụng migration EF mới. Không kết nối hoặc thay đổi sporthub_db, sporthub_integrated hay database khác.

## 5. Match Start và provenance

API: `POST /api/matches/{id}/start`, body `{"userIds":[101,102]}` (ví dụ IDs, không phải dữ liệu thật). Yêu cầu JWT permission MANAGE_MATCHES; service kiểm tra lại actor active và permission trong DB hiện tại.

Trình tự: clean unit of work -> đọc SportId định tuyến -> READ COMMITTED -> khóa Sport -> đọc state mới -> chọn/khóa Season ACTIVE nếu ranked -> khóa/đọc Match -> kiểm tra Tournament round/teams -> validate selected roster -> INSERT participants PENDING -> ghi binding/start -> commit.

- Tournament phải ONGOING, Match SCHEDULED chưa actual start/season binding.
- Hai tournament teams khác nhau, thuộc đúng giải và APPROVED; team đúng Sport/ACTIVE; user ACTIVE; roster thỏa ALL_MEMBERS/min/max theo registration snapshot.
- Selected users phải unique, có người ở cả hai phía và thuộc chính tournament_team_members tương ứng. Không tự coi mọi người trong TeamMembers đã thi đấu.
- Ranked phải có Season ACTIVE cùng Sport, actual start nằm trong [StartAt,EndAt), và mỗi selected user đã có UserSportRank của Sport đó. Không tự tạo rank.
- Ghi actual_start_at UTC, SeasonId/version, roster count, actor và IN_PROGRESS. Start lại bị từ chối; trigger bảo vệ binding.
- Unranked không cần Season, không bind Season và không dùng Elo policy.
- Trận đã start trong ACTIVE có thể hoàn tất trong CLOSING. Không start mới ở CLOSING/CLOSED; không dùng lịch dự kiến như bằng chứng đã start.

Bracket DTO bổ sung RankSeasonId và RatingProcessedAt để người đọc phân biệt provenance/processing state.

## 6. Result transaction và Elo policy

Luồng RecordResult cũ được thay bằng delegate vào RankedMatchService; không còn đường UPDATE result không kèm audit/Elo qua store cũ.

1. Sport -> Season -> Match locks; kiểm tra quyền DB hiện tại.
2. Chỉ IN_PROGRESS có actual start/actor/roster đầy đủ; ranked phải đúng Season/Sport ACTIVE hoặc CLOSING, chưa CLOSED, start version/time hợp lệ.
3. Validate score không âm, winner thuộc đúng hai phía và khớp score. Ranked score hòa bị `RankedDrawPolicyUnapproved`; không tự quyết định công thức hòa/tie-break.
4. Đọc frozen MatchParticipants, kiểm tra còn PENDING và không có audit một phần; đối chiếu lại Tournament roster.
5. Khóa từng UserSportRank bằng UserId tăng dần, đọc rating/tier hiện tại. Rank thiếu hoặc tier bất nhất bị từ chối.
6. Gọi IRankedMatchRatingPolicy. Null policy/decision trả `RankedRatingPolicyUnapproved` và rollback; API trả conflict, Match vẫn IN_PROGRESS, không báo thành công giả.
7. Với decision hợp lệ, kiểm tra đúng tập user allocations; checked arithmetic cho rating/counters. Ghi WIN/LOSS, before/change/after và before/after tier trên chính participant rows; cập nhật RankedMatches/Wins/Losses/UpdatedAt của đúng users/Sport.
8. Save rank, ghi COMPLETED/result actor/times/rating_processed_at/policy ID, validate target bracket và advance winner vào đúng slot còn trống của cùng Tournament.
9. Commit một lần. Lỗi ở bất kỳ bước nào rollback cả Match, audit, Elo, counters và bracket. Clear tracker sau rollback; không retry một phần ngầm.

K-factor 32 và expected-score/rounding của EloRatingService giữ nguyên. **Runtime** đăng ký UnapprovedRankedMatchRatingPolicy, không có config flag mở bypass. Policy fixture chỉ tồn tại internal trong verifier, kiểm tra owned Match/user IDs, giới hạn một người mỗi phía, gọi chính EloRatingService; 350 vs 350 cho +16/-16. Không triển khai average team rating hay chia delta cho đội thật.

Unranked vẫn có roster/result/advance atomic, history WIN/LOSS với rating fields null/delta 0; không ghi UserSportRanks hoặc rating_processed_at.

## 7. Receipt và idempotency

Không thêm bảng receipt riêng: MatchParticipants hiện có đủ fields audit, bổ sung quy ước **PENDING là frozen start roster**, WIN/LOSS là receipt đã xử lý. Unique match/user, roster count, Match/result locks và immutable triggers phối hợp bảo vệ.

Hai request result cùng Sport/Match serialize bằng DB locks. Sau commit, request còn lại đọc COMPLETED:

- Cùng scores/winner, đầy đủ receipt: `AlreadyProcessed`, không ghi Elo/history/advance lại.
- Khác scores/winner: conflict.
- Thiếu hoặc mâu thuẫn receipt: HistoryConflict; không cố xử lý tiếp.

Không dùng INSERT IGNORE, upsert, REPLACE hoặc marker check-then-write không khóa. RatingProcessedAt một mình không phải bằng chứng hoàn tất.

## 8. Mọi đường ghi Rank và lock ordering

Chuẩn chung: **Sport -> Season -> Match -> từng rank theo UserId tăng dần -> history writes**; giữ khóa đến commit. Multi-Sport tương lai khóa SportId tăng dần.

| Writer | Bảo vệ sau Phase 3 |
| --- | --- |
| ApplyEloChangeAsync | Repository mở transaction/khóa Sport. Khi Sport có bất kỳ RankSeason nào, manual delta bị chặn hoàn toàn vì thiếu Match provenance. Sport chưa có Season giữ behavior legacy nhưng vẫn lấy Sport lock. |
| CreateUserSportRankAsync | Cùng khóa Sport; nếu Sport đã có seasons thì chỉ đăng ký ở ACTIVE. CLOSING/CLOSED/không có mùa ACTIVE đều conflict. |
| Match result | Transaction, Sport/Season/Match locks và rank rows tăng UserId; chỉ receipt-backed allocation có policy hợp lệ. |
| Finalize Phase 2 | Giữ Sport/Season locks; bổ sung khóa từng rank UserId tăng dần trước plan/snapshot/reset. Công thức/domain/reset lifecycle không đổi. |

Đã tìm các assignments RatingPoints/ApplyEloChange trong backend: chỉ còn entity method được live rank service gọi, Match result và SeasonFinalizationPlan qua finalize có khóa. Repository Add/Save vẫn là persistence API nội bộ; writer mới phải tuân thủ contract này. Privileged raw SQL không được xem như một writer đã được hệ thống chứng minh.

Rank writer yêu cầu clean DbContext, không nhận ambient transaction để vô tình SaveChanges thao tác ngoài finalize barrier. Regression smoke Phase 2 được cập nhật để **assert contract mới từ chối ambient manual Elo**, thay vì kỳ vọng đường ghi legacy vượt barrier; không bỏ test hoặc sửa expected Elo để che lỗi.

## 9. Match evidence completion gate

Thêm concrete `MatchEvidenceCompletionGate`, chỉ đọc trong transaction đang giữ Sport lock. Gate kiểm tra:

- Season đang CLOSING, Sport/version đúng request sau khóa.
- Không có ranked Match cùng Sport đã start/completed, có result/processed marker hoặc participant rows nhưng thiếu SeasonId. Legacy/partial provenance chặn gate, không tự gán vào mùa.
- Phải có ít nhất một Match có positive provenance; query zero không được coi là ready.
- Tất cả Match attached đúng Sport/Season, ranked, start time/version hợp lệ và COMPLETED; không pending/unprocessed.
- Roster count/identity/result, scores/winner, recorded/start/end/processed actor/time fields, rating before/change/after/tier đều đầy đủ/nhất quán.
- Policy ID khớp và recompute policy decision đúng từng receipt.
- Current rank counters khớp số receipt WIN/LOSS/DRAW; liên tục before/after qua chuỗi receipt, rating/tier cuối khớp rank hiện hành. Rank legacy có counters không được giải thích bị chặn, không tự reset/reclassify.

**Không thay runtime default gate**: DI vẫn UnavailableSeasonMatchCompletionGate. Chưa có policy đội được phê duyệt, bootstrap season provenance/registration đầy đủ và vận hành roster/result thật chưa được kiểm chứng toàn bộ. Không thêm API/scheduler finalize. Concrete evidence gate chỉ được kiểm chứng cùng fixture policy; không tuyên bố đã mở finalize production.

## 10. Kiểm thử MySQL A–Q

Run đầy đủ cuối: `.local-database/rank-seasons-phase3/20261115-141435_12292954c4324c50a74ea5e59b93c8f8/results.json`.

| Nhóm | Kết quả |
| --- | --- |
| A | PASS: explicit ranked start bind đúng ACTIVE Season/version/actual start/actor và 2 selected participants. |
| B | PASS: CLOSING/CLOSED không nhận start mới; start lại không đổi season, SQL đổi binding bị trigger 1644. |
| C | PASS: unranked start/result không cần policy/Season, ratings giữ nguyên, processed marker null. |
| D | PASS_FIXTURE_POLICY: start ACTIVE, finish CLOSING thành công. |
| E | PASS: Match thuộc CLOSED không ghi Elo; ratings giữ nguyên. |
| F | PASS_FIXTURE_POLICY: +16/-16, đúng users/counters/history, không cộng cho TeamMember ngoài tournament roster. |
| G | PASS_FIXTURE_POLICY: hai DbContext result đồng thời -> đúng một Processed, một AlreadyProcessed, không double Elo. |
| H | PASS_FIXTURE_POLICY: retry sau commit không đổi ratings/receipts; score khác conflict. |
| I | PASS_FIXTURE_POLICY: inject fault **sau SQL advance bracket**; Match IN_PROGRESS, marker null, history PENDING và rank ban đầu được phục hồi. Retry hợp lệ advance đúng winner. |
| J | PASS: user là TeamMember hiện tại nhưng không có tournament roster bị từ chối; thiếu permission bị từ chối. |
| K | PASS: Season sai Sport, thiếu provenance và legacy started Match bị từ chối; không backfill lịch sử. |
| L | PASS: pending/unprocessed match, receipt thiếu và processed marker mồ côi đều không qua gate. |
| M | PASS_FIXTURE_POLICY: gate chỉ ready sau đầy đủ audit/counters/chuỗi rating; sai RankedMatches dù chỉ +1 cũng chặn. **Production policy/gate activation BLOCKED theo lựa chọn người dùng.** |
| N | PASS: Football rank không đổi; Sport khác vẫn lấy được lock khi một Sport đang bị finalize giữ khóa. |
| O | PASS: writer DbContext riêng khởi động trong lúc finalize giữ Sport lock; sau commit bị barrier từ chối, không sửa next-season ratings. Registration sau CLOSED bị từ chối. |
| P | PASS_FIXTURE_POLICY: evidence gate -> Phase 2 snapshot/reset -> CLOSED; retry AlreadyFinalized, 366/334/900 -> 183/167/450 đúng một lần. |
| Q | PASS smoke: bracket đọc được schema mới; runtime store không báo ranked success khi policy chưa approved; Auth/User/Sport/Team/Venue/Support regression qua suite Phase 2. Không coi đây là toàn bộ Tournament/Booking HTTP E2E. |

Runner nhóm A–Q thành **7 cases: 7 passed, 0 failed**, gồm positive và negative assertions. Không dùng InMemory làm bằng chứng locking/transaction/FK/receipt. Các test positive Elo/gate dùng **baseline counters=0 được verifier sở hữu**, không giả định dữ liệu legacy thật có provenance.

## 11. Build và regression

- Official `dotnet restore SportHub.sln`: thành công.
- Release solution build: **0 warnings, 0 errors**.
- Backend xUnit: **134 passed, 0 failed, 1 skipped / 135 cases**; gồm Phase 1, Phase 2 và 8 cases Phase 3 mới cho permission/default-policy/season barriers.
- MySQL Phase 3: **7/7 cases pass** như trên.
- MySQL Phase 2 regression: **7/7 cases pass**, gồm concurrent finalize, rollback, 65 users, negative/int boundaries và module smoke.
- Phase 2 evidence cuối: `.local-database/rank-seasons-phase2/20261115-141447_597eacacc10c4a4183987f0caa98e706/results.json`.
- EF tooling: không pending model changes, 12 migration IDs không đổi.
- Một legacy module MySQL test bị SKIP vì cần database riêng; không ghi là pass. Không chạy destructive runner sporthub_audit_*. Wrapper từ chối SPORTHUB_TEST_MYSQL để tránh bật test database ngoài phạm vi.
- Lỗi fixture required CreatedAt và lỗi mở connection repository phát hiện lúc đầu đã sửa; các run thất bại vẫn cleanup. Một run gặp UnauthorizedAccessException khi ghi journal; thêm retry filesystem ngắn có giới hạn, lỗi kéo dài vẫn abort transaction. Run cuối pass đầy đủ; không dùng DLL cũ để suy ra thành công.

## 12. Fixture registry và cleanup

Prefix run cuối: **`rs_p3_9112b8c769b4497fa4e29928b7fcb974`**.

| Nhóm fixture | Số lượng đã journal |
| --- | --- |
| Users / Sports / RankSeasons / UserSportRanks | 33 / 22 / 22 / 66 |
| Teams / TeamMembers | 22 / 33 |
| Tournaments / TournamentRounds | 11 / 11 |
| TournamentTeams / TournamentTeamMembers | 22 / 22 |
| Matches | 13 IDs, gồm một INSERT marker bất thường được rollback; 12 rows đã commit tạm trước cleanup. |
| MatchParticipants | 16 |
| UserSeasonRankResults | 6 |
| Permission / Roles / RolePermissions / UserRoles | 1 / 11 / 11 / 11 |

Ví dụ IDs: Tournaments 65..75, tournament roster IDs 129..150, Matches 72..84 (có row rollback), Participants 93..108, Teams 134..155. **Toàn bộ IDs và tên sở hữu** nằm trong `fixtures.json` và `parents.json` của run; không dựa vào khoảng ID để xóa.

Journal ghi allocated IDs trước commit, dùng `.next` rồi replace; bounded retries cho file lock tạm thời. Recovery đọc registry được giới hạn trong workspace Phase 3. Rows participants/snapshots được discovery lại qua owned Match/Season và owned User IDs nếu client mất kết quả commit.

Trước xóa, verifier xác minh table allowlist, IDs dương, parent user/sport/season identity, ownership FK chains và mọi incoming FK. Unknown dependency khiến cleanup abort trước khi xóa related fixture. Sau đó xóa exact participant IDs -> Match graph từ node không còn incoming next_match reference -> tournament roster/registration/round/tournament -> team members/teams -> private role joins/roles/permission -> base snapshots/ranks/seasons/sports/users.

Không TRUNCATE, DROP, reset AUTO_INCREMENT hoặc xóa theo SportId chung. Permission MANAGE_MATCHES nếu đã có thì chỉ reuse read-only; chỉ xóa permission do fixture tạo và khi không có dependency ngoài registry.

Đã cleanup thành công **mọi run**, kể cả run thất bại; toàn bộ **28 bảng nghiệp vụ hiện 0 rows**, history 12 rows giữ nguyên, cả ba protective triggers (Phase 1 + Phase 3) còn tồn tại. Phase 2 regression dùng prefix rs_p2_ riêng của test cũ, cũng cleanup toàn bộ.

InspectOnly và recovery idempotent đã chạy thành công. Recovery được kiểm tra trên registry sạch; không tuyên bố đã mô phỏng kill tiến trình giữa commit. Full run results được giữ riêng, không bị recovery report ghi đè.

## 13. Lệnh kiểm chứng và vận hành

```powershell
# Chỉ dùng khi sáu supplemental tables đều absent; có preflight/backup guard:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase3.ps1 -InitializeSchema

# Build + xUnit + MySQL Phase 3 + Phase 2 regression + model check:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase3.ps1

# Chỉ đọc schema/inventory, không fixture writes/DDL:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase3.ps1 -InspectOnly

# Exact-ID cleanup/recovery, không chạy finalize:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase3.ps1 -RecoverRegistryFile '.local-database/rank-seasons-phase3/<run>/fixtures.json'
```

Log cuối: `.local-database/rank-seasons-phase3/validation-20261115-211426-101.log`. Artifacts nằm trong `.local-database` được Git ignore, không có connection string/password/JWT token được in ra log. Inspect/recovery có 0 test cases và ghi MysqlTested=false cho chính mode đó; không nhầm với full suite đã pass.

## 14. Quyết định còn thiếu và phạm vi Phase 4

1. Chốt Team Elo: average/weighted aggregation, người thực sự thi đấu/substitution, cách phân bổ delta, hòa/tie-break/forfeit, rating limits và policy versioning. Không mở runtime bằng fixture single-player policy.
2. Hoàn thiện Tournament creation/registration/approve và roster-capture/mutation flow; mọi writer phải cùng Sport barrier. Quy định roster rút/chuyển đội hoặc account/team bị khóa sau khi trận đã hoàn tất. Candidate gate hiện kiểm tra eligibility hiện tại nên có thể từ chối bảo thủ khi các điều kiện này đổi.
3. Chốt bootstrap/enrollment cho season đầu và legacy rank counters, không tự gán lịch sử cũ. Legacy counters không khớp receipts bị gate chặn; cần migration nghiệp vụ có bằng chứng, không reset để vượt gate.
4. Receipt chain hiện sắp theo rating_processed_at rồi MatchId. Cần kiểm chứng tải thực tế/clock ordering và cân nhắc sequence transaction theo Sport khi có nhiều kết quả cùng timestamp; trường hợp không giải thích được phải fail-closed. Chưa benchmark throughput hoặc chứng minh tất cả lịch sử legacy.
5. Schema adopter cho installations đã có supplemental/partial schema cần review/backup/forward repair riêng. Không mở rộng V003 bằng replay mù hoặc chỉnh EF history.
6. Booking supplemental tables chưa được tạo; scheduling integration còn dependency Booking cũ và chưa được xác minh đầy đủ HTTP E2E. Không tạo thêm bảng Booking chỉ để làm test Match pass.
7. Lấy khóa rank từng UserId tăng dần ưu tiên correctness, có chi phí nhiều round trips. Cần load testing trước production.
8. Chỉ thay runtime default gate sau khi policy và mọi đường ghi Match/rank/roster được kiểm chứng thực tế. Không thêm endpoint/scheduler finalize trong Phase 3. Privileged SQL có thể xóa/giả mạo dữ liệu; triggers không thay thế ownership, authorization và provenance validation.

## 15. Files thay đổi

```text
SportHub.sln
backend/SportHub.API/SportHub.API/Controllers/TournamentBracketController.cs
backend/SportHub.API/SportHub.API/DTOs/TournamentDtos.cs
backend/SportHub.API/SportHub.API/DTOs/Rank/MatchIntegrationResult.cs
backend/SportHub.API/SportHub.API/Repositories/Interfaces/IUserSportRankRepository.cs
backend/SportHub.API/SportHub.API/Repositories/UserSportRankRepository.cs
backend/SportHub.API/SportHub.API/Repositories/MatchIntegrationRepository.cs
backend/SportHub.API/SportHub.API/Services/UserSportRankService.cs
backend/SportHub.API/SportHub.API/Services/TournamentBracketStore.cs
backend/SportHub.API/SportHub.API/Services/RankedMatchService.cs
backend/SportHub.API/SportHub.API/Services/MatchEvidenceCompletionGate.cs
backend/SportHub.API/SportHub.API/Services/UnapprovedRankedMatchRatingPolicy.cs
backend/SportHub.API/SportHub.API/Services/Interfaces/IRankedMatchRatingPolicy.cs
backend/SportHub.API/SportHub.API/Services/RankingServiceCollectionExtensions.cs
backend/SportHub.API/SportHub.API/Services/RankSeasonFinalizeService.cs
backend/SportHub.API.Tests/RankedMatchDomainTests.cs
tests/SportHub.RankSeasons.Phase2.Verify/FixtureRegistry.cs
tests/SportHub.RankSeasons.Phase2.Verify/ModuleRegression.cs
tests/SportHub.RankSeasons.Phase3.Verify/SportHub.RankSeasons.Phase3.Verify.csproj
tests/SportHub.RankSeasons.Phase3.Verify/Program.cs
tests/SportHub.RankSeasons.Phase3.Verify/SupplementalSchema.cs
tests/SportHub.RankSeasons.Phase3.Verify/MatchFixtures.cs
tests/SportHub.RankSeasons.Phase3.Verify/MatchSuite.cs
scripts/verify-rank-seasons-phase3.ps1
docs/database/versions/V003__ranked_match_provenance.sql
docs/database/versions/V003__ranked_match_provenance.md
docs/audits/rank-seasons-phase3-report.md
```
