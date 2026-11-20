# SportHub — Final Git Pre-push Audit

## Final audit sau duyệt gitignore — 20/11/2026 (kết quả hiện hành)

**Kết luận: BLOCKED cho publication; tập đề xuất stage là 191 file, CHƯA stage.** Technical offline checks PASS, nhưng historical privileged credential reuse/rotation review vẫn OPEN, chưa có xác nhận owner. Public Development demo password không giải quyết rủi ro legacy. Nội dung trước mục “Lịch sử audit” dưới đây là kết quả mới; số liệu cũ phía sau chỉ giữ làm lịch sử.

### Inventory và phạm vi thực tế

- Đối chiếu exact paths với inventory owner đã duyệt: **218 candidates = 68 modified + 150 untracked**; không thiếu/thêm candidate, **0 staged, 0 deleted, 0 unmerged**. Không thay branch hoặc index.
- Đề xuất **191 = 190 REQUIRED + 1 USEFUL**, gồm **68 modified + 123 untracked**. Theo khu vực: root 4, backend 66, frontend 82, tests 18, docs 19, scripts 2.
- **27 untracked được giữ local, không đề xuất commit: 9 USEFUL + 18 OPTIONAL.** Không xóa file hoặc thêm blanket ignore cho chúng. PRIVATE luôn loại khỏi tập này.
- Chỉ cập nhật chính báo cáo audit này và ignored audit outputs; không sửa source nghiệp vụ, README, .gitignore, cấu hình riêng hoặc lịch sử artifacts. Báo cáo vốn đã nằm trong 218 nên không làm tăng số file.

### Quyết định cho từng USEFUL

| File | Đề xuất và bằng chứng |
|---|---|
| `docs/operations/manual-sandbox/05-propose-finalize-permission.sql` | EXCLUDED — proposal riêng cho manual sandbox/UserId 1/RoleId 5; có transaction, SELECT FOR UPDATE và INSERT role/grant, owner approval literal trong template. Không thuộc fresh setup, không có inbound reference từ tập REQUIRED ngoài inventory của báo cáo. Không chạy lại trên dữ liệu nghiệm thu. |
| `docs/operations/manual-sandbox/export-schema-fix.md` | EXCLUDED — ghi chép lỗi/export chain 17 lịch sử; không được REQUIRED/README liên kết. Lệnh ExportSchema và giải thích hiện đã có trong manual-sandbox/README.md; fresh setup dùng chain 18. |
| `docs/operations/rank-seasons-stage-a1-dba-metadata-readonly.sql` | EXCLUDED — metadata attestation E2E riêng, SELECT-only; không cần cho build/setup. Được giữ local cùng bundle A.1/A.1B, không cấp quyền hoặc approval. |
| `docs/operations/rank-seasons-stage-a1-owner-baseline-approval-checklist.md` | EXCLUDED — owner decision lịch sử của baseline E2E, tham chiếu evidence local; không phải bootstrap fresh clone. |
| `docs/operations/rank-seasons-stage-a1-trigger-source-manifest.json` | EXCLUDED — manifest source của bundle A.1/A.1B, không phải SQL embedded resource của migration 18; không có dependency từ runtime/REQUIRED. Không đóng gói actual trigger definitions/DEFINER private. |
| `docs/operations/rank-seasons-stage-a1b-owner-workbench-guide.md` | EXCLUDED — hướng dẫn owner DBA review E2E riêng, phụ thuộc các template A.1/A.1B cũng bị loại; không cần cho onboarding hiện hành. |
| `docs/operations/rank-seasons-stage-a1b-owner-workbench-metadata-readonly.sql` | EXCLUDED — SELECT-only manual DBA attestation, không phải runtime script hoặc fresh schema setup. Giữ local, không thực thi. |
| `scripts/manual-sandbox-owner.ps1` | INCLUDED — docs/operations/manual-sandbox/README.md (REQUIRED) gọi trực tiếp; bỏ sẽ làm hỏng workflow được bàn giao. AST PASS; không có credential fallback. ExportSchema chỉ sinh SQL offline, Migrate bị chặn; Configure/EnableSeed ghi User Secrets và RegisterActor gọi POST chỉ sau -OwnerApproved. Đây là legacy manual helper, không tự chạy, không dùng lại trên sandbox đã nghiệm thu; localhost/owner flag không phải durable proof của DB phía API. |
| `scripts/prepare-rank-seasons-stage-a1-metadata.mjs` | EXCLUDED — generator đọc private observation tại một đường dẫn .local-database cố định trước cả chế độ check; fresh clone không có evidence đó. Không phải dependency compiler/runtime/test; không chạy generator hoặc đọc evidence trong audit. |
| `scripts/prepare-rank-seasons-stage-a1b-owner-metadata.mjs` | EXCLUDED — generator phụ thuộc exact-byte hashes của bundle A.1/manifest đã loại. Không cần build/setup; không mang sang clone một workflow thiếu input. |

Các SQL attestation A.1/A.1B được review dưới dạng source template: chỉ truy vấn metadata SELECT, không phải actual metadata do server trả về; match source không phải trigger/baseline approval. Không thấy credential literals theo bounded scan. SQL 05 có mutation nên không xếp chung với SELECT-only và không đưa vào fresh setup. Không thực thi bất kỳ SQL/helper nào trong audit.

### OPTIONAL và dependency closure

**18/18 OPTIONAL có thể bỏ khỏi commit này**, không ảnh hưởng clone/build/test/setup. Tất cả untracked; không có frontend import, ProjectReference/Compile/EmbeddedResource hay markdown link từ README/REQUIRED/tập 191 đến chúng. Các path xuất hiện trong inventory lịch sử của báo cáo này chỉ là danh sách evidence, không phải link bắt buộc hay input runtime. Đã loại cả bundle USEFUL phụ thuộc chúng để không bàn giao nửa workflow.

- EXCLUDED, giữ local: `docs/audits/development-database-simplification-report.md`
- EXCLUDED, giữ local: `docs/audits/profile-account-history-ui-report.md`
- EXCLUDED, giữ local: `docs/audits/profile-real-match-history-read-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-season-one-button-completion-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-development-demo-2026-seeder-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-final-e2e-hardening-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-phase14-2-real-mysql-e2e-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-phase14-3-real-application-e2e-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-phase14-3b-real-application-e2e-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-post-phase15-a05-security-and-e2e-preflight-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-post-phase15-harness-safety-hardening-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-post-phase15-p1-remediation-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-post-phase15-pr-readiness-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-stage-a-read-only-mysql-preflight-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-stage-a-real-mysql-read-only-verification-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-stage-a1-owner-dba-approval-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-stage-a1b-evidence-verification-report.md`
- EXCLUDED, giữ local: `docs/audits/rank-seasons-stage-a1b-owner-supervised-dba-metadata-report.md`

- Tập 191 cộng tracked repository: **0 missing frontend static imports, 0 missing ProjectReference/Compile Include/Link/EmbeddedResource**, không thiếu solution project paths trong Release build. Wildcard harness links API.Tests vẫn được đưa đủ vào tập bàn giao; không dùng blanket ignore scripts/tests/docs.
- **19 local Markdown links trực tiếp của README**, 21 Markdown documents trong closure từ README: không có link thiếu do bỏ 27 file. Không có missing local Markdown link trong tập candidate 191.
- **Hạn chế tài liệu cũ:** scan toàn tracked repository phát hiện **44 links tới ignored local evidence** trong 4 audit reports đã tracked từ trước: rank-seasons-leaderboard-filters-and-admin-status-polish.md (4), phase10-1-ui-redesign-report.md (11), phase10-2-ui-polish-report.md (21), phase10-3-rank-visual-report.md (8), đều dưới docs/audits/. Không nằm trên graph README/setup hoặc candidate 191; fresh clone không mở được screenshots/results local này. Không đọc/copy/stage evidence để làm link PASS, không sửa lịch sử report trong lượt audit. Đề xuất sau này ghi rõ “evidence chỉ lưu local” thay vì link trông như tài nguyên bàn giao. Không tuyên bố toàn bộ link lịch sử của repository đều clone-safe.

### Migration, assets, demo command và defaults

- **18 compiled migrations**, migration 18 và Designer đầy đủ trong selected inventory; giữ 4 historical exclusions của csproj. V003/V004/V005 là tracked EmbeddedResources, **3/3 normalized-LF SHA-256 pins MATCH**. Không triển khai supplemental SQL lần hai. Chain mới chỉ cho database mới sau DBA review; manual DB đã có 17+SQL không được tự áp migration 18/adopt.
- **10/10 PNG hợp lệ**, imports/mapping IRON→CHALLENGER đầy đủ tại frontend/sporthub-user/src/assets/ranks/, tất cả untracked, không ignored và đã chọn trong 191. Vite build thành công. Sau khi commit đúng inventory, không cần Rank.zip để build; chưa commit nên không khẳng định remote đã có assets, không xóa ZIP.
- --seed-demo-accounts / DevelopmentDemoAccountsCommand, builder, tests và README đều được chọn. Guards Development/exact demo database/owner opt-in/non-root/registry vẫn có; 23-account command dùng PasswordHasher, không repair user có sẵn, không seed rank/season, không cấp mặc định hai quyền Season. Chỉ inspect source và chạy tests, không chạy command.
- appsettings không có override kích hoạt RankSeasons; default runtime policy **Mode=Disabled**, scheduler options **Enabled=false**. Default không đồng nghĩa đã kiểm tra private overrides trên máy owner: .env/User Secrets không được đọc. Giữ nguyên ControlledManualSandbox, gates và dữ liệu nghiệm thu; không gọi Close/Complete/Finalize. Scheduler là lifecycle progression, không phải quyền tự reset Elo.
- .env.example được chọn, không ignored; JWT/Azure/Google/OTP/Gmail sensitive placeholders rỗng. Google Login, Password Reset OTP, Gmail SMTP vẫn **PLANNED / NOT IMPLEMENTED**; không copy key thật.

### Security và Git hygiene

- Bounded scanner mới đọc **701 public source/config/test/document files** (tracked + visible untracked), loại .env thật, User Secrets, private evidence/registries/dumps/build output. Không phát hiện secret rule findings trong tập 191; không owner-specific absolute source/tooling paths, không conflict markers. Không chứng nhận mọi encoding hoặc toàn Git history đều sạch.
- Có **15 password-assignment findings trong 6 unchanged test-fixture files**; chỉ xuất file/dòng/loại vào local audit metadata, không values. Giữ nguyên fixture synthetic, không thực thi E2E; nguồn tạo fixture đã được review ở báo cáo trước. Không suy từ fixture sang trạng thái account thật.
- test_api.ps1 vẫn unconditional throw trước request, không có đường ADMIN login/mutation. **Legacy safety 18 checks / 13 operational scripts PASS** mới trong lượt này; không invoke hoặc dot-source target.
- Legacy privileged default trong Git history: source provenance MATCH đã có bằng chứng, nhưng trạng thái reuse/account/rotation vẫn **INCONCLUSIVE / OWNER REVIEW REQUIRED**. Owner cần xác nhận mọi nơi từng dùng default đã được đổi/vô hiệu, hoặc chứng minh chỉ dùng disposable demo trước khi cho publication; không thử login hoặc tự rotate. Chưa được tự tuyên bố PUSH_READY/STAGING_READY hoàn toàn.
- Git filename/status checks: backend .env thật **ignored, untracked**; .env variants ignored, .env.example exception hoạt động. Không tracked credential files/registries/logs/backups/build/runtime-upload paths theo danh sách scan. .local-database/, logs, bin/obj, node_modules/dist, uploads bị ignore. Không đọc nội dung .env, kể cả để scan. Không in remote URL có thể chứa credentials.

### Kiểm thử MỚI trong lượt audit này

| Check | Kết quả |
|---|---|
| Backend xUnit Release offline, no restore | **457 PASS / 1 SKIP / 0 FAIL**; MySQL integration opt-in không bật |
| Solution Release build, no restore | **PASS, 0 warnings / 0 errors**, gồm API/test/verification projects; chỉ build, không chạy harness |
| Frontend node unit tests tuần tự | **214 PASS / 0 FAIL / 0 SKIP** |
| Frontend Vite production build | **PASS** |
| Legacy credential safety | **18 checks / 13 operational scripts PASS** |
| manual-sandbox-owner.ps1 AST parse | **PASS**, không thực thi script |
| Tracked git diff --check | **PASS** |
| Untracked text whitespace scan | **140/140 PASS**; 208 candidate text files tổng cộng, PNG không áp dụng |
| Real MySQL, migrations/Seeder, API/browser E2E, fresh throwaway install | **NOT_EXECUTED**, ngoài phạm vi |

Lệnh thực tế: dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj -c Release --no-restore (OutDir riêng ignored); dotnet build SportHub.sln -c Release --no-restore; node --test --test-concurrency=1 tests/*.test.mjs; npm.cmd run build; powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File scripts/tests/legacy-credential-safety.tests.ps1. Logs là local ignored final-after-ignore-*.tmp.log; không link chúng như assets GitHub. Không dùng kết quả cũ 434/214 thay kết quả mới.

### Git local và remote read-only

- Branch xác minh: feat/rank-seasons. HEAD **c347ccaad62a79465a8e90c38896e90b62606451**.
- git ls-remote --heads origin thực tế thành công, không fetch, không đổi refs/working tree. Live **origin/feat/rank-seasons = c347ccaad62a79465a8e90c38896e90b62606451**, khớp HEAD.
- Live **origin/develop = 2ac486fd792aec93eb61bedbef70adfd7da1a598**, khác cached **317bc120eaa2069b6a108356a83ed4e0fa41f6ed**. Live develop object chưa có local; **không thể kết luận ancestry/conflicts với develop mới** từ cached diff. Cached develop...HEAD là 0/14 chỉ là lịch sử cached, không phải live integration verdict.
- Remote query ban đầu bị giới hạn mạng; retry read-only được phép đã thành công. Không checkout/merge/rebase/reset, không tạo commit/tag/release, không stage hoặc push. Phải kiểm tra remote lại ngay trước publication trong lượt được owner cho phép; kết quả hiện tại không bảo đảm remote sẽ đứng yên.

### Nhóm commit đề xuất sau owner review

1. Backend read APIs, rank-season controlled workflow, schema migration/resources và tests/harness dependencies tương ứng trong cùng commit có thể build.
2. Permission/seeder/demo-account guards + tests và onboarding/config examples liên quan; không tách helper/journal khỏi command đang tham chiếu.
3. Frontend Rank/Profile/Admin UI, API clients, shared components, **đủ 10 PNG**, frontend tests cùng nhau.
4. Legacy operational-script quarantine + safety test, .gitignore và tài liệu/báo cáo còn lại. Docs liên kết cần được đưa đủ; có thể squash nhóm nếu tách dependency không rõ.

Đây là đề xuất, chưa tạo commit trung gian hoặc kiểm chứng mỗi nhóm riêng lẻ. **Dừng ở final audit** để owner duyệt 191 paths và đóng legacy credential review. Fresh MySQL install/least-privilege triggers vẫn **NOT_VERIFIED**, cần throwaway DB được cấp phép riêng; không dùng database nghiệm thu. Các local-only historical evidence links ở trên vẫn là limitation cần ghi nhận.

### Exact 191 paths được đề xuất đưa vào commit

M = modified tracked; ?? = untracked. Trạng thái này là working tree, không phải staged. 27 file loại ở trên vẫn giữ local. V003–V005 đã tracked và unchanged nên không xuất hiện như candidate mới.

- M `.gitignore`
- M `README.md`
- M `SportHub.sln`
- M `backend/SportHub.API.Tests/DatabaseMigrationTests.cs`
- M `backend/SportHub.API.Tests/SeasonFinalizationControlTests.cs`
- M `backend/SportHub.API.Tests/SportHub.API.Tests.csproj`
- M `backend/SportHub.API.Tests/TeamEloPolicyV1Tests.cs`
- M `backend/SportHub.API/SportHub.API/Controllers/AdminRolesController.cs`
- M `backend/SportHub.API/SportHub.API/Controllers/AdminUsersController.cs`
- M `backend/SportHub.API/SportHub.API/Controllers/RankSeasonFinalizationController.cs`
- M `backend/SportHub.API/SportHub.API/Controllers/RankSeasonsController.cs`
- M `backend/SportHub.API/SportHub.API/Controllers/SportRankController.cs`
- M `backend/SportHub.API/SportHub.API/Controllers/SupportChatController.cs`
- M `backend/SportHub.API/SportHub.API/Controllers/TournamentBracketController.cs`
- M `backend/SportHub.API/SportHub.API/DTOs/Role/RoleRequests.cs`
- M `backend/SportHub.API/SportHub.API/DTOs/User/UpdateUserRolesRequest.cs`
- M `backend/SportHub.API/SportHub.API/Data/AppDbContextFactory.cs`
- M `backend/SportHub.API/SportHub.API/Data/Seed/DevelopmentSeeder.cs`
- M `backend/SportHub.API/SportHub.API/Data/Seed/PermissionSeeder.cs`
- M `backend/SportHub.API/SportHub.API/Data/Seed/RoleSeeder.cs`
- M `backend/SportHub.API/SportHub.API/Entities/RankSeason.cs`
- M `backend/SportHub.API/SportHub.API/Helpers/JwtConfiguration.cs`
- M `backend/SportHub.API/SportHub.API/Helpers/JwtHelper.cs`
- M `backend/SportHub.API/SportHub.API/Program.cs`
- M `backend/SportHub.API/SportHub.API/Services/Interfaces/IUserSportRankService.cs`
- M `backend/SportHub.API/SportHub.API/Services/RankSeasonAdminReader.cs`
- M `backend/SportHub.API/SportHub.API/Services/RankSeasonFinalizeService.cs`
- M `backend/SportHub.API/SportHub.API/Services/RankedMatchService.cs`
- M `backend/SportHub.API/SportHub.API/Services/RankingServiceCollectionExtensions.cs`
- M `backend/SportHub.API/SportHub.API/Services/RoleService.cs`
- M `backend/SportHub.API/SportHub.API/Services/SeasonFinalizationInspector.cs`
- M `backend/SportHub.API/SportHub.API/Services/SeasonLifecycleScheduler.cs`
- M `backend/SportHub.API/SportHub.API/Services/SeasonLifecycleService.cs`
- M `backend/SportHub.API/SportHub.API/Services/TournamentBracketStore.cs`
- M `backend/SportHub.API/SportHub.API/Services/UserSportRankService.cs`
- M `backend/SportHub.API/SportHub.API/SportHub.API.csproj`
- M `backend/SportHub.API/SportHub.API/appsettings.json`
- M `docs/operations/rank-seasons-finalization-runbook.md`
- M `docs/operations/rank-seasons-performance-and-rollout-readiness.md`
- M `docs/operations/rank-seasons-release-readiness-checklist.md`
- M `frontend/sporthub-user/src/App.jsx`
- M `frontend/sporthub-user/src/admin/components/admin-shell.jsx`
- M `frontend/sporthub-user/src/admin/components/season-finalization-preview.jsx`
- M `frontend/sporthub-user/src/admin/components/season-monitoring.jsx`
- M `frontend/sporthub-user/src/admin/components/tournaments/bracket.jsx`
- M `frontend/sporthub-user/src/admin/pages/permissions.jsx`
- M `frontend/sporthub-user/src/admin/pages/rank-seasons.jsx`
- M `frontend/sporthub-user/src/admin/pages/tournament-detail.jsx`
- M `frontend/sporthub-user/src/admin/pages/users.jsx`
- M `frontend/sporthub-user/src/admin/pages/venue-detail.jsx`
- M `frontend/sporthub-user/src/components/shared/season-picker.jsx`
- M `frontend/sporthub-user/src/components/shared/season-ui.jsx`
- M `frontend/sporthub-user/src/components/shared/sport-picker.jsx`
- M `frontend/sporthub-user/src/services/accessControlService.js`
- M `frontend/sporthub-user/src/services/adminUserService.js`
- M `frontend/sporthub-user/src/services/season-admin-copy.js`
- M `frontend/sporthub-user/src/services/seasonService.js`
- M `frontend/sporthub-user/src/services/userService.js`
- M `frontend/sporthub-user/src/services/venueService.js`
- M `frontend/sporthub-user/src/user/components/profile-season-history.jsx`
- M `frontend/sporthub-user/src/user/pages/profile.jsx`
- M `frontend/sporthub-user/tests/rank-season-interactions.test.mjs`
- M `frontend/sporthub-user/tests/rank-seasons.preview.test.mjs`
- M `frontend/sporthub-user/tests/rank-seasons.test.mjs`
- M `frontend/sporthub-user/tests/season-admin-copy.test.mjs`
- M `test_api.ps1`
- M `tests/SportHub.RankSeasons.Phase11.Verify/Phase11HttpChecks.cs`
- M `tests/SportHub.RankSeasons.Phase11.Verify/Program.cs`
- ?? `backend/SportHub.API.Tests/DevelopmentDemo2026Tests.cs`
- ?? `backend/SportHub.API.Tests/DevelopmentDemoAccountsTests.cs`
- ?? `backend/SportHub.API.Tests/E2EFixtureOwnershipTests.cs`
- ?? `backend/SportHub.API.Tests/HarnessSafetyHardeningTests.cs`
- ?? `backend/SportHub.API.Tests/HarnessSchemaSafetyTests.cs`
- ?? `backend/SportHub.API.Tests/LocalDotEnvConfigurationTests.cs`
- ?? `backend/SportHub.API.Tests/MatchRosterContractTests.cs`
- ?? `backend/SportHub.API.Tests/MatchRosterLockingTests.cs`
- ?? `backend/SportHub.API.Tests/OfflineSchemaExportTests.cs`
- ?? `backend/SportHub.API.Tests/PermissionAdministrationTests.cs`
- ?? `backend/SportHub.API.Tests/PersonalMatchHistoryTests.cs`
- ?? `backend/SportHub.API.Tests/RankCreationReceiptTests.cs`
- ?? `backend/SportHub.API.Tests/RankSeasonRuntimePolicyTests.cs`
- ?? `backend/SportHub.API.Tests/SeasonCompletionTests.cs`
- ?? `backend/SportHub.API.Tests/StageAReadOnlyAdmissionTests.cs`
- ?? `backend/SportHub.API/SportHub.API/.env.example`
- ?? `backend/SportHub.API/SportHub.API/Controllers/PersonalMatchHistoryController.cs`
- ?? `backend/SportHub.API/SportHub.API/Data/Seed/DefaultRolePermissions.cs`
- ?? `backend/SportHub.API/SportHub.API/Data/Seed/DevelopmentDemo2026Command.cs`
- ?? `backend/SportHub.API/SportHub.API/Data/Seed/DevelopmentDemoAccountsCommand.cs`
- ?? `backend/SportHub.API/SportHub.API/Data/Seed/RankSeasonsDemo2026Seeder.cs`
- ?? `backend/SportHub.API/SportHub.API/Helpers/AccessAdministrationGuard.cs`
- ?? `backend/SportHub.API/SportHub.API/Helpers/DatabaseConfiguration.cs`
- ?? `backend/SportHub.API/SportHub.API/Helpers/LocalDotEnvConfiguration.cs`
- ?? `backend/SportHub.API/SportHub.API/Helpers/PermissionCatalog.cs`
- ?? `backend/SportHub.API/SportHub.API/Helpers/PermissionPolicies.cs`
- ?? `backend/SportHub.API/SportHub.API/Migrations/20261119120000_ManageSupplementalRankedSchema.Designer.cs`
- ?? `backend/SportHub.API/SportHub.API/Migrations/20261119120000_ManageSupplementalRankedSchema.cs`
- ?? `backend/SportHub.API/SportHub.API/Repositories/PersonalMatchHistoryRepository.cs`
- ?? `backend/SportHub.API/SportHub.API/Services/PersonalMatchHistoryReader.cs`
- ?? `backend/SportHub.API/SportHub.API/Services/RankSeasonRuntimePolicy.cs`
- ?? `backend/SportHub.API/SportHub.API/Services/SeasonFinalizationTransaction.cs`
- ?? `docs/audits/development-demo-23-accounts-report.md`
- ?? `docs/audits/final-git-pre-push-audit-report.md`
- ?? `docs/audits/fresh-clone-fresh-database-readiness-report.md`
- ?? `docs/audits/legacy-admin-credential-remediation-report.md`
- ?? `docs/audits/rank-seasons-phase15-controlled-activation-report.md`
- ?? `docs/audits/roles-permissions-seeder-ui-audit-report.md`
- ?? `docs/operations/development-database-quickstart.md`
- ?? `docs/operations/fresh-clone-setup.md`
- ?? `docs/operations/manual-sandbox/01-dba-create.sql`
- ?? `docs/operations/manual-sandbox/02-dba-runtime-grants.sql`
- ?? `docs/operations/manual-sandbox/03-dba-bootstrap-actor.sql`
- ?? `docs/operations/manual-sandbox/04-dba-review-metadata.sql`
- ?? `docs/operations/manual-sandbox/README.md`
- ?? `docs/operations/manual-sandbox/season-completion.md`
- ?? `docs/operations/rank-seasons-development-demo-2026-guide.md`
- ?? `docs/operations/rank-seasons-local-configuration.md`
- ?? `frontend/sporthub-user/src/admin/components/tournament-workflow.jsx`
- ?? `frontend/sporthub-user/src/assets/ranks/bac.png`
- ?? `frontend/sporthub-user/src/assets/ranks/bachkim.png`
- ?? `frontend/sporthub-user/src/assets/ranks/caothu.png`
- ?? `frontend/sporthub-user/src/assets/ranks/daicaothu.png`
- ?? `frontend/sporthub-user/src/assets/ranks/dong.png`
- ?? `frontend/sporthub-user/src/assets/ranks/kimcuong.png`
- ?? `frontend/sporthub-user/src/assets/ranks/lucbao.png`
- ?? `frontend/sporthub-user/src/assets/ranks/sat.png`
- ?? `frontend/sporthub-user/src/assets/ranks/thachdau.png`
- ?? `frontend/sporthub-user/src/assets/ranks/vang.png`
- ?? `frontend/sporthub-user/src/components/shared/rank-emblem.css`
- ?? `frontend/sporthub-user/src/components/shared/rank-emblem.jsx`
- ?? `frontend/sporthub-user/src/services/access-control-ui.js`
- ?? `frontend/sporthub-user/src/services/profile-season.js`
- ?? `frontend/sporthub-user/src/services/rank-assets.js`
- ?? `frontend/sporthub-user/src/services/season-create-form.js`
- ?? `frontend/sporthub-user/src/services/tournament-workflow.js`
- ?? `frontend/sporthub-user/src/user/components/personal-match-history.jsx`
- ?? `frontend/sporthub-user/src/user/components/profile-rank-summary.jsx`
- ?? `frontend/sporthub-user/src/user/pages/profile-history.jsx`
- ?? `frontend/sporthub-user/tests/access-control.browser.mjs`
- ?? `frontend/sporthub-user/tests/access-control.fixture.html`
- ?? `frontend/sporthub-user/tests/access-control.fixture.jsx`
- ?? `frontend/sporthub-user/tests/access-control.test.mjs`
- ?? `frontend/sporthub-user/tests/create-season-ui.test.mjs`
- ?? `frontend/sporthub-user/tests/create-season.browser.mjs`
- ?? `frontend/sporthub-user/tests/create-season.fixture.html`
- ?? `frontend/sporthub-user/tests/create-season.fixture.jsx`
- ?? `frontend/sporthub-user/tests/personal-match-history.test.mjs`
- ?? `frontend/sporthub-user/tests/profile-account-tabs.test.mjs`
- ?? `frontend/sporthub-user/tests/profile-form-regression.test.mjs`
- ?? `frontend/sporthub-user/tests/profile-history-interactions.test.mjs`
- ?? `frontend/sporthub-user/tests/profile-history.browser.mjs`
- ?? `frontend/sporthub-user/tests/profile-history.fixture.html`
- ?? `frontend/sporthub-user/tests/profile-history.fixture.jsx`
- ?? `frontend/sporthub-user/tests/profile-multisport.test.mjs`
- ?? `frontend/sporthub-user/tests/profile-rank.browser.mjs`
- ?? `frontend/sporthub-user/tests/profile-rank.fixture.html`
- ?? `frontend/sporthub-user/tests/profile-rank.fixture.jsx`
- ?? `frontend/sporthub-user/tests/profile-season-stale.test.mjs`
- ?? `frontend/sporthub-user/tests/profile-seasons.test.mjs`
- ?? `frontend/sporthub-user/tests/rank-emblems.test.mjs`
- ?? `frontend/sporthub-user/tests/rank-hover.browser.mjs`
- ?? `frontend/sporthub-user/tests/rank-seasons.phase15.browser.mjs`
- ?? `frontend/sporthub-user/tests/rank-seasons.real-e2e.browser.mjs`
- ?? `frontend/sporthub-user/tests/rank-seasons.real-negative-flows.mjs`
- ?? `frontend/sporthub-user/tests/rank-seasons.transport-fault-proxy.mjs`
- ?? `frontend/sporthub-user/tests/season-monitoring-authority.test.mjs`
- ?? `frontend/sporthub-user/tests/tournament-workflow.browser.mjs`
- ?? `frontend/sporthub-user/tests/tournament-workflow.fixture.html`
- ?? `frontend/sporthub-user/tests/tournament-workflow.fixture.jsx`
- ?? `frontend/sporthub-user/tests/tournament-workflow.test.mjs`
- ?? `frontend/sporthub-user/tests/venue-security.browser.mjs`
- ?? `frontend/sporthub-user/tests/venue-security.fixture.html`
- ?? `frontend/sporthub-user/tests/venue-security.fixture.jsx`
- ?? `frontend/sporthub-user/tests/venue-security.test.mjs`
- ?? `scripts/tests/legacy-credential-safety.tests.ps1`
- ?? `tests/SportHub.RankSeasons.Phase11.Verify/ApplicationE2E.cs`
- ?? `tests/SportHub.RankSeasons.Phase11.Verify/ApplicationE2ERun.cs`
- ?? `tests/SportHub.RankSeasons.Phase11.Verify/E2EFixtureOwnership.cs`
- ?? `tests/SportHub.RankSeasons.Phase11.Verify/E2EFixtureSession.cs`
- ?? `tests/SportHub.RankSeasons.Phase11.Verify/E2EFixtureStore.cs`
- ?? `tests/SportHub.RankSeasons.Phase11.Verify/HarnessDispatch.cs`
- ?? `tests/SportHub.RankSeasons.Phase11.Verify/HarnessJournal.cs`
- ?? `tests/SportHub.RankSeasons.Phase11.Verify/HarnessReconciliation.cs`
- ?? `tests/SportHub.RankSeasons.Phase11.Verify/HarnessSchema.cs`
- ?? `tests/SportHub.RankSeasons.Phase11.Verify/HarnessTransactionState.cs`
- ?? `tests/SportHub.RankSeasons.Phase11.Verify/Phase15Scenario.cs`
- ?? `tests/SportHub.StageA.ReadOnly/Program.cs`
- ?? `tests/SportHub.StageA.ReadOnly/SportHub.StageA.ReadOnly.csproj`
- ?? `tests/SportHub.StageA.ReadOnly/StageACapturedReview.cs`
- ?? `tests/SportHub.StageA.ReadOnly/StageAExecutor.cs`
- ?? `tests/SportHub.StageA.ReadOnly/StageAReadOnlyPolicy.cs`
- ?? `scripts/manual-sandbox-owner.ps1`

## Lịch sử audit (giữ nguyên, không thay kết quả hiện hành phía trên)

20/11/2026 · branch xác minh `feat/rank-seasons` · chỉ audit source/offline.

## Kết luận

**Reconcile ngày 20/11/2026: LEGACY SEEDER MATCH; SOURCE REMEDIATED; PUSH BLOCKED — OWNER REUSE/ROTATION REVIEW REQUIRED.** Credential lịch sử trong `test_api.ps1` khớp demo ADMIN của DevelopmentSeeder cũ; default của cả bốn demo roles cũng MATCH. `git blame` xác nhận commit `24f538d279166062f299d0b9650d12751c5f9e6f`, vẫn trong history develop và cached origin refs. Trạng thái account/reuse hiện tại INCONCLUSIVE. Script đã gỡ ADMIN flow, fail closed trước mọi request; USER reference scenarios dùng generated passwords thay literals. Static safety regression mới **18 checks/13 scripts PASS**. Inventory vẫn **215 = 68 modified + 147 untracked**, 0 staged/deleted. Xem [remediation/reconciliation report](legacy-admin-credential-remediation-report.md); audit/follow-up 212-file bên dưới là evidence lịch sử, không phải rerun full suites.

Audit không stage/commit/push/merge/reset/restore, không kết nối database, không chạy migration/Seeder/API hoặc gọi mutation. Không đọc/chỉnh/xóa `.env`, User Secrets, private registry, backup hay evidence DB. Build solution có biên dịch cả project verification cũ; không chạy các executable đó hoặc truy cập Phase 7 clone.

## Inventory chính xác

**Delta 23-demo-accounts:** owner đã yêu cầu workflow Development riêng cho 20 USER + ADMIN/OWNER/STAFF với shared password cấu hình. Thêm command, tests và [báo cáo 23 accounts](development-demo-23-accounts-report.md); các dependency mới đã có trong phụ lục. Tổng hiện tại **218 = 68 modified + 150 untracked**, 0 staged/deleted. Backend mới **457 PASS/1 SKIP**, solution Release build PASS; chỉ source/offline, không seed thực tế. Authorization demo mới không đóng historical reuse review hoặc bật Finalization/Scheduler.

**Delta remediation hiện tại:** thêm modified `test_api.ps1`, new `scripts/tests/legacy-credential-safety.tests.ps1` và new `docs/audits/legacy-admin-credential-remediation-report.md`. Tổng mới **215**, phụ lục đã cập nhật. Không stage/commit/push; không sửa source backend/frontend hoặc auth business logic.

- Đầu audit: **211 file**, gồm **67 modified + 144 untracked**; **0 added trong index, 0 deleted, 0 renamed, 0 unmerged, 0 staged**. Dùng `git status --porcelain=v1 --untracked-files=all`, không đếm directory rút gọn thành một file.
- Bàn giao có thêm chính báo cáo này: **212 candidate files = 67 modified + 145 untracked**. Danh sách từng file ở phụ lục; các file ignored không nằm trong số này.
- Không có source change trong lượt audit. Chỉ tạo báo cáo này và ignored logs/metadata audit dưới `.local-database/prepush-audit/` hoặc `prepush-*.tmp.log`.
- `docs/database/versions/V003__ranked_match_provenance.sql`, V004 và V005 đã tracked, không có content change trong inventory cuối; không tạo bản sao hoặc stage migration SQL trùng.

## Kiểm thử mới

| Kiểm tra | Kết quả thực tế |
|---|---|
| API Release build `--no-restore` | PASS, 0 warnings / 0 errors |
| Toàn bộ `SportHub.sln -c Release --no-restore` | PASS, 0 warnings / 0 errors |
| Backend xUnit offline | **434 PASS, 1 SKIP, 0 FAIL**, MySQL opt-in tắt |
| Frontend tests tuần tự | **214 PASS, 0 FAIL** |
| Frontend production build | PASS |
| `git diff --check` với tracked changes | PASS; LF/CRLF warnings không phải lỗi nội dung |
| Whitespace check riêng 134 file text untracked ban đầu | **2 findings**, xem dưới |
| Missing static frontend import/project reference/solution csproj path | **0** |
| Conflict markers/deleted files | **0 / 0** |
| Real MySQL / clean clone restore / browser real API | NOT_EXECUTED |

Lệnh đã chạy: API build, solution build, `dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj -c Release --no-restore` với output dưới local audit directory; `node --test --test-concurrency=1 tests/*.test.mjs`; `npm.cmd run build`. Không chạy `.e2e.mjs`, browser runner, SQL hoặc migration CLI update. `Module2MySqlTests.MySqlReservationConcurrencyStaffScopeAndCheckIn` SKIP có chủ ý. Không dùng kết quả 434/214 của lượt trước thay kết quả này.

**Whitespace phát hiện trong audit gốc (đã xử lý ở follow-up):**

1. `backend/SportHub.API/SportHub.API/.env.example:46` — new blank line at EOF.
2. `docs/audits/rank-seasons-post-phase15-pr-readiness-report.md:478` — new blank line at EOF.

Theo yêu cầu owner, follow-up chỉ bỏ dòng trống dư, giữ đúng một newline cuối mỗi file, không đổi nội dung khác. Đây là hygiene findings, không phải secret leak hay lỗi build. `git diff --check` không kiểm tra untracked files; follow-up đã check riêng cả 135 text files untracked và PASS.

## Secrets và file phải giữ local

Đã scan **695 file text tracked + untracked hợp lệ** bằng quy tắc chỉ xuất tên file/dòng/rule; không xuất literal values. Bỏ qua `.env` thật, ignored directories, private artifacts, binary credentials/archives. Kiểm tra JSON chỉ báo tên field nếu có sensitive value; không đưa giá trị vào tool output/report.

- Candidate modified/new: không phát hiện private key, Azure AccountKey literal, Google secret/PAT/JWT literal hoặc sensitive JSON setting không rỗng theo các quy tắc này. Đây là **bounded source scan**, không phải chứng nhận không thể có secret dưới mọi encoding/tên field hoặc trong toàn Git history.
- `.env` backend: ignored bởi `.gitignore`, không tracked. `git ls-files` các path `.env`, secrets.json, registry, authority.lock, key/cert/dump/log/build outputs không trả về file cần loại khỏi index. `git log --all -- <.env paths>` không có path `.env` trong local refs hiện có. Không đọc nội dung/history blobs `.env`, không fetch remote; không suy ra mọi secret chưa từng được commit ở filename khác.
- `.env.*` được ignore, exception `.env.example` được giữ. Google Login, Password Reset OTP và Gmail SMTP vẫn **PLANNED / NOT IMPLEMENTED**, placeholders không có credentials thật. Không sửa các keys owner đã chuẩn bị trong `.env` riêng.
- **Legacy cần owner review:** `test_api.ps1:15,24,52,58` đã tracked, không modified, chứa password literals trong register/login/test flow; dòng 58 là admin login. Không biết credential còn hiệu lực hay chỉ sample. Không chạy script hoặc thử login để xác minh. Nếu từng dùng cho account thật, owner cần thay/rotate và review lịch sử trước push; không chỉ thêm ignore là đủ. Không ghi password/username literal vào báo cáo.
- Scanner còn thấy password literals trong test fixtures cũ: `frontend/sporthub-user/tests/auth-api.e2e.mjs`, `team-api.e2e.mjs`, `tests/SportHub.ModuleTests/{ModuleSuite,TeamEnhancementSuite,TeamSuite}.cs`, `tests/SportHub.RankSeasons.Phase2.Verify/ModuleRegression.cs`. Không thuộc changed candidates; fixture/test context không chứng minh là production secret. Owner cần bảo đảm không tái sử dụng các passwords đó cho account thật. Không sửa/xóa tests để scan PASS.
- Không thấy owner-specific absolute filesystem path trong source/tooling đã scan. Có một path minh họa trong documentation; không phải import runtime. `C:/Program Files`/temporary synthetic paths và relative local tools paths không phải dependency vào user profile của owner. Không kiểm tra secret environment values.

| Tuyệt đối không đưa vào Git | Trạng thái kiểm tra |
|---|---|
| `.env`, `.env.production`, `.env.local`, `.env.*.local`, keys/token/private cert | Env variants ignored; không có trong tracked/candidate inventory |
| User Secrets / exported secrets / credentials | Không đọc; store thật ngoài repo, không copy vào report |
| DB dump/backup, private trigger/DEFINER evidence | Local evidence dưới `.local-database/` ignored; không đọc |
| registry.json, authority.lock, journal, recovery artifacts | Không tracked; không đọc/chỉnh/cleanup |
| prepush/other logs | `*.log` ignored, không stage |
| bin/obj, node_modules, dist | Ignored, không tracked |
| `backend/SportHub.API/SportHub.API/wwwroot/uploads/` | Runtime user data ignored; không nhầm với source rank PNG |
| Original `Rank.zip` | Không thuộc candidate inventory, không cần cho build; không xóa/đọc archive |

Lưu ý: root `secrets.json`, một file dump tên tùy ý hoặc `backup.sql` nằm ngoài local directory không được bảo vệ chỉ nhờ `.local-database/` rule. Không có chúng trong inventory hiện tại; nếu xuất thêm về sau phải giữ local và kiểm tra lại tên/index trước staging. Không ignore toàn bộ `*.sql` vì sẽ làm mất versioned schema và reviewed DBA scripts.

## Migration 18, SQL resources và dependency closure

- Migration mới và Designer đều có trên disk nhưng **untracked**: `20261119120000_ManageSupplementalRankedSchema{,.Designer}.cs`. Phải đi cùng nhau, cùng csproj chứa `EmbeddedResource Include="../../../docs/database/versions/V00*.sql"` và tests chain/export. Không chỉ commit `.cs` bỏ Designer.
- Ba SQL V003/V004/V005 đã tracked; **3/3 normalized LF SHA-256 khớp pin** của migration 18. Không sửa lịch sử SQL hoặc hash để né lỗi.
- Offline tests xác minh 18 compiled migrations, snapshot/model consistency và SQL-generation connection Closed. Source expected inventory 34 tables gồm history / 23 triggers, không phải live metadata PASS.
- Migration 18 chỉ cho supplemental schema mới: admission từ chối partial/existing tables, Down bị chặn, MySQL DDL không atomic. Manual DB có 17 migrations + V003–V005 **không được apply 18**. Fresh MySQL vẫn NOT_VERIFIED; Linux/case-sensitive table names, binary logging/trigger privileges, DEFINER và FK dependencies cần DBA review riêng.
- Không thiếu explicit ProjectReference/Compile source hoặc csproj path trong solution. Wildcard-linked Harness files đã compile bằng solution/xUnit, nhưng clone sẽ thiếu nếu bỏ untracked harness files.
- `SportHub.API.Tests.csproj` mới link `E2EFixtureOwnership.cs`, `Harness*.cs`, `StageAReadOnlyPolicy.cs` từ test directories. Không commit project file mà quên các implementation này. `SportHub.sln` thêm StageA project, cần cả csproj/Program/Executor/Policy/CapturedReview.
- `Program.cs`, DI extensions, controller/service contracts liên kết với new config/demo/runtime/permission/history helpers. Không commit riêng các modified files và bỏ new files. Backend build local hiện dùng working tree đầy đủ, không phải bằng chứng một staged subset tự compile.
- Frontend static imports tương đối/alias resolve đầy đủ, không thiếu module trong source hiện tại. npm lockfiles/dependency manifests không bị thay đổi trong batch. Browser harness dùng local Playwright tools ngoài package.json, máy clone cần thiết lập riêng; chưa chứng minh browser runner portable sau clone.

## Rank assets

Mapping tại `frontend/sporthub-user/src/services/rank-assets.js`, dùng `@/assets/ranks/` và shared RankEmblem/season UI. Đã xác minh 10 imports, file tồn tại, PNG signature hợp lệ, dimensions hợp lệ và build Vite thành công. Tất cả **untracked, không ignored**; phải commit cùng source để clone hiển thị được.

| Tier | File dưới `frontend/sporthub-user/src/assets/ranks/` |
|---|---|
| IRON | sat.png |
| BRONZE | dong.png |
| SILVER | bac.png |
| GOLD | vang.png |
| PLATINUM | bachkim.png |
| EMERALD | lucbao.png |
| DIAMOND | kimcuong.png |
| MASTER | caothu.png |
| GRANDMASTER | daicaothu.png |
| CHALLENGER | thachdau.png |

Không dùng path tuyệt đối đến Rank.zip hoặc thư mục owner để load ảnh. ZIP không phải build dependency khi PNG/mapping/shared CSS/component được commit đầy đủ. Audit không xóa archive hay ảnh gốc.

## Xóa logic và nguy cơ regression cần review

Không có file deleted; có nhiều đoạn code thay thế lớn, không được đánh đồng với “không đổi hành vi”:

| Thay đổi đã review | Hành vi/risks cần kiểm thử sau approval |
|---|---|
| `permissions.jsx` giảm mạnh code, chuyển sang editor động | Đủ 43/future permissions, giữ hidden/custom grants khi full replace, sensitive confirmation, 401/403/409; tests offline PASS |
| `PermissionSeeder` rút gọn + explicit default matrix | Không backfill existing roles; OWNER/ADMIN từng dựa role bypass có thể 403. Không tự grant để né lỗi |
| `Program.cs` bỏ implicit DevelopmentSeeder/DataSeeder và root fallback | Fresh startup không có dummy users/ADMIN; bắt buộc connection riêng, opt-in demo. Đây là thay đổi vận hành cần README/setup mới |
| `AccessAdministrationGuard` và policy exact grants | Self elevation bị chặn; mutation có locking reads/transaction, runtime MySQL grants và revocation/concurrency chưa test live. Read-only STAFF có thể gọi getRoles không có VIEW_ROLES và nhận 403/log trong Users UI; không phải mất VIEW_USERS nhưng cần UX review |
| Support controller authentication/policies | Đọc messages và staff actions nay cần exact support grant + role/resource scope; các account cũ thiếu grants có thể bị từ chối |
| RankSeason completion/runtime/transaction/lifecycle extraction | Đây là thay đổi backend nhạy cảm kế thừa, không chỉ UI. Review atomic close/finalize, rollback, retry/AlreadyFinalized, version/fingerprint, snapshot/audit. Không đổi công thức Elo calculator; không chạy lại Season 1 |
| Scheduler thêm owned SeasonIds, audit/version output | Default vẫn Disabled; chỉ activate/close đến CLOSING, không tự reset. Không bật vì build PASS |
| Start roster GET read path và Start write lock | Read-only roster không lấy write-intent lock; Start giữ validation/locking. Offline regression PASS, chưa gọi MySQL/API thật |
| Profile layout/history + real personal match reader | Giữ form/avatar và routes; CLOSED dùng snapshot, match Elo lấy provenance, không suy ra từ live Elo. Offline tests PASS |
| Tournament detail thay placeholder bằng shared workflow | Form/roster/start/result payload và role buttons cần review, API/real lifecycle regression chưa chạy lượt này |
| Venue service bỏ auto-sync khi import và retry/escalation writes | Không tự PUT facilities từ local state khi load; save phải explicit. Không khôi phục auto-write chỉ để giữ hành vi cũ; offline tests bảo vệ flow mới |

Không thấy removed lifetime counter/Elo formula source trong changed inventory; các engine transaction/protocol changes vẫn cần chuyên gia review. Offline PASS không thay test full business flow trên throwaway DB được owner duyệt. Không liên hệ hay sửa protected databases để kiểm chứng.

## Kế hoạch commit/push đề xuất — chưa thực hiện

1. **Backend/runtime/tooling coherent commit:** config/secrets loading (không secret), migration18+resource packaging, controlled completion/history, permission guards/defaults, demo guards, toàn bộ backend tests và linked harness/StageA project, solution + các operation source resources/scripts mà tests cần. Message gợi ý: `feat(rank-seasons): complete controlled runtime and offline safety coverage`.
2. **Frontend coherent commit:** shared rank assets/components, profile/history, admin completion/permissions/tournament/venue UX và mọi helper/API client/fixtures/tests liên quan. Message: `feat(ui): complete rank history and season administration`.
3. **Documentation/config examples/hygiene:** README, setup/operations/audits, safe `.env.example` và ignore rules nếu chưa gộp vào commit1. Message: `docs: document fresh setup and permission rollout limits`.

Đây là nhóm review, không phải lệnh stage đã được approve. Shared `Program.cs`, DI, csproj, App.jsx và test compile links có dependencies chéo: nếu muốn tách thêm config/permission/finalization thành commit nhỏ, cần review/stage hunk có chủ đích và build/test mỗi cây commit. Không stage cả file dùng chung sớm khi helper còn ở commit sau; nếu không tách an toàn thì gộp nhóm phụ thuộc. Versioned SQL đã tracked phải có sẵn ở base, không thêm bản sao.

Trước chốt staging: xử lý hai EOF findings, owner xác nhận legacy literal credentials là synthetic/đã vô hiệu nếu từng dùng thật, review high-risk backend changes và toàn danh sách phụ lục. Sau owner yêu cầu staging mới chọn explicit paths, xem `git diff --cached --name-status`/redacted secret scan, kiểm tra đúng 10 PNG và dependency closure, chạy checks trên staged tree. Sau commit được duyệt, push branch để review PR, không merge tự động. Không yêu cầu fresh MySQL PASS để lưu source vào Git nhưng **không được tuyên bố production/fresh-install ready** từ audit này.

Evidence local ignored: `.local-database/prepush-audit/inventory.json`, `new-file-whitespace.json`, `prepush-*.tmp.log`. Chúng chỉ là audit artifacts, không stage. Không có secret values trong report.

## Follow-up — Pre-staging Hygiene & Legacy Credential Review

Ngày 20/11/2026: sửa hai EOF và cập nhật chính báo cáo này. Mỗi file giảm đúng 1 byte newline dư; body trước EOF giữ nguyên. Không sửa code, credentials, `.env` thật hoặc User Secrets; không chạy test có server, thử login hoặc kết nối database.

### Phân loại bằng chứng source

| File/phạm vi | Bằng chứng đã che giá trị | Kết luận |
|---|---|---|
| `test_api.ps1:11–26,40–54` | Tạo username theo thời gian, register rồi login/đổi password trong cùng script; có literal first/next password | SYNTHETIC TEST INTENT; không chứng minh account/password chưa từng bị reuse bên ngoài |
| `test_api.ps1:58–59` | Login ADMIN bằng username/password literal có sẵn; không tạo ADMIN trong script, không có target opt-in/approval guard; có mutation tiếp theo | **OWNER REVIEW REQUIRED / PUSH BLOCKED**; không đủ evidence coi credential chỉ là fixture hoặc đã vô hiệu |
| `frontend/sporthub-user/tests/auth-api.e2e.mjs:27–30,37` | Tự register user test. Một hardcoded ADMIN pair khớp account/password được runner `tests/SportHub.ModuleTests/Program.cs:52–57` tạo và hash | RUNNER-OWNED FIXTURE theo source; không chứng minh an toàn khi chạy standalone với API override tùy ý |
| `frontend/sporthub-user/tests/team-api.e2e.mjs:16,32,35,46,47,49` | **6/6** hardcoded login calls khớp user/password fixture được `TeamSuite.cs` AddUser tạo/hash trước khi dùng; runner truyền API URL test | RUNNER-OWNED FIXTURE trong intended runner; API env opt-in không tự chứng minh target cô lập |
| `tests/SportHub.ModuleTests/ModuleSuite.cs:31–32,68–73,105,128–145` | Constants dùng register/password-change/negative validation; ADMIN login khớp fixture Program tạo trước suite | SYNTHETIC FIXTURE / NEGATIVE INPUT |
| `tests/SportHub.ModuleTests/TeamSuite.cs:18,31–36,62–69` | Password constant được HashPassword cho User mới trong AddUser rồi login fixture | SYNTHETIC FIXTURE |
| `tests/SportHub.ModuleTests/TeamEnhancementSuite.cs` | Constant được helper tạo/hash test users sử dụng, không lấy credential owner | SYNTHETIC FIXTURE |
| `tests/SportHub.RankSeasons.Phase2.Verify/ModuleRegression.cs:23–24,58–61,82–91` | fixturePassword hash vào user registry-owned trong transaction; literal khác là failed-login input; có rollback/verify | SYNTHETIC FIXTURE / NEGATIVE INPUT; không chạy harness trong follow-up |

So sánh login pairs được thực hiện nội bộ bởi script phân tích source, chỉ xuất số lượng/boolean, không username, password hoặc token values. Không đọc hash thật, `.env`, User Secrets hay registry contents. Source chứng minh intended fixture ownership, không chứng minh các literal chưa từng bị reuse làm password thật.

**Security blocker:** `test_api.ps1` đã tracked, không modified và không thuộc 212 changed candidates. Chưa thể kết luận có credential thật bị leak; nhưng privileged hardcoded login không có nguồn provisioning trong script là rủi ro cụ thể cần owner xác minh. Nếu từng dùng cho account thật/đang dùng ở đâu: owner rotate/revoke tại nơi đó, rà reuse và review lịch sử trước push. Nếu owner xác nhận chỉ là sample, account chưa tồn tại hoặc đã vô hiệu: lưu attestation để quyết định đóng blocker. Không tự login, đổi mật khẩu, xóa script hoặc clean Git history.

**Đề xuất source riêng, chưa triển khai:** operational script nhận username/password/target qua secure runtime input hoặc test-only configuration với target/approval guard, không fallback literal. Các key dự kiến có thể là `SPORTHUB_TEST_ADMIN_USERNAME`/`SPORTHUB_TEST_ADMIN_PASSWORD`; không log/export values. Runner-owned fixtures có thể sinh password theo run, truyền trong process test scope, không argv hoặc credential owner. Negative-validation literals/isolated fixtures có thể giữ nếu ghi rõ test-only. Chuyển sang env không thay rotation nếu credential đã lộ. Không sửa code trong follow-up này.

### Kiểm tra thực hiện lại

- Tracked `git diff --check`: **PASS**; kiểm tra riêng **135 file text untracked: PASS**, không còn EOF findings.
- Static frontend imports và explicit csproj references: **0 missing**. Dependencies source mới đều nằm trong tracked files hoặc danh sách 212 candidates; không thấy required source import vào ignored local artifacts. Phải commit đầy đủ các file đang untracked, không chỉ modified files.
- Migration 18 + Designer còn nguyên; SQL SHA-256 **3/3 match**. Rank PNG/import **10/10 hợp lệ**, đều có trong candidate list. Không apply migration hoặc đọc database.
- `.env` thật chỉ check path/index: **ignored, không tracked**, không đọc nội dung. Secrets runtime là cấu hình riêng. Browser runners vẫn cần Playwright local tooling; không chạy và không chứng nhận tính portable của browser harness.
- Danh sách không tăng/giảm: **212 = 67 modified + 145 untracked**, 0 staged/deleted. Lượt này chỉ sửa nội dung hai EOF và chính báo cáo này; không thêm report khác. Phụ lục vẫn giữ đúng 212 paths.
- **Không chạy lại tests/build** vì không đổi source. 434 PASS/1 SKIP và 214 PASS phía trên là evidence audit gốc; whitespace/dependency/asset/ignore checks trong phần này là kết quả mới.

**Quyết định: BLOCKED (legacy credential owner review), không stage/commit/push.** Hygiene/dependency checks đã hoàn tất. Không có security finding mới trong changed source theo bounded scan, nhưng chưa đủ căn cứ đóng privileged legacy credential risk. Fresh MySQL NOT_VERIFIED và runtime gates Disabled giữ nguyên.

## Phụ lục — danh sách candidate cần commit sau review

Tất cả file dưới đây là source/assets/tests/tài liệu hợp lệ theo chức năng, không phải tự động stage. Hai EOF findings đã được xử lý trong follow-up. Bảng bao gồm báo cáo này; không bao gồm ignored local files và các file tracked không đổi như V003–V005/lockfiles.

### Repository root (4)

| Git status | File | Ghi ch? |
|---|---|---|
| Modified | `.gitignore` | Review before commit |
| Modified | `README.md` | Review before commit |
| Modified | `SportHub.sln` | Review before commit |
| Modified | `test_api.ps1` | Privileged flow removed; unconditional fail-closed guard |

### Backend / tests (66)

| Git status | File | Ghi ch? |
|---|---|---|
| Modified | `backend/SportHub.API.Tests/DatabaseMigrationTests.cs` | Review before commit |
| Modified | `backend/SportHub.API.Tests/SeasonFinalizationControlTests.cs` | Review before commit |
| Modified | `backend/SportHub.API.Tests/SportHub.API.Tests.csproj` | Review before commit |
| Modified | `backend/SportHub.API.Tests/TeamEloPolicyV1Tests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/DevelopmentDemoAccountsTests.cs` | Offline 23-account/target/preservation regression |
| Modified | `backend/SportHub.API/SportHub.API/Controllers/AdminRolesController.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Controllers/AdminUsersController.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Controllers/RankSeasonFinalizationController.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Controllers/RankSeasonsController.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Controllers/SportRankController.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Controllers/SupportChatController.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Controllers/TournamentBracketController.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/DTOs/Role/RoleRequests.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/DTOs/User/UpdateUserRolesRequest.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Data/AppDbContextFactory.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Data/Seed/DevelopmentSeeder.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Data/Seed/PermissionSeeder.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Data/Seed/RoleSeeder.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Entities/RankSeason.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Helpers/JwtConfiguration.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Helpers/JwtHelper.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Program.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Services/Interfaces/IUserSportRankService.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Services/RankSeasonAdminReader.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Services/RankSeasonFinalizeService.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Services/RankedMatchService.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Services/RankingServiceCollectionExtensions.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Services/RoleService.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Services/SeasonFinalizationInspector.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Services/SeasonLifecycleScheduler.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Services/SeasonLifecycleService.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Services/TournamentBracketStore.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/Services/UserSportRankService.cs` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/SportHub.API.csproj` | Review before commit |
| Modified | `backend/SportHub.API/SportHub.API/appsettings.json` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/DevelopmentDemo2026Tests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/E2EFixtureOwnershipTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/HarnessSafetyHardeningTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/HarnessSchemaSafetyTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/LocalDotEnvConfigurationTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/MatchRosterContractTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/MatchRosterLockingTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/OfflineSchemaExportTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/PermissionAdministrationTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/PersonalMatchHistoryTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/RankCreationReceiptTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/RankSeasonRuntimePolicyTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/SeasonCompletionTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API.Tests/StageAReadOnlyAdmissionTests.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/.env.example` | EOF fixed; content unchanged |
| Untracked | `backend/SportHub.API/SportHub.API/Controllers/PersonalMatchHistoryController.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Data/Seed/DefaultRolePermissions.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Data/Seed/DevelopmentDemoAccountsCommand.cs` | Explicit approved Development-only accounts command; no normal startup seed |
| Untracked | `backend/SportHub.API/SportHub.API/Data/Seed/DevelopmentDemo2026Command.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Data/Seed/RankSeasonsDemo2026Seeder.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Helpers/AccessAdministrationGuard.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Helpers/DatabaseConfiguration.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Helpers/LocalDotEnvConfiguration.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Helpers/PermissionCatalog.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Helpers/PermissionPolicies.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Migrations/20261119120000_ManageSupplementalRankedSchema.Designer.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Migrations/20261119120000_ManageSupplementalRankedSchema.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Repositories/PersonalMatchHistoryRepository.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Services/PersonalMatchHistoryReader.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Services/RankSeasonRuntimePolicy.cs` | Review before commit |
| Untracked | `backend/SportHub.API/SportHub.API/Services/SeasonFinalizationTransaction.cs` | Review before commit |

### Documentation / SQL / manifests (44)

| Git status | File | Ghi ch? |
|---|---|---|
| Modified | `docs/operations/rank-seasons-finalization-runbook.md` | Review before commit |
| Modified | `docs/operations/rank-seasons-performance-and-rollout-readiness.md` | Review before commit |
| Modified | `docs/operations/rank-seasons-release-readiness-checklist.md` | Review before commit |
| Untracked | `docs/audits/development-database-simplification-report.md` | Review before commit |
| Untracked | `docs/audits/development-demo-23-accounts-report.md` | 23-demo source/offline evidence and owner run instructions |
| Untracked | `docs/audits/legacy-admin-credential-remediation-report.md` | Source fixed; owner reuse review remains open |
| Untracked | `docs/audits/final-git-pre-push-audit-report.md` | Review before commit |
| Untracked | `docs/audits/fresh-clone-fresh-database-readiness-report.md` | Review before commit |
| Untracked | `docs/audits/profile-account-history-ui-report.md` | Review before commit |
| Untracked | `docs/audits/profile-real-match-history-read-report.md` | Review before commit |
| Untracked | `docs/audits/rank-season-one-button-completion-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-development-demo-2026-seeder-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-final-e2e-hardening-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-phase14-2-real-mysql-e2e-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-phase14-3-real-application-e2e-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-phase14-3b-real-application-e2e-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-phase15-controlled-activation-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-post-phase15-a05-security-and-e2e-preflight-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-post-phase15-harness-safety-hardening-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-post-phase15-p1-remediation-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-post-phase15-pr-readiness-report.md` | EOF fixed; content unchanged |
| Untracked | `docs/audits/rank-seasons-stage-a-read-only-mysql-preflight-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-stage-a-real-mysql-read-only-verification-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-stage-a1-owner-dba-approval-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-stage-a1b-evidence-verification-report.md` | Review before commit |
| Untracked | `docs/audits/rank-seasons-stage-a1b-owner-supervised-dba-metadata-report.md` | Review before commit |
| Untracked | `docs/audits/roles-permissions-seeder-ui-audit-report.md` | Review before commit |
| Untracked | `docs/operations/development-database-quickstart.md` | Review before commit |
| Untracked | `docs/operations/fresh-clone-setup.md` | Review before commit |
| Untracked | `docs/operations/manual-sandbox/01-dba-create.sql` | Review before commit |
| Untracked | `docs/operations/manual-sandbox/02-dba-runtime-grants.sql` | Review before commit |
| Untracked | `docs/operations/manual-sandbox/03-dba-bootstrap-actor.sql` | Review before commit |
| Untracked | `docs/operations/manual-sandbox/04-dba-review-metadata.sql` | Review before commit |
| Untracked | `docs/operations/manual-sandbox/05-propose-finalize-permission.sql` | Review before commit |
| Untracked | `docs/operations/manual-sandbox/README.md` | Review before commit |
| Untracked | `docs/operations/manual-sandbox/export-schema-fix.md` | Review before commit |
| Untracked | `docs/operations/manual-sandbox/season-completion.md` | Review before commit |
| Untracked | `docs/operations/rank-seasons-development-demo-2026-guide.md` | Review before commit |
| Untracked | `docs/operations/rank-seasons-local-configuration.md` | Review before commit |
| Untracked | `docs/operations/rank-seasons-stage-a1-dba-metadata-readonly.sql` | Review before commit |
| Untracked | `docs/operations/rank-seasons-stage-a1-owner-baseline-approval-checklist.md` | Review before commit |
| Untracked | `docs/operations/rank-seasons-stage-a1-trigger-source-manifest.json` | Review before commit |
| Untracked | `docs/operations/rank-seasons-stage-a1b-owner-workbench-guide.md` | Review before commit |
| Untracked | `docs/operations/rank-seasons-stage-a1b-owner-workbench-metadata-readonly.sql` | Review before commit |

### Frontend / assets / tests (82)

| Git status | File | Ghi ch? |
|---|---|---|
| Modified | `frontend/sporthub-user/src/App.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/admin/components/admin-shell.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/admin/components/season-finalization-preview.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/admin/components/season-monitoring.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/admin/components/tournaments/bracket.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/admin/pages/permissions.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/admin/pages/rank-seasons.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/admin/pages/tournament-detail.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/admin/pages/users.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/admin/pages/venue-detail.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/components/shared/season-picker.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/components/shared/season-ui.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/components/shared/sport-picker.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/services/accessControlService.js` | Review before commit |
| Modified | `frontend/sporthub-user/src/services/adminUserService.js` | Review before commit |
| Modified | `frontend/sporthub-user/src/services/season-admin-copy.js` | Review before commit |
| Modified | `frontend/sporthub-user/src/services/seasonService.js` | Review before commit |
| Modified | `frontend/sporthub-user/src/services/userService.js` | Review before commit |
| Modified | `frontend/sporthub-user/src/services/venueService.js` | Review before commit |
| Modified | `frontend/sporthub-user/src/user/components/profile-season-history.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/src/user/pages/profile.jsx` | Review before commit |
| Modified | `frontend/sporthub-user/tests/rank-season-interactions.test.mjs` | Review before commit |
| Modified | `frontend/sporthub-user/tests/rank-seasons.preview.test.mjs` | Review before commit |
| Modified | `frontend/sporthub-user/tests/rank-seasons.test.mjs` | Review before commit |
| Modified | `frontend/sporthub-user/tests/season-admin-copy.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/src/admin/components/tournament-workflow.jsx` | Review before commit |
| Untracked | `frontend/sporthub-user/src/assets/ranks/bac.png` | Review before commit |
| Untracked | `frontend/sporthub-user/src/assets/ranks/bachkim.png` | Review before commit |
| Untracked | `frontend/sporthub-user/src/assets/ranks/caothu.png` | Review before commit |
| Untracked | `frontend/sporthub-user/src/assets/ranks/daicaothu.png` | Review before commit |
| Untracked | `frontend/sporthub-user/src/assets/ranks/dong.png` | Review before commit |
| Untracked | `frontend/sporthub-user/src/assets/ranks/kimcuong.png` | Review before commit |
| Untracked | `frontend/sporthub-user/src/assets/ranks/lucbao.png` | Review before commit |
| Untracked | `frontend/sporthub-user/src/assets/ranks/sat.png` | Review before commit |
| Untracked | `frontend/sporthub-user/src/assets/ranks/thachdau.png` | Review before commit |
| Untracked | `frontend/sporthub-user/src/assets/ranks/vang.png` | Review before commit |
| Untracked | `frontend/sporthub-user/src/components/shared/rank-emblem.css` | Review before commit |
| Untracked | `frontend/sporthub-user/src/components/shared/rank-emblem.jsx` | Review before commit |
| Untracked | `frontend/sporthub-user/src/services/access-control-ui.js` | Review before commit |
| Untracked | `frontend/sporthub-user/src/services/profile-season.js` | Review before commit |
| Untracked | `frontend/sporthub-user/src/services/rank-assets.js` | Review before commit |
| Untracked | `frontend/sporthub-user/src/services/season-create-form.js` | Review before commit |
| Untracked | `frontend/sporthub-user/src/services/tournament-workflow.js` | Review before commit |
| Untracked | `frontend/sporthub-user/src/user/components/personal-match-history.jsx` | Review before commit |
| Untracked | `frontend/sporthub-user/src/user/components/profile-rank-summary.jsx` | Review before commit |
| Untracked | `frontend/sporthub-user/src/user/pages/profile-history.jsx` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/access-control.browser.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/access-control.fixture.html` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/access-control.fixture.jsx` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/access-control.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/create-season-ui.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/create-season.browser.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/create-season.fixture.html` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/create-season.fixture.jsx` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/personal-match-history.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-account-tabs.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-form-regression.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-history-interactions.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-history.browser.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-history.fixture.html` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-history.fixture.jsx` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-multisport.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-rank.browser.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-rank.fixture.html` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-rank.fixture.jsx` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-season-stale.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/profile-seasons.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/rank-emblems.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/rank-hover.browser.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/rank-seasons.phase15.browser.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/rank-seasons.real-e2e.browser.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/rank-seasons.real-negative-flows.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/rank-seasons.transport-fault-proxy.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/season-monitoring-authority.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/tournament-workflow.browser.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/tournament-workflow.fixture.html` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/tournament-workflow.fixture.jsx` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/tournament-workflow.test.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/venue-security.browser.mjs` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/venue-security.fixture.html` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/venue-security.fixture.jsx` | Review before commit |
| Untracked | `frontend/sporthub-user/tests/venue-security.test.mjs` | Review before commit |

### Verification harness (18)

| Git status | File | Ghi ch? |
|---|---|---|
| Modified | `tests/SportHub.RankSeasons.Phase11.Verify/Phase11HttpChecks.cs` | Review before commit |
| Modified | `tests/SportHub.RankSeasons.Phase11.Verify/Program.cs` | Review before commit |
| Untracked | `tests/SportHub.RankSeasons.Phase11.Verify/ApplicationE2E.cs` | Review before commit |
| Untracked | `tests/SportHub.RankSeasons.Phase11.Verify/ApplicationE2ERun.cs` | Review before commit |
| Untracked | `tests/SportHub.RankSeasons.Phase11.Verify/E2EFixtureOwnership.cs` | Review before commit |
| Untracked | `tests/SportHub.RankSeasons.Phase11.Verify/E2EFixtureSession.cs` | Review before commit |
| Untracked | `tests/SportHub.RankSeasons.Phase11.Verify/E2EFixtureStore.cs` | Review before commit |
| Untracked | `tests/SportHub.RankSeasons.Phase11.Verify/HarnessDispatch.cs` | Review before commit |
| Untracked | `tests/SportHub.RankSeasons.Phase11.Verify/HarnessJournal.cs` | Review before commit |
| Untracked | `tests/SportHub.RankSeasons.Phase11.Verify/HarnessReconciliation.cs` | Review before commit |
| Untracked | `tests/SportHub.RankSeasons.Phase11.Verify/HarnessSchema.cs` | Review before commit |
| Untracked | `tests/SportHub.RankSeasons.Phase11.Verify/HarnessTransactionState.cs` | Review before commit |
| Untracked | `tests/SportHub.RankSeasons.Phase11.Verify/Phase15Scenario.cs` | Review before commit |
| Untracked | `tests/SportHub.StageA.ReadOnly/Program.cs` | Review before commit |
| Untracked | `tests/SportHub.StageA.ReadOnly/SportHub.StageA.ReadOnly.csproj` | Review before commit |
| Untracked | `tests/SportHub.StageA.ReadOnly/StageACapturedReview.cs` | Review before commit |
| Untracked | `tests/SportHub.StageA.ReadOnly/StageAExecutor.cs` | Review before commit |
| Untracked | `tests/SportHub.StageA.ReadOnly/StageAReadOnlyPolicy.cs` | Review before commit |

### Operation tooling (4)

| Git status | File | Ghi ch? |
|---|---|---|
| Untracked | `scripts/manual-sandbox-owner.ps1` | Review before commit |
| Untracked | `scripts/prepare-rank-seasons-stage-a1-metadata.mjs` | Review before commit |
| Untracked | `scripts/prepare-rank-seasons-stage-a1b-owner-metadata.mjs` | Review before commit |
| Untracked | `scripts/tests/legacy-credential-safety.tests.ps1` | Offline AST/credential regression; does not execute legacy runner |
