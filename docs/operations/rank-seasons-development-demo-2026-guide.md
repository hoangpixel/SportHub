# Manual functional demo — một mùa hiện tại

**Bổ sung chức năng chốt mùa:** source nay có [thao tác một nút và manual-sandbox activation riêng](manual-sandbox/season-completion.md). Các đoạn phía dưới mô tả blocker policy của thời điểm chuẩn bị demo trước đây; không dùng chúng để tự bật gate. Finalization vẫn mặc định Disabled, chỉ owner-activated manual mode mới có thể complete Season hiện có, không rerun Seeder/migrate.

Source/offline preparation, **chưa cấp phép tạo sandbox, seed, startup hoặc finalize**. Sau owner authorization riêng, dùng đúng `localhost:3306/sporthub_manual_test`. Không dùng root/Stage A account hoặc ba protected databases. Command/secret keys giữ tên `2026` để tránh thay đổi không cần thiết; không còn kế hoạch bốn mùa lịch sử.

Để tạo sandbox mới và cấu hình đủ prerequisites từ đầu, dùng [quickstart copy từng lệnh](manual-sandbox/README.md): DBA/runtime accounts tách riêng, 17 EF + V003–V005, bootstrap actor, User Secrets và **360 phút**, rồi quay lại test cases dưới đây. Mặc định 120 phút trong source chỉ áp dụng khi không dùng profile quickstart.

## 1. Chuẩn bị một lần sau khi được cấp phép

- DBA chuẩn bị schema tương thích 17 compiled EF migrations và supplemental Tournament/Match tables/triggers. Database/account/grants/migrations/bootstrap là thao tác riêng cần approval; seeder không làm các bước này.
- Dedicated account `sporthub_manual_demo@localhost`, least-privilege grants do DBA review. Role USER chỉ có permissions USER chuẩn. Existing ACTIVE Football SportId, existing active management actor có current DB `MANAGE_RANK_SEASONS`. Không tự tạo/admin-grant trong seeder.
- Để chơi trận qua Admin, owner chuẩn bị riêng actor có `MANAGE_TOURNAMENTS`, `MANAGE_MATCHES` và UI access cần thiết. Người chơi có USER permissions CREATE_TEAM/REGISTER_TOURNAMENT. Finalize permission không đồng nghĩa gate đã bật; không tự cấp quyền để giải lỗi 403.
- Sandbox quiescent trong lúc seed; API/workers chưa chạy. Giữ một private local durable journal directory, absolute path, ngoài Git hoặc dưới `.local-database/`. Không UNC/symlink, không xóa journal hoặc đổi directory để né UNKNOWN.
- Sport phải chưa có Season history. Nếu đã chạy seeder cũ với 4 UPCOMING hoặc có V1/UNKNOWN registry: **dừng owner review**. Không xóa/convert/adopt chúng tự động. V2 cố ý từ chối V1; không có migration/recovery/cleanup trong task này.

Development-only config qua **Manage User Secrets của project API** hoặc provider được owner duyệt; không password trong source/appsettings/argv/log/screenshot/shell history:

| Key | Giá trị |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Development` |
| `ConnectionStrings:DefaultConnection` | TCP `Server=localhost;Port=3306;Database=sporthub_manual_test;User ID=sporthub_manual_demo;Password=<private secret>;Pooling=false;AllowLoadLocalInfile=false` |
| `DemoSeed2026:Enabled` | `true` chỉ khi owner đã authorize writes |
| `DemoSeed2026:OwnerApproval` | `I_AUTHORIZE_DEMO_2026_WRITES_TO_sporthub_manual_test` sau approval thực tế |
| `DemoSeed2026:ApprovalReference` | Actual approval reference, không phải secret |
| `DemoSeed2026:ActorUserId`, `:SportId` | Exact IDs trong sandbox |
| `DemoSeed2026:JournalDirectory` | Private absolute durable local directory đã có |
| `DemoSeed2026:Passwords:user01` … `:user20` | Secret riêng cho mỗi missing username, 12–256 ký tự |
| `DemoSeed2026:SeasonDurationMinutes` | Mặc định **120**, cho phép **15–1440** phút thật |
| `RankSeasons:Finalization:Mode` | `Disabled` |
| `RankSeasons:LifecycleScheduler:Enabled` | `false` |

Passwords/users đang có được preserve, không reset. Existing inactive hoặc thiếu Profile/USER role thì dừng, không tự repair. Không tạo owner01/staff01/admin01; tài khoản cũ nếu có được giữ nguyên.

## 2. Seed và chạy ứng dụng — chỉ sau approval

Từ repository root, owner chạy riêng:

```powershell
dotnet run --project backend/SportHub.API/SportHub.API/SportHub.API.csproj --configuration Release --no-launch-profile -- --seed-demo-2026
```

Command tạo tối đa 20 missing accounts, đăng ký ranks bằng service, rồi tạo **một UPCOMING season** và creation audit qua lifecycle service. Không start host/API, không migrations/Auth bootstrap/scheduler/finalization. Initial Elo của rank mới là 0/IRON theo domain, existing ranks không đổi.

Lịch lấy một lần từ real UTC tại seed: `StartAt = now − 5 phút`, `EndAt = now + SeasonDurationMinutes`. UPCOMING là trạng thái được tạo hợp lệ dù StartAt đã qua; owner có thể activate ngay trong interval. Registry V2 lưu nguyên plan và exact IDs. Seed lại COMPLETE chỉ verify, không tạo mùa mới/gia hạn/reset. Không đổi clock, EndAt hoặc JSON để rút ngắn thời gian chờ. Chọn 120 phút hoặc dài hơn để đủ thao tác 8 đội; 15 phút chỉ phù hợp khi owner đã chuẩn bị nhanh toàn bộ flow.

Ghi `SeasonId`, `StartAt`, `EndAt`, version từ API/registry. Nếu hết hạn trước activation, `OVERDUE_REQUIRES_REVIEW` là expected blocker; không ép status hoặc tự chọn journal mới. UNKNOWN/IN_PROGRESS/`.pending` phải giữ nguyên để owner đối soát durable state theo exact IDs/operation tuple. Không broad cleanup theo username prefix. `Created=false` không được cleanup. Advisory/file locks chỉ serialize các demo commands, không chặn mọi external writer.

Sau seed, tắt `DemoSeed2026:Enabled` và bỏ approval marker. Sau approval cho application startup, dùng Development config sandbox/JWT secret riêng, finalization và scheduler Disabled:

```powershell
dotnet run --project backend/SportHub.API/SportHub.API/SportHub.API.csproj --configuration Release --no-launch-profile --urls http://localhost:5170
```

Normal startup không gọi demo seeder; Auth Role/Permission bootstrap hiện có vẫn giữ nguyên và phải nằm trong startup authorization. Không cấu hình Azure/email/upload cho demo. Nếu dùng HTTPS local, trust certificate và chọn URL tương ứng; không sửa middleware chỉ để né redirect/CORS.

Frontend, terminal ở `frontend/sporthub-user`, sau startup approval:

```powershell
$env:VITE_API_BASE_URL = 'http://localhost:5170/api'
npm.cmd run dev
```

Axios dùng `VITE_API_BASE_URL` (default cùng URL trên). Xác nhận network đúng API sandbox; origin Vite phải nằm trong CORS allowed origins. Không dùng launch profile/config trỏ production/E2E cũ. Không đính kèm bearer token/password vào evidence.

## 3. Test cases theo thứ tự

Mọi case dưới đây **NOT_EXECUTED trong coding task**. Sau future approved live seed, owner ghi actual PASS/FAIL và exact IDs; chỉ các cases sau gate review riêng mới được finalize.

| Case | Thao tác API/UI và expected result |
| --- | --- |
| 01 Login | Login user01–user20 trên UI hoặc POST `/api/auth/login`; credential từ private secret, user01 existing dùng password cũ. Valid login thành công; password sai 401. USER không có management grant không xem/mutate Admin |
| 02 Rank baseline | GET `/api/user-sport-ranks/me/{sportId}` và Profile; new rank 0/IRON/counters 0. Existing ranks/counters/hash/profile không bị ghi đè. Ghi baseline của 20 users |
| 03 Season creation | Admin `/admin/rank-seasons`, GET `/api/rank-seasons/{id}`: đúng một mùa UPCOMING, future EndAt, version 1 và creation audit. Không có fabricated CLOSED/snapshot |
| 04 Activate | Actor có current MANAGE_RANK_SEASONS đọc version rồi POST `/api/rank-seasons/{id}/activate` với `{"expectedVersion":1}` **trước EndAt**. Expected ACTIVE/version 2, activation proof và enrollment baseline cho toàn bộ sport ranks; 20 nếu sport chỉ có 20 demo ranks. Leaderboard season-only counters bắt đầu 0 |
| 05 Activation retry/security | Gửi lại cùng request trước EndAt: AlreadyActive, không duplicate enrollments/audit. USER không grant: 403. Không mutate version/status bằng SQL. Rerun COMPLETE seed không tự activate hoặc reset |
| 06 Teams/rosters | Chuẩn bị 8 ACTIVE Football teams qua UI/API theo mục 4; members accepted ACTIVE. Exact user IDs/rank registrations hợp lệ, không mượn IDs của schema khác |
| 07 Tournament/bracket | Tạo ranked 8-team Single Elimination, đăng ký/approve frozen rosters, lock registration, generate 7-match bracket, chuyển ONGOING. Sai order/missing approvals phải bị từ chối, không INSERT fixtures thay thế |
| 08 Start/result/Elo | Theo mục 4, Start bằng selected eligible users từ frozen roster của cả hai phía; ghi NORMAL scores. Match bind SeasonId/version/start roster/provenance; completed result có before/delta/after và result sequence. Elo/counters thay đổi bởi Team Elo V1, không gửi Elo trong request |
| 09 Draw và result retry | Một quarterfinal dùng equal scores + tie-break winner/type. Elo outcome DRAW, bracket winner là tie-break; không tie-break phải bị từ chối kể cả final. Retry exact successful result: không cộng Elo/counters/sequence lần hai; conflicting score bị 409 |
| 10 Hoàn tất hoạt động | Chơi đủ 4 quarterfinal + 2 semifinal + 1 final trước EndAt; mark tournament COMPLETED sau 7 audited completed matches. Record actual Elo/counters/season-only counters. user17–20 enrolled không thi đấu giữ counters mùa 0 (nếu không có hoạt động khác) |
| 11 Close quá sớm | Trước EndAt, POST `/api/rank-seasons/{id}/close` với current expectedVersion: 409, ACTIVE/Elo không đổi. Không chỉnh server clock hoặc EndAt để ép qua |
| 12 Close đúng hạn | **Chờ real UTC >= EndAt**. GET current version rồi POST close bằng management actor: CLOSING/version tăng 1, activation/enrollment proof hợp lệ, lifecycle audit mới. Không cần scheduler. New ranked Start sau EndAt phải bị chặn; không để trận chưa xử lý khi chuẩn bị preview |
| 13 Preview | GET `/api/rank-seasons/{id}/finalize-preview` bằng management actor. Khi evidence hợp lệ, CandidateGatePassed có thể true, Items cung cấp actual final ratings/counters và proposed reset. `CanFinalize=false`, RuntimeMode Disabled, ControlledFinalizeEnabled=false, ProductionFinalizeEnabled=false. GET không đổi Elo/version/audits |
| 14 Disabled gate | Với authentication/current permission phù hợp, finalization hiện vẫn unavailable (503 `PRODUCTION_FINALIZE_UNAVAILABLE`); thiếu permission có thể 403 trước gate. UI không cho submit. Không bật ControlledE2E để né; startup cũng từ chối manual sandbox trong mode đó |
| 15 50% reset | **BLOCKED hiện tại**. Chỉ sau sandbox gate implementation/review và owner authorization riêng, thực hiện future case tại mục 5. Không coi số đề xuất trong GET preview là Elo đã reset |
| 16 Snapshot/audit | **BLOCKED cho persisted finalization hiện tại**. Future successful finalize: CLOSED, đúng một immutable audit, snapshot cho mỗi eligible enrolled rank, final rating trước reset và next-season initial rating khớp calculator, archived timestamp nhất quán |
| 17 No double reset | **BLOCKED cho live finalize hiện tại**. Future retry exact original accepted payload (original version/fingerprint/confirmation): AlreadyFinalized, không reset/audit/snapshot thêm; stale/different intent không được ghi đè. Xem mục 5 |

Case 04 enrollment count là toàn bộ sport ranks, không giới hạn username prefix. Nếu sandbox có unrelated registered ranks, không xóa chúng để ép count=20; lưu actual population và review scope trước activation.

## 4. Recipe nghiệp vụ cho 8 đội / 7 trận

Không seed Tournament/Match results. Sau approval cho các manual writes:

1. Login user01–user08; mỗi người tạo một team bằng UI Teams hoặc POST `/api/teams` với `{"sportId":SPORT_ID,"name":"Manual Team 01"}` (đổi 01…08). Creator trở thành member/owner của team, không phải privileged OWNER role.
2. Team i invite user(08+i) bằng POST `/api/teams/{teamId}/invitations` với `{"email":"user09@example.com"}` … `user16@example.com`; nếu existing email khác thì dùng actual preserved email. Người được mời GET `/api/team-invitations/my` và POST `/api/team-invitations/{invitationId}/accept`. Như vậy 8 đội disjoint, mỗi đội 2 users. user17–20 để ngoài giải.
3. Manager POST `/api/tournaments`: `sportId`, `name`, `isRanked:true`, `maxTeams:8`, `bracketType:"SINGLE_ELIMINATION"`, `registrationStart`, `registrationEnd`, `startDate`, `endDate`. Service dùng **ngày Việt Nam UTC+7**; có thể dùng cùng ngày VN hiện tại cho cả bốn date fields để mở đăng ký và thi đấu hôm nay. StartDate không trước today; registrationEnd <= startDate. Tránh qua nửa đêm VN; nếu cần endDate ngày mai. Không dùng datetimes đã hết hạn/historical.
4. Manager POST `/api/tournaments/{id}/status` `{"status":"REGISTRATION_OPEN"}`. Owner từng team hoặc tournament manager POST `/registrations` `{"teamId":TEAM_ID,"userIds":[OWNER_USER_ID,MEMBER_USER_ID]}`. Manager approve từng registration bằng POST `/registrations/{registrationId}/review` `{"approve":true}`; roster được freeze. UserIDs phải ACTIVE members có registered ranks; không nominate cùng user vào nhiều đội.
5. Đủ **8 APPROVED registrations**: POST status `REGISTRATION_CLOSED`, POST `/api/tournaments/{id}/bracket/generate`, rồi POST status `ONGOING`. GET bracket; đúng 7 matches. Đây là thứ tự thực tế của services, không đổi ONGOING trước generate.
6. Với từng match có đủ hai phía, GET `/api/matches/{matchId}/start-roster`. Dùng userIds của cả hai phía trong response (2v2), POST `/api/matches/{matchId}/start` `{"userIds":[U1,U2,U3,U4]}`. Đừng lấy random IDs, đừng cho user17–20 vào frozen roster. Match Team1Id/Team2Id ở đây là **tournament registration-side IDs**, không mặc định bằng Team.Id.
7. POST `/api/matches/{matchId}/result` với `{"kind":"NORMAL","team1Score":2,"team2Score":1}` hoặc draw `{"kind":"NORMAL","team1Score":1,"team2Score":1,"tieBreakWinnerTeamId":SIDE_ID,"tieBreakType":"PENALTIES"}`. SIDE_ID lấy từ match response. Không gửi delta/rating/rank tier; không dùng WALKOVER/FORFEIT để kỳ vọng ranked Elo thay đổi.
8. GET bracket và ranks sau mỗi mutation, ghi actual outcomes/ratings/counters/processed timestamp/result sequence. Winners tự vào next branch; chỉ start semifinal/final khi đủ sides. Admin UI Tournament Detail có các thao tác registration/bracket/Start/Result; nếu UI thiếu field, dùng đúng API DTO trên với JWT hiện tại. Không giả rằng endpoint result trả toàn bộ participant evidence; dùng UI/rank reads và owner-authorized read-only evidence nếu cần.
9. Sau 7 results, POST tournament status COMPLETED. Tất cả ranked match starts phải trong Season activation window; làm xong trước EndAt cho demo tối thiểu. Clock không đổi, không scheduled replay, không external email/upload. Tự ghi exact IDs của manual-created teams/invitations/registrations/tournament/matches để owner giữ ownership; seed registry không tự nhận sở hữu các API writes sau seed và không cung cấp cleanup.

## 5. Minimal finalize blocker và đề xuất — CHƯA TRIỂN KHAI / CHƯA AUTHORIZE

Blocker tối thiểu sau khi có CLOSING + valid match/enrollment evidence: runtime policy và effective-database check của `ControlledSeasonCompletionGate` chỉ cho E2E cũ; manual sandbox hiện **không được phép finalize**. Permission hoặc candidate PASS không đủ. Không đổi allowlist, không switch DB về E2E cũ, không inject always-true gate.

Đề xuất follow-up riêng: mode **ControlledManualSandbox** được owner duyệt, chỉ Development + exact localhost/manual database + dedicated effective principal + exact owned SeasonId(s), disabled mặc định, API explicit confirmation; kiểm tra lại effective database trong write transaction. Giữ ControlledE2E/production guards hiện tại; scheduler vẫn Disabled. Vẫn chạy **MatchEvidenceCompletionGate thật**, current DB grants, expectedVersion, evidence fingerprint, confirmation, lock order, atomic reset/snapshot/audit/idempotency. Không generic configurable database bypass. Cần source/security review, negative tests chống protected DB/production/unknown Season, transaction/rollback/lost-response tests trước live approval. Task này chỉ đề xuất, **không thêm mode/config thực thi**.

Future acceptance sau implementation và authorization riêng:

- GET fresh preview khi CLOSING, valid candidate và current finalize grant; lưu exact original version, evidence fingerprint, player count, per-user rating B, counters và proposed `floor(B * 0.5m)` (kể cả Elo âm, không dùng integer truncation).
- Owner explicit submit POST `/api/rank-seasons/{id}/finalize` payload `expectedVersion`, `expectedEvidenceFingerprint`, `confirmation:"FINALIZE_SEASON_V1"`. Đây là contract cho future test, **không phải lệnh được phép chạy hiện tại**.
- Read lại CLOSED/status/version, live Elo bằng proposed reset, lifetime counters không bị zero/reset. Snapshots lưu final rating trước reset, season-only counters và next-season initial rating; audit một lần, fingerprint/count/time nhất quán.
- Retry **cùng payload original đã thành công**, không thay bằng version mới của CLOSED: AlreadyFinalized và mọi Elo/snapshot/audit count bất biến. Stale fingerprint/different original intent bị từ chối. Lost response: đọc durable state trước quyết định retry; không gửi operation mới hoặc tự reset.
- Không test immutability bằng UPDATE/DELETE audit/snapshots trên DB; kiểm tra public/API behavior, reads và existing automated immutability tests. Không tự tạo next season/activate scheduler để kiểm tra một reset.

Chạy được Login → Rank → Match/Elo → ACTIVE → CLOSING → Preview sau approved seed/setup; **CLOSED/actual reset/snapshot/audit/no-double-reset vẫn BLOCKED** tới khi có follow-up policy được duyệt. Dừng để owner review.
