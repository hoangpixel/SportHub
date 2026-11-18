# Rank Seasons — Demo và kiểm thử release candidate

Hướng dẫn không cấp phép deploy, grant thật, restore, tạo DB/clone, apply migrations hoặc reset Elo thật. Clone Phase 7 ngoài phạm vi. Demo visual không database; verifier dùng owned fixtures.

## 1. Source và ứng dụng

API: `backend/SportHub.API/SportHub.API` (.NET 10/EF/MySQL Oracle provider). Frontend: `frontend/sporthub-user` (React/Vite/Node/npm theo lockfile). Kiểm branch/status trước làm việc. Không log user-secrets, credentials hoặc JWT.

**Backend startup có writes:** Program chạy RoleSeeder/PermissionSeeder ở mọi environment; Development thêm DevelopmentSeeder và optional demo venues. Audit Phase 14 không startup API lên source DB. Chỉ chạy các lệnh sau khi environment/config và phạm vi seed đã được owner cho phép:

```powershell
# Repository root, approved development environment only.
dotnet restore SportHub.sln
dotnet run --project backend/SportHub.API/SportHub.API --launch-profile http

# Terminal frontend.
cd frontend/sporthub-user
npm ci
npm run dev
```

Profile http: localhost:5170; https: localhost:7148 và 5170. Frontend axios mặc định localhost:5170/api, có VITE_API_BASE_URL. Đối chiếu CORS/certificates/Vite URL của environment. Không bật scheduler/finalize hay grant real users để demo.

## 2. Migration checks không apply

Build Release trước `--no-build`:

```powershell
dotnet ef migrations list --project backend/SportHub.API/SportHub.API --startup-project backend/SportHub.API/SportHub.API --context AppDbContext --configuration Release --no-build
dotnet ef migrations has-pending-model-changes --project backend/SportHub.API/SportHub.API --startup-project backend/SportHub.API/SportHub.API --context AppDbContext --configuration Release --no-build
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase13.ps1 -InspectOnly
```

Kỳ vọng 17 migrations/34 tables, V003–V005/FK/CHECK/triggers nhưng phải dùng inventory thực tế. Không `database update`, migrations add/remove, EnsureDeleted, DROP/TRUNCATE hoặc initialize/migrate/clone modes trong audit. Metadata/model checks không thay thế physical checks của verifier.

## 3. Demo visual/mock-only

```powershell
cd frontend/sporthub-user
$env:SPORTHUB_VISUAL_PORT='5184'
node tests/rank-seasons.visual.mjs
```

Mở localhost:5184 với `/admin/rank-seasons`, `/admin/rank-seasons/8`, `/admin/rank-seasons/readiness`, `/admin/rank-seasons/scheduler`, `/leaderboard`, `/profile`. Fake JWT/mock API chỉ loopback, không real login/API/DB; Ctrl+C dừng server của terminal này. Không dùng fixture token với real API.

Admin cần MANAGE_RANK_SEASONS. Tạo/kích hoạt/đóng nhận trận/VOID trong mock chỉ đổi state của fixture. Preview GET-only, không có POST Finalize; candidate pass không approval. Readiness/VOID không dùng preview để quyết định quyền. Fixture chung minh họa blocked/empty preview đúng DTO; preview browser suite có mocks valid/pending/missing/CLOSED/VOIDED/error/revoked riêng.

Leaderboard: tìm tên/số mùa xuyên trang trong dropdown, dùng Arrow/Enter/Escape; tải thêm bên trong dropdown. Trước/Sau cuối bảng là phân trang người chơi; đổi Sport/Season reset page. Profile chỉ actor hiện tại, CLOSED đọc immutable positions/season-only stats, VOIDED không achievement. Rank badge đủ chữ/icon, không chỉ màu; không tự tính Elo trên React.

## 4. Browser regressions hiện có

Playwright/axe ở `.local-database/rank-seasons-phase10/tools`; nếu chưa có, ghi NOT_EXECUTED hoặc cài trong QA workspace được phép, không đổi app lockfile. Edge headless/context riêng, không attach browser người dùng.

| Fixture origin | Runner tuần tự trên cùng mock state |
|---|---|
| 5179 | `node tests/rank-seasons.browser.mjs`, rồi `node tests/rank-seasons.monitoring.browser.mjs` |
| 5182 | `node tests/rank-seasons.polish.browser.mjs`, rồi `node tests/rank-seasons.rank-visual.browser.mjs` |
| 5184 | `node tests/rank-seasons.preview.browser.mjs` |

Khởi chạy fixture server đúng port ở terminal riêng. PowerShell: `$env:TEN_BIEN='value'` trước node. General dùng SPORTHUB_QA_RUN=phase14-release-final, polish SPORTHUB_POLISH_RUN=phase14-release; monitoring/rank/preview có SPORTHUB_RELEASE_QA_RUN=release để lưu riêng `.local-database/rank-seasons-phase14/release/…`. Run name chỉ chữ/số/_/-, không path. Default cũ giữ nguyên; không overwrite historical artifacts.

## 5. Tests/verifier và recovery

```powershell
# frontend/sporthub-user
npm test
npm run build

# Repository root
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-rank-seasons-phase13.ps1
git diff --check
```

Wrapper chạy restore/Release/xUnit, preflight, Phase 11–13 và source-only Phase 2–8 (bao gồm Phase 9/10.2 read contracts), EF/diff checks. Không đặt SPORTHUB_TEST_MYSQL hoặc chạy legacy ModuleTests executable tạo/xóa DB khác. Không commit private artifacts.

Registry `rs_p11_` journal exact IDs trước COMMIT; cleanup theo FK/ownership, so content hashes/canonical schema, không reset AUTO_INCREMENT. Nếu ngắt, giữ registry rồi dùng `scripts/verify-rank-seasons-phase11.ps1 -RecoverRegistryFile '<workspace>/.local-database/rank-seasons-phase11/<run>/fixtures.json'`. Nếu từ chối cleanup, điều tra dependencies, không DELETE rộng theo prefix hoặc sửa audit/receipts.

## 6. Controlled ACTIVE → CLOSING → CLOSED và VOID

Verifier tạo Sport/users/ranks riêng → UPCOMING → activation/enrollment baseline ACTIVE → Start/Result thật qua services/Team Elo V1 → CLOSING sau EndAt → preview/candidate → test-only OwnedCandidateGate delegate gate thật → snapshots mọi ranks → floor(Elo×0.5), giữ cumulative counters → CLOSED/audit cùng COMMIT. Fake clock/grants chỉ owned fixtures, không runtime switch.

Example verified: baseline 600/30/20/10 → result 609/31/21/10 → snapshot 609/1/1/0 → live 304, cumulative giữ 31/21/10. DRAW/tie-break chỉ bracket; FORFEIT không đổi Elo/counters; WALKOVER chưa start không tạo activity để đủ finalize.

Empty A/B/C dùng VOID có current MANAGE grant/reason/locked evidence sau EndAt; terminal, không reset/achievement snapshots, có audit. Pending/unbound/legacy thiếu proof không được giả làm empty. Không tự repair legacy.

## 7. Production 503 và chuẩn bị staging

POST finalize cần FINALIZE_RANK_SEASONS, JWT/current active DB account và expectedVersion/hash/ack. Default DI vẫn Unavailable: actor hợp lệ có quyền nhận **503 PRODUCTION_FINALIZE_UNAVAILABLE**; thiếu quyền/account có thể 401/403 trước 503. Không role/config/header/query bypass. Không có nút POST finalize trên frontend.

Chưa demo real reset, real grants, restore/legacy rehearsal hoặc production SLO trong phạm vi này. [Release checklist](../operations/rank-seasons-release-readiness-checklist.md) yêu cầu approved environment/data/DB privileges/backup-restore/SLO/monitoring riêng. Lost response sau COMMIT: verify durable audit/snapshots, retry cùng intent; không reset lại hay bù Elo bằng SQL.
