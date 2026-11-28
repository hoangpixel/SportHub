# Rank Seasons Phase 4 — Team Elo V1 & Tournament Registration

Ngày bàn giao: **2026-11-15**, Asia/Bangkok. Triển khai và kiểm chứng trực tiếp trên workspace.

~~~text
PHASE4_CODE_COMPLETE: YES
MYSQL_TESTED: YES
TEAM_ELO_V1_VERIFIED: YES
DRAW_VERIFIED: YES
FORFEIT_VERIFIED: YES
TOURNAMENT_REGISTRATION_VERIFIED: YES
ROSTER_FREEZE_VERIFIED: YES
RANKED_RESULT_RUNTIME_ENABLED: YES
MATCH_GATE_VERIFIED: YES (controlled fixtures; chưa phải production enrollment proof)
PRODUCTION_FINALIZE_ENABLED: NO
FIXTURES_CLEANED: YES
~~~

Team Elo V1 được bật trong DI và đường tương thích TournamentBracketStore sau kiểm chứng. Runtime finalize tiếp tục dùng **UnavailableSeasonMatchCompletionGate**. Không có finalize endpoint, scheduler, auto-finalize hoặc frontend mới.

## 1. Source và phạm vi

Baseline nhánh **feat/rank-seasons**, commit **a60d517e5072af9f857073035623fb29ea5d7634**. Working tree ban đầu sạch. Không commit/push/merge/rebase/reset; không sửa credential/appsettings, package versions, EF migration/designer/model snapshot Phase 1–3.

Giữ lại RankedMatchService, MatchIntegrationRepository, TournamentBracketStore, RankSeasonWriteLock và finalize service. Không tạo engine Elo/Match thứ hai. EloRatingService hiện hữu được mở rộng bằng overload outcome; caller bool cũ vẫn tương thích.

## 2. Team Elo V1

Policy bất biến theo phiên bản: **TEAM_ELO_AVG_FULL_DELTA_V1**.

- Lấy rating hiện hành của đúng selected MatchParticipants, khóa UserSportRanks theo UserId tăng dần khi xử lý result.
- Trung bình mỗi phía dùng decimal accumulation/division rồi chuyển double cho EloRatingService; không làm tròn trước.
- Giữ expected score cũ, K=32 và MidpointRounding.AwayFromZero.
- Actual score: thắng 1, thua 0, hòa 0.5.
- Mỗi người nhận **nguyên delta phía mình**. Không chia delta và không normalize tổng điểm.
- Chỉ selected players tăng RankedMatches và đúng một counter Wins/Losses/Draws. Dự bị không nằm trong vòng cập nhật.
- Không clamp Elo âm. Rating và counters dùng checked arithmetic; overflow rollback toàn transaction.

MySQL đã kiểm chứng 2v2 và 2v3 cùng rating trung bình 350: mỗi người phía thắng +16, phía thua -16. Tổng delta 2v3 là -16, đúng quyết định đã duyệt. Người ngoài selected roster giữ rating. Rating -10 có thể thành -26. Rating/counter int overflow không để lại receipt hoặc result một phần. Unit tests kiểm tra mean có phần lẻ, tổng vượt int, công thức/rounding và bool callers.

## 3. Draw và administrative results

| Result được lưu | Rating outcome | Participants / counters | Advancement |
| --- | --- | --- | --- |
| NORMAL_WIN_LOSS | TeamAWin / TeamBWin | WIN/LOSS, Elo và counters bình thường | Winner từ score |
| DRAW_WITH_TIEBREAK | Draw | DRAW, RankedMatches+1, Draws+1 | Tie-break winner riêng |
| WALKOVER | NULL | Không tạo participants, không Elo/counters/Season binding | Đội đối diện forfeiting team |
| FORFEIT | NULL | FORFEIT, before=after, delta=0, tier không đổi; không counters | Đội đối diện forfeiting team |

V1 chỉ hỗ trợ Single Elimination. Theo câu trả lời người dùng, **mọi trận hòa, kể cả chung kết**, cần tie-break winner/type do MANAGE_MATCHES xác nhận. Lưu winner/type/actor/time riêng; Elo vẫn DRAW. Không có NORMAL_DRAW không tie-break trong loại bracket được hỗ trợ. Thiếu quyết định trả TieBreakRequired, không complete/advance.

WALKOVER chỉ trước Start, với hai approved frozen roster hợp lệ, reason/actor/time. FORFEIT chỉ sau Start, giữ Season/version/selected participants. Administrative request chứa score bị từ chối; lưu score NULL, không dựng tỷ số 3–0. Receipt ranked FORFEIT dùng rating hiện hành được khóa nhưng không cập nhật rank hoặc UpdatedAt.

Administrative audit dùng **ADMIN_NO_RATING_V1** và result_audited_at; rating_processed_at luôn NULL. Normal ranked result chỉ ghi rating_processed_at cùng audit hoàn tất. Result kind, policy, scores, actor/time và tie-break đã commit không được sửa lại qua API hoặc UPDATE bị trigger bảo vệ.

## 4. Tournament lifecycle và registration

Luồng hợp lệ: **DRAFT → REGISTRATION_OPEN → REGISTRATION_CLOSED → ONGOING → COMPLETED**.

MANAGE_TOURNAMENTS tạo/sửa DRAFT, chuyển trạng thái, approve/reject. Sport phải ACTIVE, ngày hợp lệ; chỉ fixed 8-team SINGLE_ELIMINATION. Ngày nghiệp vụ dùng UTC+7; audit timestamps UTC, microsecond precision. Không sinh demo trong GET. Generate bracket chỉ ở REGISTRATION_CLOSED, đúng tám đội APPROVED, không có bracket trước đó. ONGOING cần đúng bảy matches và ngày thi đấu hợp lệ. COMPLETED kiểm tra toàn bộ bảy result audits bằng policy V1.

Owner có REGISTER_TOURNAMENT hoặc manager có MANAGE_TOURNAMENTS mới gửi/sửa đề cử. DB kiểm tra owner hiện hành dưới Team lock, active actor/quyền hiện hành, team ACTIVE/cùng Sport và cửa sổ đăng ký. Đăng ký tạo **PENDING**, không tự duyệt. Duplicate cùng Team/Tournament bị chặn.

Approval khóa Sport/Tournament/Team, kiểm tra capacity, active accepted TeamMembers và active users, rank của Sport nếu ranked, rồi snapshot rating/tier và freeze roster. Pending invitation/status không được coi là accepted membership. Manager có API list registrations và đọc chi tiết đề cử/snapshot để review.

## 5. Roster freeze và một người — một đội

Đề cử ở tournament_roster_nominations, khác tournament_team_members đã freeze. Approval ghi reviewed_by/at, frozen_at, count và SHA256 danh sách UserId/rating/tier được sắp thứ tự.

Database unique **(tournament_id,user_id)** chặn một người đại diện hai đội trong một giải. Composite FK **(tournament_team_id,tournament_id)** buộc roster khớp đúng parent registration. Không thêm unique (UserId,SportId) vào TeamMembers. Đã kiểm chứng cùng user thuộc hai Team cùng Sport: hai approval đồng thời chỉ một bên thành công; user vẫn đăng ký được giải khác của cùng Sport.

Approved roster không có amendment API. Companion triggers chặn UPDATE frozen roster và approved registration; insert roster chỉ trong PENDING approval. Hash/count phát hiện thiếu hoặc thay roster. Trigger không cấm privileged DELETE: test xóa trong transaction rồi kiểm chứng evidence thất bại và rollback, không tuyên bố bất biến trước DBA.

Match Start chỉ chọn người thuộc frozen approved roster, kiểm tra active account/team/accepted membership lúc Start và đóng băng selected participants. Team row locks phối hợp với TeamRepository; shared User locks serialize thay đổi account status tại freeze/start. Sau Start, result và gate dùng roster lịch sử/hash, không loại người đã rời Team hoặc account chuyển inactive. Không substitution giữa trận.

## 6. API

| Method/path | Quyền JWT và kiểm tra DB | Nội dung |
| --- | --- | --- |
| POST /api/tournaments | MANAGE_TOURNAMENTS | Tạo DRAFT |
| PUT /api/tournaments/{id} | MANAGE_TOURNAMENTS | Sửa DRAFT |
| POST /api/tournaments/{id}/status | MANAGE_TOURNAMENTS | Chuyển lifecycle |
| POST /api/tournaments/{id}/registrations | REGISTER_TOURNAMENT owner hoặc manager | Gửi team + userIds |
| PUT /api/tournaments/{id}/registrations/{registrationId}/roster | Owner đúng quyền hoặc manager | Thay đề cử PENDING |
| POST /api/tournaments/{id}/registrations/{registrationId}/review | MANAGE_TOURNAMENTS | approve=true/false |
| GET /api/tournaments/{id}/registrations | MANAGE_TOURNAMENTS | Danh sách để review |
| GET /api/tournaments/{id}/registrations/{registrationId} | Owner đúng quyền hoặc manager | Đề cử, frozen snapshots và audit |
| POST /api/tournaments/{id}/bracket/generate | MANAGE_TOURNAMENTS | Bracket tám đội |
| POST /api/matches/{id}/start | MANAGE_MATCHES | userIds selected |
| POST /api/matches/{id}/result | MANAGE_MATCHES | Normal/draw/admin result |
| PUT /api/matches/{id}/schedule | MANAGE_MATCHES | Giữ guard Phase 3 |

Ví dụ body result, IDs chỉ minh họa:

~~~json
{"team1Score":2,"team2Score":1}
~~~

~~~json
{"team1Score":1,"team2Score":1,"tieBreakWinnerTeamId":42,"tieBreakType":"PENALTIES"}
~~~

~~~json
{"kind":"FORFEIT","forfeitingTeamId":43,"reason":"Đội xác nhận bỏ cuộc"}
~~~

WALKOVER dùng cùng body administrative với kind=WALKOVER. Input kind NORMAL (mặc định) được phân loại từ score; không gửi DRAW_WITH_TIEBREAK như input kind. Bracket GET trả score nullable, classification, policy, outcome và tie-break audit.

## 7. Transaction, Season và idempotency

Ranked processing giữ thứ tự **Sport → Season → Match → Rank rows theo UserId → Receipt**; eligibility locks nằm trước rank writes. Đọc lại routing/provenance dưới transaction READ COMMITTED, không tin state đã đọc ngoài lock. Các request cùng Sport được serialize giữa registration/match/finalize/rank writers.

Start chỉ bind ACTIVE, đúng interval/version. CLOSING từ chối trận ranked mới; trận đã start đúng ACTIVE vẫn complete trong CLOSING. CLOSED chặn ranked processing mới. Retry đã commit có thể trả AlreadyProcessed mà không ghi lại.

Một transaction gồm participant audit, rank update, result/audit marker và bracket advance. Retry cùng semantic result không cộng điểm lại; khác scores, kind, winner, tie-break hoặc reason/team administrative trả ResultConflict. Giữ actor/time lần đầu. Đường result tương thích cũ delegate cùng service; xóa repository completion writer cũ thiếu classification.

Fault injection **sau khi ghi next bracket slot** đã kiểm chứng rollback NORMAL, DRAW, FORFEIT và WALKOVER: result markers, scores/classification, participant audit, Elo/counters và advancement cùng quay về trạng thái trước đó.

## 8. Match completion gate và blocker finalize

MatchEvidenceCompletionGate kiểm tra policy version, rating math/tier, outcome/DRAW/tie-break audit, frozen roster, Season provenance và receipt chain. FORFEIT được đối soát no-rating riêng, không tính vào ranked counters. Unbound WALKOVER chỉ được chấp nhận với audit hợp lệ; mọi unbound legacy match khác vẫn chặn. Zero bound matches không là bằng chứng hoàn thành.

Controlled fixtures chứng minh gate nhận normal/DRAW/FORFEIT hợp lệ và từ chối missing/tampered evidence, unprocessed/legacy/wrong-Sport matches, roster thiếu và counters legacy không khớp.

**PRODUCTION_FINALIZE_ENABLED=NO**: chưa có enrollment ledger/initial rating và counter baseline theo từng Season để chứng minh toàn bộ imported/live ranks thuộc mùa nào. Tournament registration mới chỉ chứng minh roster, không thay thế Season enrollment. Không backfill hoặc reset legacy để làm gate pass. Runtime DI giữ UnavailableSeasonMatchCompletionGate, test xác nhận điều này. Booking integration cũ vẫn ngoài Phase 4; schedule tiếp tục fail-closed khi dependency chưa xác minh.

## 9. Schema MySQL thực tế

Target xác minh: **localhost:3306/sporthub, MySQL 8.0.46**. Trước V004: 28 business tables đều 0 rows, 12 EF history rows. Áp dụng đúng V004, không replay V003; không có business data nên nhánh backup dữ liệu không cần chạy. Backup-on-populated-schema là guard đã viết, chưa mô phỏng backup populated DB trong đợt này.

Versioned SQL: [V004__team_elo_registration.sql](../database/versions/V004__team_elo_registration.sql).

SHA256 khi áp dụng: **C6C7CEBA17D54728CB1931C8BC57751A615BC1514B6D316D7A33EDA7DCA0C80B**.

Sau V004: 22 EF + 7 supplemental = **29 business tables**, cộng history là 30 tables; vẫn **12 EF migrations**, không pending model changes. 27 FK ở sáu bảng cũ + 3 FK ở bảng đề cử. Giữ nguyên trigger Phase 1 và hai trigger V003; thêm sáu companion triggers. Verifier so sánh trigger bodies với SQL versioned, kiểm tra unique/composite FK, types/precision và lưu SHOW CREATE TABLE.

Chỉ population lineage tournament_id từ parent hiện hữu; không dựng approval/freeze cho legacy, không gán Season vào match cũ. Partial/incompatible V004 từ chối; không DROP/recreate/history edits. Hướng dẫn init, compatibility, backup và forward recovery: [V004 guide](../database/versions/V004__team_elo_registration.md).

## 10. Kết quả kiểm chứng

Lệnh đầy đủ đã chạy thành công:

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase4.ps1
~~~

| Nhóm MySQL Phase 4 | Check assertions đã đếm | Kết quả |
| --- | ---: | --- |
| A — 2v2/2v3/current selected/reserves/negative/int rating & counter overflow | 39 | PASS |
| B — Equal/unequal DRAW, tie-break riêng, chung kết thật, counters | 30 | PASS |
| C — WALKOVER/FORFEIT, fake-score rejection, concurrent retry, no-rating gate | 21 | PASS |
| D — Owner flow, review/reject, Sport/duplicate guards, overlapping/capacity races, DB uniqueness | 11 | PASS |
| E — Freeze, pending/rankless/inactive refusal, historical roster, tamper detection | 10 | PASS |
| F — Result/start/closing races, legacy counters, bốn kiểu rollback | 30 | PASS |
| G — Permission/lifecycle/current active actor/runtime compatibility/finalize lock | 17 | PASS |
| **Tổng** | **158** | **7/7 PASS** |

158 là số lần Check và expected business-rejection assertions được instrument, gồm bootstrap assertions. Các exception expectations SQL FK/unique/immutable-trigger và fault injection còn được kiểm tra riêng trong từng case; không cộng ước lượng chúng vào con số trên. Mỗi case và số assertion được lưu results.json.

- Release solution build: **0 warnings, 0 errors**.
- Backend xUnit: **152 passed, 1 skipped**, 0 failed (153 cases). Skip là Module2MySqlTests legacy, không bật external DB qua SPORTHUB_TEST_MYSQL.
- Phase 3 MySQL regression: **7/7 PASS**, fixture policy cũ vẫn tách riêng; negative unapproved-policy test inject tường minh, DRAW thiếu tie-break theo contract mới.
- Phase 2 MySQL regression: **7/7 PASS**, gồm Auth/User/Sport/Team/Invitations/Venue/Support smoke trong rollback transaction.
- Phase 1 domain/model tests nằm trong backend suite; migration chain/trigger được preflight kiểm tra. Không chạy lại standalone Phase 1 fixture runner cũ (runner đó không có registry before-commit như Phase 4).
- EF has-pending-model-changes: **không có thay đổi**. git diff --check sạch.

Security được kiểm chứng bằng permission metadata ở controller và thao tác service trên DB thật với actor/owner/quyền/trạng thái hiện hành, không thêm quyền vào tài khoản thật. Đợt này không khởi động HTTP server/mint JWT cho một end-to-end authentication roundtrip; dùng JWT pipeline hiện hữu, không sửa authentication behavior.

## 11. Evidence và cleanup

Full run log:

.local-database/rank-seasons-phase4/validation-20261115-221145-582.log

Evidence run Phase 4:

.local-database/rank-seasons-phase4/20261115-151155_b1ed827e464643b58fab474cbfcba54c/

Có results.json (before/after inventory, cases/assertions, failures), verified-supplemental-schema.sql, fixtures.json và parents.json. Fixture prefix **rs_p4_3febedbd1f6c466eafbe993c551d04bc**.

Registry ghi 294 Users, 42 Sports, 42 RankSeasons, 588 rank IDs (một rank được xóa có chủ đích trong rankless negative test), 22 Tournaments (IDs 158–179), 170 registrations, 247 frozen roster rows, 279 nominations, 126 Matches (447–572) và 59 selected participants; cùng các Team/member/permission/role IDs sở hữu riêng.

Parent và raw fixture IDs được journal trước commit. Verification-only TransactionCommitting interceptor ghi IDs do production services sinh trước commit, không thêm test hook vào runtime. Cleanup kiểm tra mọi incoming FK, kể cả composite key theo referenced column thực tế; chỉ xóa exact IDs đã đối chiếu ownership, đúng thứ tự FK. Unknown dependency abort, không mặc định nhận ownership từ một Sport chung.

Tất cả 29 business tables trở lại **0 rows**, history vẫn 12 rows. Không truncate/drop/reset AUTO_INCREMENT. Fixture cleanup và RecoverRegistryFile idempotent với registry đã sạch đều đã chạy thành công; recovery log:

.local-database/rank-seasons-phase4/validation-20261115-221401-307.log

Evidence hồi quy:

- Phase 3: .local-database/rank-seasons-phase3/20261115-151231_1da12c59cf6343bb91b6a81b5eda2c71/results.json
- Phase 2: .local-database/rank-seasons-phase2/20261115-151243_b310f6b3393340ff8820aba8d07bd1bb/results.json

Các log/registry/backup giữ untracked theo cấu hình repository.

## 12. File changes và giới hạn còn lại

Runtime: EloOutcome/TeamEloPolicyV1 và overload Elo hiện hữu; MatchResultCommand và result DTOs; TournamentRegistrationController/Service/DTOs; TournamentRosterIntegrity; MatchIntegrationRepository/RankedMatchService/MatchEvidenceCompletionGate; TournamentBracketStore/Controller; DI và authorization policy Program.

Database/docs: V004 SQL + hướng dẫn triển khai, DBML supplemental fields/relations và báo cáo này. Không đổi schema EF/TeamMembers hoặc các migration cũ.

Verification: TeamEloPolicyV1Tests; explicit-unapproved unit test; Phase 4 project (suite/schema/pre-commit journal/runner), solution entry và script bốn chế độ; Phase 2–3 fixture/recovery và V004-aware regression compatibility.

Giới hạn được giữ: chỉ tám đội Single Elimination, không roster amendment/substitution, không scheduler/frontend/payment/notifications/Booking mới. Production finalize tiếp tục khóa vì enrollment/legacy baseline chưa được chứng minh. Muốn đổi Team Elo sau này phải dùng policy version mới và lưu receipt đúng phiên bản, không sửa âm thầm V1.
