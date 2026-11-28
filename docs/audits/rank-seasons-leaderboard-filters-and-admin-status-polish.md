# Leaderboard filters & Admin finalize status polish

Ngày kiểm tra: 18/11/2026. Nhánh: `feat/rank-seasons`.

## Phạm vi và trạng thái kế thừa

Tiếp tục trên working tree có sẵn của Phase 14.1. Đã kiểm tra trạng thái Git, diff và các file chưa được theo dõi; giữ nguyên các thay đổi Admin, bản dịch, fixtures, tests và tài liệu kế thừa. Không reset, discard, commit, push hoặc merge.

Thay đổi trong nhiệm vụ này chỉ nằm ở frontend và tài liệu. Không sửa backend API, cấu hình runtime, quyền người dùng, Elo, counters, snapshots hoặc quy trình VOID.

## Trước và sau

| Khu vực | Trước | Sau |
| --- | --- | --- |
| Bộ lọc BXH | Native Sport select nằm riêng phía trên card; SeasonPicker ở trong card | Hai combobox trong một nhóm lọc, Season trái / Sport phải từ 768px; mobile Season trước |
| Kích thước | Hai control có cách bố trí/chiều cao khác nhau | Cùng outline variant, cao 48px, padding ngang 12px, icon 18px, focus ring và border theo theme |
| Tên mùa dài | Trigger có thể tăng chiều cao | Trigger một dòng có ellipsis, accessible name và title giữ đầy đủ; popup vẫn hiển thị tên nhiều dòng |
| Môn thể thao | Chọn bằng native select | Base UI Combobox có tìm kiếm tiếng Việt, không dấu, bàn phím và phục hồi focus |
| Readiness | Thông báo chưa phân biệt rõ kiểm tra/xem trước với thực thi | Nói rõ kiểm tra và xem trước khả dụng; chức năng thực hiện chốt mùa chưa kích hoạt |
| Scheduler | Note dùng lại tiêu đề khóa chốt mùa cho toàn bộ thao tác ngoài lịch | Tiêu đề riêng “Các thao tác ngoài lịch tự động”, phân biệt lịch chuyển trạng thái, chốt mùa riêng và VOID thủ công |

Không chụp lại giao diện trước khi sửa trong lượt này; mô tả “Trước” dựa trên source đã đọc, không tuyên bố có ảnh before mới.

## Implementation và API

- `frontend/sporthub-user/src/components/shared/sport-picker.jsx`: combobox React dùng dependency `@base-ui/react` hiện có. Không thêm thư viện hay jQuery. Danh sách lấy từ prop chứa dữ liệu API, không hardcode môn trong runtime.
- `src/services/sportService.js` gọi `GET /sports`; đã đối chiếu `SportsController.GetAll`, `SportService.GetAllAsync` và `SportRepository.GetAllAsync`. Repository dùng `AsNoTracking().OrderBy(...).ToListAsync()`, không phân trang. Do đó lọc toàn bộ danh sách phía client không bị giới hạn trang đầu. Không đổi API contract.
- Tìm kiếm normalize NFD, bỏ dấu kết hợp, đổi đ/Đ thành d và lowercase tiếng Việt. Có trạng thái tải, lỗi/thử lại, API rỗng và tìm không thấy. Thông báo lỗi tiếng Việt không xuất raw backend text.
- Base UI quản lý input/listbox/option, ArrowDown/Enter/Escape và focus popup. Ref tại trang khôi phục focus vào trigger mới sau khi đổi môn làm remount scope.
- `src/user/pages/leaderboard.jsx`: nhóm lọc grid hai cột `md`, một cột mobile. Giữ `key={sportId}` để xóa Season, trang người chơi và cache phân trang của môn cũ. Không gọi API BXH khi danh sách môn chưa khả dụng.
- Chọn mùa vẫn reset trang người chơi về 1. `useSeasonRead` giữ guard theo dependency và cleanup để phản hồi cũ không ghi đè scope mới. SeasonPicker vẫn tìm phía server và phân trang bên trong popup. Chỉ pager người chơi nằm dưới BXH.
- `src/components/shared/season-picker.jsx`: đồng bộ kích thước trigger, không thay cơ chế search/pagination API.
- `src/services/season-admin-copy.js`: thông báo dùng chung: “Việc kiểm tra dữ liệu và xem trước kết quả đã khả dụng. Chức năng thực hiện chốt mùa chưa được kích hoạt trên hệ thống này.”
- `src/admin/components/season-monitoring.jsx`: Notice nhận tiêu đề; note scheduler nói rõ chỉ chuyển Sắp diễn ra → Đang diễn ra → Đang đối soát khi bật. Không chốt mùa, giảm 50% Elo hay VOID tự động. Quản trị viên có quyền vẫn có thể VOID thủ công sau kiểm tra bằng chứng và ghi audit.

## Kiểm thử đã thực hiện

| Kiểm tra | Kết quả thực tế |
| --- | --- |
| `npm test` | 95/95 PASS |
| `npm run build` | PASS |
| `rank-seasons.filters.browser.mjs` | 22 captures, 3 flows PASS; không có lỗi/overflow/axe violations trong các captures |
| `rank-seasons.browser.mjs` | 48 lượt matrix, 28 flows, 0 failures |
| `rank-seasons.polish.browser.mjs` với FLOWS_ONLY | 6/6 flows PASS |
| `git diff --check` | PASS |

Edge 157.0.4341.60, headless Playwright, fixture loopback `http://localhost:5182`, chặn origin ngoài fixture. Không dùng DB hoặc production API.

Matrix: 1440×900, 768×1024, 390×844, 320×700; light và dark. Full regression gồm Admin list/detail/readiness/scheduler, Leaderboard, Profile. Dedicated test đo bounding boxes hai trigger: cùng 48px; desktop cùng y và chiều rộng; mobile Season ở trên và cùng x. Không còn native select trên Leaderboard. Axe kiểm WCAG 2 A/AA và 2.1 A/AA, bao gồm contrast theo rule engine; đây không thay thế đánh giá WCAG thủ công toàn diện.

Các flows giữ nguyên mục tiêu kiểm tra cũ, chỉ đổi thao tác native Sport select trên Leaderboard sang combobox. Native selects của Admin vẫn giữ nguyên. Bao phủ tìm mùa qua nhiều trang, tên/số mùa, keyboard, loading/error/retry, request tìm kiếm trễ, chuyển mùa/môn, reset page 1, trang người chơi Trước/Sau và không hiển thị BXH cũ.

Test mới bao phủ `BÓNG ĐÁ`, `bong da`, tìm rỗng, ArrowDown/Enter/Escape, focus sau đổi môn/đóng popup, sports loading/error/retry/API rỗng. Unit test kiểm normalize và kết quả khớp ở phần tử thứ 60. Candidate fixture có `candidateGateEligible=true`: điều kiện dữ liệu “Đã đạt” nhưng thực thi “Chưa kích hoạt”; không xuất hiện nút chốt mùa. Nút VOID thủ công vẫn hiện với fixture đủ điều kiện. Dedicated flows chỉ phát GET.

Lỗi tìm thấy và đã sửa: đổi môn remount filter làm mất focus; dùng ref tại trang để focus vào trigger mới. Một assertion copy readiness cũ thất bại sau đổi câu; cập nhật assertion để kiểm tra rõ cả khả năng xem trước và trạng thái chưa kích hoạt, giữ toàn bộ assertions nghiệp vụ khác. Chạy lại 95 tests và browser flows liên quan đã PASS.

## Bằng chứng và ảnh

Artifacts cục bộ, gitignored:

- `.local-database/rank-seasons-filter-polish/results.json`: 22 captures và 3 flows mới, bounding boxes, axe, overflow.
- `.local-database/rank-seasons-phase10/filter-polish/browser-results.json`: 48 matrix và 28 regression flows.
- `.local-database/rank-seasons-phase10-2/filter-polish/flows.json`: 6 flows tìm mùa/phân trang/stale response.
- `.local-database/filter-polish-tests.log`, `filter-polish-build.log`, `filter-polish-browser.log`, `filter-polish-regression.log`, `filter-polish-flows.log`.

Ảnh tiêu biểu:

- [Desktop light filters](../../.local-database/rank-seasons-filter-polish/filters-1440-light.png)
- [Mobile dark Sport search](../../.local-database/rank-seasons-filter-polish/sports-open-320-dark.png)
- [Candidate đạt, runtime chưa kích hoạt, VOID thủ công](../../.local-database/rank-seasons-filter-polish/candidate-ready-runtime-unavailable-manual-void.png)
- [Scheduler và VOID thủ công riêng biệt](../../.local-database/rank-seasons-filter-polish/scheduler-separate-manual-void.png)

Đã mở xem trực tiếp ảnh desktop light, dropdown mobile dark và scheduler mobile. Ảnh còn lại được kiểm bằng runner, bounding boxes và axe. Artifacts không được thêm Git.

## Giới hạn và an toàn

- Không chạy backend build/xUnit/MySQL vì không thay backend hoặc API. Không tuyên bố backend/production PASS trong nhiệm vụ UI này.
- Không truy cập clone Phase 7, sửa DB thật, cấp quyền, reset Elo, replay migration hoặc gửi POST finalize. Fixtures trong bộ nhớ, dọn bằng đóng browser contexts và dừng helper server do lượt này tạo; không dừng server của người dùng ở 5179.
- Không thêm/sửa migration. Source hiện có **21 file migration** theo mẫu timestamp (không tính Designer/Snapshot), khác mốc 17 nêu trong yêu cầu; không xóa hay sửa migration để khớp số lượng. Không kiểm tra bảng lịch sử migration trong DB.
- Scheduler/finalize configuration và backend hoàn toàn không có diff trong lượt này; giữ runtime hiện có, không bật chức năng nào. Immutable CLOSED ranking, season-only counters, Team Elo V1, enrollment/baseline và VOID audit không đổi.
- Không thực hiện kiểm thử screen reader bằng người dùng thực hoặc production smoke. Không có blocker UI còn biết sau các kiểm tra trên.
