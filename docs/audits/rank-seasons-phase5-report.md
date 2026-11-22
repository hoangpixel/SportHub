# Rank Seasons Phase 5 — Season Enrollment & Initial Rank Baseline

Ngày kiểm chứng: **2026-11-16**, Asia/Bangkok.

~~~text
PHASE5_CODE_COMPLETE: YES
MYSQL_TESTED: YES
ENROLLMENT_VERIFIED: YES
BASELINE_VERIFIED: YES
ELO_PROVENANCE_VERIFIED: YES
FINALIZE_IDEMPOTENCY_VERIFIED: YES
FIXTURES_CLEANED: YES
PRODUCTION_FINALIZE_ENABLED: NO
~~~

Các kết quả finalize là kiểm chứng engine/candidate gate bằng fixtures có provenance. Runtime vẫn dùng **UnavailableSeasonMatchCompletionGate**. Không thêm endpoint finalize, scheduler, auto-finalize, config bypass hoặc frontend.

## 1. Baseline source và phạm vi

Nhánh **feat/rank-seasons**, baseline commit **1398470e01d48a104d7829cc7d066bf4bc107cce**; working tree ban đầu sạch. Không commit/push/merge/rebase/reset; không sửa credential/appsettings, package versions hoặc migration Phase 1–4 đã áp dụng.

Mở rộng engine và repository hiện có. TeamEloPolicyV1, tournament registration/frozen roster và các loại result Phase 4 được giữ nguyên. Enrollment là provenance của Season, không phải Tournament Registration.

## 2. Enrollment schema

EF entity **UserSeasonEnrollments** lưu:

- Id, SeasonId, SportId, UserId, UserSportRankId, ActivationVersion.
- InitialRating, InitialRankTier.
- BaselineRankedMatches, BaselineWins, BaselineLosses, BaselineDraws.
- EnrollmentSource, EnrolledAt, CreatedAt (UTC datetime(6)).

Unique **(SeasonId,UserId)**. Ba FK RESTRICT, gồm composite FK SeasonId/SportId và UserSportRankId/UserId/SportId tới alternate identities của parent. Vì vậy FK chứng minh cả user và Sport, không chỉ ba ID độc lập.

Năm CHECK của enrollment bảo vệ counter không âm và sum đúng, source/baseline tương ứng, initial tier đúng thresholds/rating, activation version dương, CreatedAt=EnrolledAt. Fluent API dùng UTC converters. AppDbContext và trigger cấm sửa baseline bằng UPDATE; không có amendment API. Privileged DELETE không bị tuyên bố là bất khả thi: missing enrollment bị gate phát hiện, cleanup fixture dùng quyền SQL có kiểm soát.

Nguồn enrollment:

| Source | Contract |
| --- | --- |
| FRESH_START | Rank đã có với counters quan sát bằng 0 tại activation |
| NEW_RANK | Rank tạo mới khi Season ACTIVE có activation proof |
| LEGACY_CARRY_FORWARD | Counters không bằng 0 được capture tường minh tại activation |

FRESH_START không khẳng định đã phục dựng toàn bộ all-time history trước đó. Legacy/carry-forward giữ nguyên điểm và số liệu quan sát; không gán Match lịch sử vào Season.

## 3. Migration và ownership

Đã áp dụng hai migration EF mới:

1. **20261116035037_AddSeasonEnrollmentsAndResultSequence**: enrollment table, composite keys/FKs/checks/immutability và RankSeasons.ResultSequence.
2. **20261116040322_AddSeasonEnrollmentActivationProof**: EnrollmentActivatedAt, period check và triggers bảo vệ proof.

Migration thứ hai bổ sung sau khi migration thứ nhất đã áp dụng; migration đã áp dụng được giữ nguyên. Tổng thực tế là **14 EF migrations**, không ép giữ baseline 12.

V005 supplemental SQL riêng thêm matches.result_sequence, unique (rank_season_id,result_sequence), positive/bound CHECK và trigger không cho sửa sequence của completed result. Không thêm Match/Tournament vào EF model; không replay V003/V004.

Database sau triển khai: **23 EF business + 7 supplemental = 30 business tables**, cộng history là 31 tables. Không pending model changes.

- SQL V005: [V005__season_receipt_sequence.sql](../database/versions/V005__season_receipt_sequence.sql).
- SHA256 V005: **1233EB99E6F0AC337DCE508C8BC3D951941D5EDDE57A1E015A265A6A192961DB**.
- Hướng dẫn upgrade/recovery: [Phase 5 schema guide](../database/versions/V005__season_enrollment.md).

Preflight thực tế xác nhận localhost:3306/sporthub, MySQL **8.0.46**, 12 migrations ban đầu và toàn bộ 29 business tables 0 rows. Guard chỉ chấp nhận target loopback/sporthub và các prefix migration đã review; lưu SQL/hash trước DDL, kiểm tra migration scope, metadata và protective trigger bodies. Backup phải thành công trước DDL nếu có business data, kể cả chỉ thiếu V005. Lần này database rỗng nên không chạy nhánh mysqldump populated-data; không tuyên bố đã thử backup/restore dữ liệu thật.

Không backfill enrollment, receipt sequence, activation proof, rating hoặc counters từ migration. Các proof/sequence cũ giữ NULL và fail-closed.

## 4. Activation workflow

RankSeasonRepository.TransitionAsync(...ACTIVE...) delegate sang SeasonEnrollmentService:

1. Clean relational unit of work; đọc SportId chỉ để định tuyến.
2. READ COMMITTED, khóa Sport rồi Season; kiểm tra state/version/interval/active Sport và occupied Season khác.
3. Khóa **toàn bộ** ranks của Sport theo UserId; không dùng leaderboard top 50.
4. Validate tier/counters, tạo baseline đúng source, flush enrollment.
5. Ghi ACTIVE cùng **EnrollmentActivatedAt** trong transaction đó; commit.
6. Lỗi/rollback xóa toàn bộ enrollment pending và không để ACTIVE một phần.

Proof được lưu cả khi activation có zero ranks. Trigger chỉ cho thiết lập proof tại đúng UPCOMING→ACTIVE/version+1 và không cho sửa sau đó. ACTIVE legacy có NULL proof không được biến thành đã bootstrap bằng retry.

EnrollmentActivatedAt phân biệt Season ACTIVE cũ với Season thực sự hoàn tất bootstrap. Ranked Start và NEW_RANK enrollment yêu cầu proof này. Retry activation hợp lệ không tạo duplicate; mismatched/incomplete ACTIVE baseline bị từ chối.

Unbound legacy Match có start/completed/rating evidence chặn activation, không được tự gắn Season. WALKOVER không bị coi là một Elo Match lịch sử.

## 5. New-rank enrollment

CreateUserSportRankAsync dùng barrier cũ, mở rộng khóa Season sau Sport. Rank mới và NEW_RANK enrollment cùng transaction. Rank ID được cấp trước để enrollment tham chiếu chính xác; lỗi sau INSERT enrollment rollback cả hai.

Hai request đồng thời được DB lock serialize; request sau nhận record hiện có và validate enrollment, không INSERT IGNORE/REPLACE. Retry không tự sửa ACTIVE legacy rank thiếu enrollment. Không nhận enrollment mới khi CLOSING/CLOSED hoặc ACTIVE interval đã hết. EnrolledAt lấy UTC clock hiện tại, không nhận timestamp backdate từ request.

Rank đăng ký trước khi Sport có Season vẫn được activation capture. Khi chỉ có UPCOMING, request không vượt qua barrier để gây thiếu enrollment; retry sau activation đi qua NEW_RANK.

## 6. Legacy baseline và chính sách bảo toàn counters

Chính sách enrolled path: **live counters được giữ tích lũy từ baseline quan sát**, snapshot ghi thành tích riêng mùa:

~~~text
seasonRankedMatches = currentRankedMatches - BaselineRankedMatches
seasonWins         = currentWins          - BaselineWins
seasonLosses       = currentLosses        - BaselineLosses
seasonDraws        = currentDraws         - BaselineDraws
~~~

Ví dụ fixture có dữ liệu thật được export:

| Mốc | Elo | Matches / Wins / Losses / Draws |
| --- | ---: | --- |
| Baseline quan sát | 600 | 30 / 20 / 10 / 0 |
| Sau một WIN 2v2 theo policy V1 | 609 | 31 / 21 / 10 / 0 |
| Snapshot Season | 609 | **1 / 1 / 0 / 0** |
| Live rank sau finalize | **304** | **31 / 21 / 10 / 0** |

Không coi 30 trận trước enrollment là thành tích mới, không xóa chúng để vượt gate. Elo 609 reset floor(609×0.5)=304; tier tính lại GOLD. Mùa tiếp theo capture counters 31/21/10/0 làm baseline mới.

Counters từng bị reset bởi code trước Phase 5 không thể tự khôi phục all-time chỉ từ bảng hiện hành. Phase 5 giữ nguyên giá trị quan sát và không tuyên bố tổng lịch sử trước đó đã đầy đủ. Snapshot cũ giữ nguyên.

## 7. Elo provenance chain và ordering

Mỗi ranked NORMAL/DRAW/FORFEIT completion cấp ResultSequence tăng đơn điệu dưới Sport/Season lock; allocation, Match result, Elo/counters, participants, audit và bracket advance cùng commit/rollback. Lifecycle Version không tăng theo từng result, giữ start-version contract Phase 3.

Candidate gate yêu cầu tập sequence **1..N đầy đủ**, unique và khớp RankSeasons.ResultSequence. Không sort chain bằng timestamp/MatchId. Test tạo hai ranked matches có cùng RecordedAt, Match thứ hai có ID nhỏ hơn Match đầu: sequence 1 rồi 2 vẫn đối soát đúng.

Cho từng rank:

- Có đúng enrollment, đúng Sport/rank/user/version/time và activation proof.
- Receipt đầu bắt đầu ở InitialRating.
- Mỗi Before nối đúng After trước đó theo sequence.
- Receipt cuối khớp rating hiện hành và tier.
- Delta counters so với baseline khớp WIN/LOSS/DRAW.
- Người không thi đấu giữ InitialRating, season-only counters 0 và vẫn có snapshot nếu finalize.

FORFEIT giữ before=after/delta0, nối chain và không tăng counters; WALKOVER không tạo enrollment hay Season/receipt giả, không dùng result sequence. Unranked result cũng không cấp Season sequence.

## 8. Candidate gate và finalize integration

Mở rộng **MatchEvidenceCompletionGate**, không tạo engine thứ hai. Gate vẫn kiểm tra policy version, receipt math, audit classification, tie-break, frozen historical roster và Season provenance Phase 4; thêm enrollment/initial chain/counter delta/commit order.

RankSeasonFinalizeService dùng enrollment-aware overload của SeasonFinalizationPlan. Mọi rank đưa vào plan phải có đúng một enrollment hợp lệ; mismatch trả integrity conflict. Snapshot vẫn trước reset, FinalPosition Rating DESC/UserId ASC, không giới hạn top 50; 50% Elo/tier/CLOSED atomic, counters tích lũy được giữ. Pure legacy-plan overload chỉ giữ contract của domain tests cũ; runtime finalizer dùng overload mới.

CLOSED retry trả completion cũ, không reset lại hoặc yêu cầu gate để ghi tiếp. Concurrent finalize chỉ một request thực hiện reset/snapshot.

Zero bound matches tiếp tục **không đủ bằng chứng finalize**, kể cả có enrollment đầy đủ hoặc zero ranks. Cần quy tắc quản trị riêng cho mùa rỗng.

## 9. Runtime gate và blockers

**PRODUCTION_FINALIZE_ENABLED=NO**. DI giữ **UnavailableSeasonMatchCompletionGate**; không thêm config bypass, endpoint finalize hay scheduler.

Những điểm đã chứng minh bằng fixture không thay thế review dữ liệu triển khai thực:

- ACTIVE/CLOSING legacy thiếu activation proof/enrollment không có nghiệp vụ reconciliation được phép tự sửa.
- Match cũ thiếu Season hoặc sequence không được tự nhập vào chain.
- Không phục dựng all-time bị reset trước Phase 5.
- Quy tắc quản trị zero-Match Season chưa được chốt.
- Chưa thực hiện rehearsal trên một bản sao dữ liệu legacy thực và quy trình rollout/restore vận hành.

Carry-forward có baseline quan sát hợp lệ tại activation được test; đó không phải giấy phép backfill tùy ý mọi lịch sử chưa rõ nguồn gốc. Ranked result V1 tiếp tục hoạt động khi enrollment/proof đủ; các case thiếu proof fail-closed.

## 10. Transactions và concurrency

Thứ tự DB lock giữ **Sport → Season → Match (nếu có) → Rank/User theo thứ tự → Receipt/Enrollment**. Không thay bằng in-memory lock. Các tín hiệu TaskCompletionSource trong verifier chỉ giữ transaction test để quan sát blocking thật.

Đã chạy trên nhiều DbContexts MySQL:

- Activation đồng thời; NEW_RANK đồng thời; activation vs rank creation.
- Activation vs Match Start; CLOSING vs rank/enrollment.
- Finalize đang giữ Sport, result chờ; finalize từ chối vì chưa xử lý Match; result settle CLOSING rồi finalize retry thành công.
- Writer Sport khác tiến triển trong khi Sport fixture đang bị giữ.
- Concurrent finalize và CLOSED retry.
- Fault sau enrollment INSERT (activation/new rank), sau snapshot INSERT (finalize).
- Result sequence rollback cùng transaction; test Phase 4 tiếp tục kiểm chứng rollback result/audit/Elo/advance mọi loại kết quả.

Không phụ thuộc InMemory để chứng minh FK, CHECK, locking hay transaction.

## 11. MySQL Phase 5 evidence

Verifier cuối: **17/17 nhóm PASS**, **95 Check/expected-rejection assertions được đếm**.

| Nhóm | Assertions | Kết quả |
| --- | ---: | --- |
| A — activation đủ 65 ranks | 4 | PASS |
| B — NEW_RANK atomic/retry | 2 | PASS |
| C — concurrent enrollment/activation | 2 | PASS |
| D — 600 Elo và baseline 30/20/10 | 3 | PASS |
| E — first receipt anchor | 6 | PASS |
| F — hai Match cùng timestamp, sequence | 9 | PASS |
| G — missing/tampered evidence | 7 | PASS |
| H — FORFEIT/WALKOVER | 7 | PASS |
| I — hai Sport độc lập | 1 | PASS |
| J — CLOSING/CLOSED guards | 6 | PASS |
| K — snapshot season-only/reset/counter preservation | 8 | PASS |
| L — finalize idempotency/concurrency | 5 | PASS |
| M — writer/activation/closing/finalize races | 8 | PASS |
| N — fault rollback | 6 | PASS |
| O — unknown ACTIVE legacy/zero Match | 7 | PASS |
| P — V1/DRAW/tie-break/registration/freeze | 6 | PASS |
| Q — unique/composite FK, tier/counter CHECK, immutable proof/baseline, model/default gate | 8 | PASS |
| **Tổng** | **95** | **17/17** |

Assertions của bootstrap helper Phase 4 không được cộng ước lượng vào 95. Exception/fault expectation được test riêng trong từng group; không biến số case thành số assertion xUnit.

Evidence cuối:

.local-database/rank-seasons-phase5/20261116-041700_5a99f2a9ec8344d29efef9a359214f8d/

Có results.json, fixtures.json, parents.json, verified-phase5-schema.sql và **enrollment-receipt-evidence.json**. File evidence chứa enrollment/live ranks/Season proof/snapshots/Match histories trước cleanup, không xuất user credentials.

## 12. Build, migration scope và regression

Official command đã chạy thành công:

~~~powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase5.ps1
~~~

Full run log: .local-database/rank-seasons-phase5/validation-20261116-111025-224.log.

Sau full run, bổ sung ba physical SQL assertions cho CHECK tier/counters và immutable proof; verifier Phase 5 đã build/chạy lại thành công với SQL parameters, 0 warning/error. Runtime backend không thay đổi sau full regression.

- Backend xUnit: **160 passed, 1 skip, 0 failed** (161 cases); tăng từ 152, không xóa/skip test cũ. Skip giữ nguyên Module2MySqlTests legacy external-DB.
- Release solution build: **0 warnings / 0 errors**.
- Phase 4 MySQL: **7/7 PASS**.
- Phase 3 MySQL: **7/7 PASS**.
- Phase 2 MySQL: **7/7 PASS**, gồm Auth/User/Sport/Team/Invitations/Venue/Support smoke.
- EF has-pending-model-changes: **không có thay đổi**.
- Migration scope tests kiểm tra hai Up migrations additive, không DROP/data updates và không takeover supplemental tables.
- git diff --check sạch.

Fixture Phase 2 được cập nhật ghi enrollment ban đầu với counters0, persist ACTIVE boundary rồi mới CLOSING, sau đó seed thành tích tổng hợp của chính test cho fixture-only completion gate cũ. Đây là engine regression với dữ liệu được sở hữu/biết trước, không phải chứng minh receipt thực hoặc repair legacy.

Fixture rankless Phase 4 xóa enrollment sở hữu trước khi xóa rank có FK mới. Expected counters sau finalize trong Phase 2 đổi sang preserved totals đúng contract mới; không loại bỏ case/skip để làm pass.

Regression artifacts:

- Phase 4: .local-database/rank-seasons-phase4/20261116-041103_4e9393f66e2f4aea8a3fe21e1fdec736/results.json
- Phase 3: .local-database/rank-seasons-phase3/20261116-041138_f3a47af77ddb4de2b1aa0189c6559801/results.json
- Phase 2: .local-database/rank-seasons-phase2/20261116-041150_6123d608a0fa4c759f65ea92a6cc8ca3/results.json

## 13. Fixture cleanup và recovery

Prefix cuối **rs_p5_d4a41f95652f4cb9a1c722694e8d15b7**. Dữ liệu gồm 278 Users, 52 Sports/Seasons, 14 Tournaments, 98 Matches và các parent/role/roster/enrollment/participant/snapshot IDs riêng. Registry giữ cả ID được cấp rồi rollback trong fault tests, không mặc định chúng còn tồn tại.

IDs ghi trước commit. Verification-only interceptor journal IDs do runtime services sinh; fault interceptors journal IDs trước khi ném exception. Cleanup verify identities và **incoming FKs kể cả composite referenced columns**, chỉ DELETE exact owned IDs đúng FK order; unknown dependency abort.

Sau mỗi lượt, **30 business tables đều trở lại 0 rows**, EF history giữ đúng **14**. Không TRUNCATE/DROP/reset AUTO_INCREMENT, không xóa bằng SportId dùng chung. Recovery idempotent với registry đã cleanup đã pass:

.local-database/rank-seasons-phase5/validation-20261116-111415-074.log

Đó là test recovery idempotent sau cleanup, không phải mô phỏng mất máy/commit response thực. Log, SQL metadata và private fixture evidence giữ untracked theo cấu hình repository.

## 14. Files và handoff

Runtime: UserSeasonEnrollment/SeasonEnrollmentSource/configuration; SeasonEnrollmentService; RankSeason/RankSeasonRepository; UserSportRankRepository/Service/interface; RankedMatchService/MatchIntegrationRepository; MatchEvidenceCompletionGate; SeasonFinalizationPlan/FinalizeService; DI; ResultSequence trong bracket audit DTO/read.

Schema: hai migration/designer mới, model snapshot hiện hành, V005 supplemental SQL và guide, DBML conceptual tables/relations. Không sửa migration cũ.

Verification: SeasonEnrollmentTests và migration lineage test; Phase 5 project/runner/schema/evidence/suite; script bốn mode; fixture/inspection compatibility Phase 2–4. No new HTTP endpoints.

## 15. Remaining limitations

Candidate gate cần transaction và Sport/Season barrier do finalize engine cung cấp. Không tuyên bố an toàn trước DBA có thể thay trigger hoặc privileged DELETE; runtime writers phải đi qua barriers/permissions hiện có.

Kiểm chứng bảo mật ở đây dùng service/database contracts và regression pipeline hiện hữu; không triển khai HTTP server/mint JWT riêng cho một authentication roundtrip mới. Chính sách auth Phase 4 giữ nguyên.

Activation/Match/finalize tốt trên controlled fixtures không tự chứng minh mọi dữ liệu legacy của một deployment đã hợp lệ. Runtime finalize cố ý vẫn khóa.

## 16. Đề xuất Phase 6

Bước kế tiếp là workflow quản trị reconciliation có audit: inventory/read-only diagnostics cho ACTIVE/CLOSING legacy, quyết định nhập/loại lịch sử có lý do và evidence, quy tắc mùa rỗng, rehearsal backup/restore và rollout trên bản sao dữ liệu thật. Đồng thời bổ sung read APIs phân biệt counters tích lũy và season-only snapshots.

Chỉ sau khi review đủ dữ liệu/writers/permissions và contract retention, mới đề xuất chuyển production gate qua quy trình triển khai được duyệt. Scheduler/frontend là công việc sau đó, không tự mở trong Phase 5.
