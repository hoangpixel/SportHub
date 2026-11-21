# Kiểm tra giao diện xem trước chốt mùa và bàn giao staging

Phase 12 chỉ có GET preview; production finalize và scheduler tiếp tục tắt. Checklist này không cho phép mở DI gate, cấp quyền thật, tạo staging database hoặc dùng clone Phase 7.

## Giao diện và quyền

- [x] Chi tiết mùa hiển thị “Xem trước kết quả chốt mùa”, dùng route có MANAGE_RANK_SEASONS.
- [x] Candidate pass vẫn thông báo chức năng chốt mùa chưa kích hoạt; không có POST finalize/Force Finalize/client bypass.
- [x] CLOSED/VOIDED là trạng thái kết thúc, không trình bày như đang chờ chốt; không hiển thị projection giả.
- [x] Empty, pending, thiếu proof/enrollment và blocker chưa biết có nội dung tiếng Việt.
- [x] Dùng nguyên final position/tier/Elo/counters từ API; 0 khác null/Chưa xác định.
- [x] Phân trang trong preview gọi GET page/size; tải lại reset page 1; response cũ bị ẩn/loại khi dependencies đổi.
- [x] Fingerprint nằm trong details “Thông tin kỹ thuật”, không dùng để quyết định lifecycle/VOID.
- [x] Loading/error/403 và thử lại; dữ liệu cũ không còn hiển thị sau request lỗi.
- [x] Desktop/mobile, light/dark; vùng bảng cuộn ngang có label và focus; summary dùng Enter; axe không có violations trong phạm vi main.
- [x] Backend HTTP checks hiện hữu kiểm missing/invalid/expired JWT, inactive account, MANAGE-only và revoked permission; không auto-grant ADMIN/OWNER.

## Kiểm thử và dữ liệu

- [x] Frontend tests và production build; backend Release/xUnit, EF model, source-only regression Phase 2–11.
- [x] Preview READ ONLY/REPEATABLE READ không đổi Version/Elo/snapshot/audit; page không đổi fingerprint; result commit làm fresh preview đổi evidence.
- [x] Owned fixture registry Phase 11, exact IDs, cleanup theo FK, content hashes/canonical schema trước–sau.
- [x] Benchmark nhiều Sport/bracket, frozen rosters, DRAW/FORFEIT/WALKOVER, concurrent preview và controlled finalize; raw measurements retained.
- [ ] SLO hiệu năng production được phê duyệt: p95/p99, cardinality/traffic, duration, allocation, lock wait, deadlock/timeout budgets. Sample local không thay thế mục này.

Lệnh frontend: `npm test`, `npm run build` tại `frontend/sporthub-user`. Browser: chạy `SPORTHUB_VISUAL_PORT=5184 node tests/rank-seasons.visual.mjs`, sau đó `node tests/rank-seasons.preview.browser.mjs` (Edge headless, mock-only loopback, không real API). Cần Playwright/axe đã cài gitignored từ Phase 10.

Lệnh backend: `scripts/verify-rank-seasons-phase11.ps1 -Verify`. Benchmark riêng, không bỏ các tests chuẩn: `dotnet run --project tests/SportHub.RankSeasons.Phase11.Verify -c Release -- --benchmark-phase12`. Các mode này dùng cùng guarded source schema và cleanup registry `rs_p11_`; không replay migrations. Khi bị ngắt, dùng `-RecoverRegistryFile` của script Phase 11 với đúng fixtures.json, không DELETE theo prefix/toàn bảng.

## Các điều kiện còn thiếu trước rollout riêng

- [ ] Diagnostics/evidence deployment thật; phân loại legacy/unbound/receipt/sequence/proof/baseline; không backfill tự động.
- [ ] Review application DB principal, least privilege và deny DELETE immutable tables; local admin fixture credential không chứng minh điều này.
- [ ] Backup đầy đủ, checksum/retention/access; restore rehearsal trên môi trường được phê duyệt. Không dùng clone Phase 7 lịch sử hoặc tự tạo database mới.
- [ ] Staging rehearsal với dữ liệu/traffic đại diện, writers/barriers và fault/restart thực tế.
- [ ] Phê duyệt riêng FINALIZE_RANK_SEASONS, actor/intent/policy/evidence/version và audit retention/tamper monitoring.
- [ ] Monitoring HTTP latency/outcomes, DB query/lock/deadlock/timeout, snapshot throughput và alerting có người chịu trách nhiệm.
- [ ] Review riêng thay đổi production DI, nếu có đợt mở finalize sau này; không config/header bypass. Scheduler có approval riêng và không finalize/VOID/reset.
- [ ] Diễn tập mất HTTP response sau COMMIT: xác minh CLOSED + durable audit + snapshot count/hash rồi retry cùng intent; không reset bù hoặc sửa immutable history.

Runbook xử lý sự cố: [rank-seasons-finalization-runbook.md](../operations/rank-seasons-finalization-runbook.md). Xem [báo cáo Phase 12](../audits/rank-seasons-phase12-report.md) cho artifact, sample sizes và giới hạn thực tế.
