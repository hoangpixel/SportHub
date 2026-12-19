# Phase 10.1 — Việt hóa và thiết kế lại điều kiện mùa giải, lịch tự động

Ngày kiểm chứng: **17/11/2026**, múi giờ Asia/Bangkok. Nhánh `feat/rank-seasons`.

**SCHEDULER_ENABLED_BY_DEFAULT = NO.**

**PRODUCTION_FINALIZE_ENABLED = NO.**

Đã triển khai trực tiếp hai trang, giữ nguyên URL và hợp đồng API. Phase 10.1 chỉ sửa frontend, bản đồ nội dung và bộ kiểm thử. Giữ lại các thay đổi Phase 10 có sẵn trong working tree; không commit, push, merge, rebase hoặc reset Git.

## 1. Quan sát giao diện trước khi sửa

Đã mở hai route bằng Microsoft Edge qua Playwright trước khi chỉnh giao diện, lưu **4 ảnh** ở desktop 1440×900 và mobile 390×844. Đã mở ảnh bằng công cụ xem ảnh để kiểm tra trực tiếp.

- Readiness dùng mã `BLOCKED_EMPTY_SEASON_POLICY` làm nội dung chính, chỉ ghi “Môn #3”, không giải thích nguyên nhân bằng ngôn ngữ quản trị.
- Scheduler hiển thị `Batch`, `Instance`, `Tick`, `ACTIVATE`, `Transitioned` và `OVERDUE_REQUIRES_REVIEW` trong một khối chữ. Chưa có phân cấp giữa trạng thái, cấu hình và kết quả xử lý.
- Khoảng trắng và cỡ chữ thiếu điểm nhấn; người đọc phải hiểu thuật ngữ kỹ thuật mới biết điều gì cần xem tiếp. Mobile xuống dòng các mã dài làm việc đọc khó hơn.

Ảnh trước sửa: [Readiness desktop](../../.local-database/rank-seasons-phase10-1/before/readiness-light-1440.png), [scheduler mobile](../../.local-database/rank-seasons-phase10-1/before/scheduler-light-390.png).

## 2. Nội dung tiếng Việt và mã nội bộ

Tập trung bản dịch tại `src/services/season-monitoring-copy.js`: **16 diagnostic codes, 7 readiness codes, 6 phân loại hoạt động, 7 bước xử lý vòng đời, 3 nguồn dữ liệu, 7 scheduler outcomes và 2 actions**. Đã đối chiếu với `SeasonDiagnostics.cs`, `RankSeasonDiagnosticsService`, `RankSeasonAdminReader` và `SeasonLifecycleScheduler`.

| Mã chẩn đoán | Nội dung chính |
| --- | --- |
| CLEAN | Dữ liệu đã được xác minh |
| LEGACY_BASELINE_OBSERVED | Đã ghi nhận dữ liệu xếp hạng từ trước mùa |
| MISSING_ACTIVATION_PROOF | Chưa xác minh quá trình khởi động mùa |
| MISSING_ENROLLMENT | Thiếu dữ liệu xếp hạng đầu mùa |
| MISSING_SEASON_PROVENANCE | Chưa xác định trận đấu thuộc mùa nào |
| MISSING_RESULT_SEQUENCE | Thiếu thứ tự ghi nhận kết quả trận đấu |
| RECEIPT_CHAIN_MISMATCH | Lịch sử thay đổi Elo không khớp |
| COUNTER_BASELINE_MISMATCH | Thống kê trận đấu không khớp dữ liệu đầu mùa |
| WRONG_SPORT_OR_ROSTER | Thông tin môn hoặc danh sách thi đấu không hợp lệ |
| PENDING_MATCH | Có trận đấu chưa hoàn tất |
| EMPTY_SEASON | Mùa giải chưa có hoạt động thi đấu xếp hạng |
| NOT_YET_ACTIVATED | Mùa giải chưa bắt đầu |
| SNAPSHOT_MISMATCH | Dữ liệu kết quả cuối mùa không khớp |
| VOIDED_WITHOUT_RESET | Mùa đã hủy, điểm Elo được giữ nguyên |
| VOID_AUDIT_MISMATCH | Thông tin xác nhận hủy mùa không khớp |
| UNKNOWN_OR_UNVERIFIABLE | Chưa đủ thông tin để xác minh |

Mỗi chẩn đoán có giải thích ngắn và gợi ý nơi cần xem. Không đề xuất sửa SQL. Unknown/missing codes, kể cả tên thuộc tính kế thừa như `toString`, trả về nội dung tiếng Việt chưa xác minh; không chuyển thành CLEAN. `NOT_YET_READY` được diễn đạt là chưa đủ điều kiện dữ liệu, không suy diễn thành trạng thái vòng đời.

Scheduler chỉ dịch 7 outcomes thực tế: `Transitioned`, `AlreadyActive`, `AlreadyClosing`, `OVERDUE_REQUIRES_REVIEW`, `BLOCKED_PRECONDITION`, `BLOCKED_NOT_FOUND`, `BLOCKED_ERROR`. Việc dừng lượt kiểm tra lấy từ `lastTick.cancelled`, không thêm outcome giả. `CLOSING` luôn là **Đang đối soát**.

Mã enum, DTO, permission `MANAGE_RANK_SEASONS`, URL, tham số phân trang và API methods giữ nguyên. Raw code, raw diagnostic detail và mã máy chủ chỉ nằm trong **Thông tin kỹ thuật**, mặc định thu gọn. Tên Elo được giữ vì là tên loại điểm; thông báo reset Elo 50% được giữ theo yêu cầu nghiệp vụ.

## 3. Bố cục mới

### Kiểm tra điều kiện mùa giải

Route: `/admin/rank-seasons/readiness`.

Header có liên kết “Quản lý mùa giải”, tiêu đề và mô tả mục đích. “Kiểm tra lại” thực hiện GET mới, có trạng thái đang kiểm tra.

Ba thẻ tổng quan phân biệt rõ phạm vi: tổng số môn trong toàn bộ kết quả; số môn cần xử lý/xác minh **trên trang hiện tại**; số môn có dữ liệu nhất quán **trên trang hiện tại**. Không tính các giá trị này thành số mùa hay tổng số vấn đề toàn hệ thống.

Các card theo môn hiển thị tên từ public sports API, số mùa/trận do DTO cung cấp, trạng thái kiểm tra bằng tiếng Việt, số ghi nhận và nguồn dữ liệu. “Xem chi tiết kiểm tra môn” mở danh sách nguyên nhân và liên kết đến danh sách quản lý mùa. Nếu chưa tải được tên môn, dùng mã số môn và cung cấp nút tải lại tên.

Chỉ kết luận chưa có dữ liệu toàn bộ khi response không có dữ liệu, hoặc toàn bộ môn trong kết quả đã được tải và đều chưa có mùa. Một trang phân trang không có mùa không được dùng để kết luận cả hệ thống rỗng. Trạng thái rỗng ghi “Chưa có dữ liệu mùa giải để kiểm tra.” và không khẳng định kiểm tra thành công.

Panel dùng trong chi tiết mùa cũng được Việt hóa: xác nhận khởi động, dữ liệu đầu mùa, hoạt động, điều kiện dữ liệu, các trận chưa hoàn tất, các ghi nhận theo người chơi/trận. Callback `onData` và `onForbidden` được giữ, bao gồm điều kiện VOID do server xác định; không thay bằng phép suy luận ở frontend.

Luôn ghi rõ chốt mùa trên hệ thống chính thức vẫn khóa, kể cả dữ liệu nhất quán. Không có nút chốt, reset, repair hay mutation mới.

### Theo dõi lịch tự động

Route: `/admin/rank-seasons/scheduler`.

Header giải thích chức năng. Hero lấy trực tiếp `enabled`; thiếu giá trị có trạng thái chưa xác định. Bốn thẻ hiển thị chu kỳ, số mùa tối đa, phạm vi máy chủ đang phản hồi và lần kiểm tra gần nhất. Mã máy chủ dài được đặt trong phần kỹ thuật thu gọn.

Sơ đồ ba bước có thứ tự **Sắp diễn ra → Đang diễn ra → Đang đối soát**, chuyển thành một cột trên mobile. Nội dung nói rõ đây là sơ đồ giải thích quy trình, không phải dữ liệu trạng thái các mùa. Có ghi chú không tự chốt mùa, reset Elo 50% hoặc hủy mùa rỗng.

Hoạt động chỉ hiển thị `lastTick.items`, action, thời gian của lượt kiểm tra, mã mùa/môn và kết quả đã dịch. Liên kết mùa mở route chi tiết hiện có. Không tạo lịch sử lâu dài, không suy diễn trạng thái trước/sau hoặc thời gian riêng từng item khi DTO không có. Lỗi điều kiện giải thích giới hạn lý do chi tiết, dẫn đến trang kiểm tra điều kiện. Không có tick thì hiển thị thông báo chưa có lịch sử trên máy chủ này.

“Lưu ý khi sử dụng” giải thích cấu hình qua quy trình vận hành máy chủ, việc hủy mùa rỗng là quyết định thủ công và lịch không giảm Elo. Không có toggle hoặc nút chạy lịch.

Navigation trên danh sách mùa dùng **Kiểm tra điều kiện**, **Lịch tự động**. Nút mở kiểm tra trong chi tiết mùa dùng **Kiểm tra điều kiện hủy mùa**. URL không đổi.

## 4. Thành phần được tái sử dụng

Giữ AdminShell, sidebar, theme và tokens SportHub. Dùng Card/CardContent, Badge, Button, ReadState, SeasonPager, useSeasonRead và localDate hiện có; icon từ lucide-react đã có trong dự án. Không thêm dependency hoặc thay design system/CSS toàn cục trong Phase 10.1.

Tách phần hiển thị sang `admin/components/season-monitoring.jsx`, giữ các named exports cũ từ `rank-seasons.jsx` để routing/lazy loading và bộ kiểm thử tiếp tục hoạt động.

## 5. Kiểm thử và bằng chứng trình duyệt

Microsoft Edge **157.0.4341.60**, Playwright **1.65.1**, axe-core/playwright **4.14.0**, locale vi-VN, timezone Asia/Bangkok. Điều khiển browser thật, context headless riêng; chặn request ra ngoài origin fixture. Chỉ dùng dữ liệu và JWT giả của fixture, không gọi API thật hoặc DB.

| Kiểm tra | Kết quả |
| --- | --- |
| `npm.cmd test` | **72/72 PASS**, không skip |
| `npm.cmd run build` | **PASS**, không cảnh báo chunk >500 kB |
| Ma trận 2 route × 4 viewport × 2 theme | **16/16 PASS** |
| Luồng mới dành cho hai trang | **13/13 PASS** |
| Hồi quy browser Phase 10 | **28/28 PASS** |
| `git diff --check` | **PASS** |

Viewport: **1440×900, 768×1024, 390×844, 320×700**, light/dark. Tất cả 16 cấu hình không tràn ngang trang, không page error, không có vi phạm axe theo các tags WCAG 2 A/AA và 2.1 A/AA. Đây là kiểm tra tự động kết hợp review ảnh, không phải chứng nhận đầy đủ WCAG.

13 luồng mới kiểm chứng loading/error/retry; refresh GET; phân trang trang 1/2; tên môn; nội dung chặn; raw English ẩn đến khi mở phần kỹ thuật; không có Sport/Season; lỗi tải tên môn; dữ liệu nhất quán vẫn khóa chốt; lịch bật/tắt; không có tick; 7 outcomes và unknown; lượt bị dừng; ID máy chủ dài; Tab/Shift+Tab/Enter/Escape; drawer giữ focus và trả về nút mở; anonymous/expired/user/Admin thiếu grant trên **cả hai route**. Request log khẳng định các trang monitoring chỉ phát sinh GET, không có nút mutation/toggle.

28 luồng cũ kiểm tra lại các thao tác mùa hiện có, xác nhận/dialog, refresh sau xung đột, các lỗi API, strict permission, drawer, profile và route loading. Không giảm các kiểm tra an toàn khi cập nhật nhãn.

Build cuối có chunk rank-seasons **41.16 kB / gzip 11.58 kB**. Không thay policy tải theo nhu cầu hoặc thêm polling tự động.

### Ảnh đã review trực tiếp

Đã mở ảnh đại diện trước/sau ở desktop, tablet, mobile; cả theme sáng/tối; panel mở rộng và lịch bật nhưng chưa có tick. Nội dung có cấp bậc rõ, badge dài xuống dòng, card xếp cột trên mobile, JSON dài nằm trong vùng cho phép ngắt dòng. Việc xem ảnh phát hiện khoảng trắng giữa số liệu và nhãn sau định dạng source; đã sửa và chụp lại ma trận cuối.

- [Readiness desktop sáng](../../.local-database/rank-seasons-phase10-1/after/readiness-light-1440.png)
- [Readiness mobile nhỏ tối](../../.local-database/rank-seasons-phase10-1/after/readiness-dark-320.png)
- [Readiness mở ghi nhận/kỹ thuật bằng bàn phím](../../.local-database/rank-seasons-phase10-1/after/readiness-loading-error-retry-page-refresh-expanded.png)
- [Scheduler desktop tối](../../.local-database/rank-seasons-phase10-1/after/scheduler-dark-1440.png)
- [Scheduler tablet sáng](../../.local-database/rank-seasons-phase10-1/after/scheduler-light-768.png)
- [Scheduler mobile sáng](../../.local-database/rank-seasons-phase10-1/after/scheduler-light-390.png)
- [Scheduler bật, chưa có tick, mobile nhỏ tối](../../.local-database/rank-seasons-phase10-1/after/scheduler-enabled-no-tick-outcomes-error-no-tick.png)

Thư mục bằng chứng: `.local-database/rank-seasons-phase10-1/`. Có **4 ảnh trước**, **37 ảnh sau** gồm 16 ảnh ma trận và 21 ảnh trạng thái/luồng. Kết quả cuối tại [after/results.json](../../.local-database/rank-seasons-phase10-1/after/results.json); log frontend test/build/visual trong cùng thư mục gốc. Hồi quy cũ tại [.local-database/rank-seasons-phase10/phase10-1-regression/browser-results.json](../../.local-database/rank-seasons-phase10/phase10-1-regression/browser-results.json). Các bằng chứng local không đưa vào Git.

## 6. Accessibility

Tiêu đề theo cấp h1/h2/h3; card số liệu dùng dl/dt/dd đúng cấu trúc; quy trình dùng ol; thời gian và kết quả có nhãn. Loading dùng role status, lỗi dùng alert và nút thử lại. Refresh bị disabled khi đang tải; vùng dữ liệu có aria-busy.

Disclosure dùng details/summary native, có focus ring và Enter để mở. Icon trang trí aria-hidden. Trạng thái dùng chữ, không chỉ dựa vào màu. Badge cho phép xuống dòng; phần kỹ thuật ngắt chuỗi dài; không tạo bảng bắt buộc cuộn ngang. Đã sửa lỗi cấu trúc dl được axe phát hiện trong vòng QA đầu, chạy lại toàn bộ ma trận cuối thành công.

Không chạy screen reader bằng giọng nói trong phiên này. Test keyboard và axe không thay thế được việc thử trực tiếp với NVDA/JAWS.

## 7. Backend, migrations và giới hạn dữ liệu

**Không có backend changes trong Phase 10.1**, nên không chạy lại backend/MySQL regression. Các thay đổi backend đã có từ Phase 10 vẫn được giữ nguyên. Không kết nối DB, không replay migration, không sửa model/secrets/appsettings, không cấp quyền thật, không truy cập clone Phase 7, không thay Team Elo V1/enrollment/baseline/lifecycle.

Giữ nguyên toàn bộ migration files. Rà source hiện có thấy **20 migration attributes**; báo cáo Phase 10 ghi **16 bản ghi migration đã áp dụng trong DB**. Phase này không truy vấn lại history hoặc tự thêm/xóa migration để làm khớp hai số đó; việc đối chiếu migration với môi trường triển khai nằm ngoài thay đổi giao diện.

DTO hiện tại đủ cho việc trình bày. Giới hạn còn lại:

- Tổng quan readiness theo Sport, không cung cấp tên/chi tiết mọi Season. Không tạo số tổng hợp mùa hoặc suy ra mọi blocker của các mùa từ findings cấp môn.
- Findings cấp môn/mùa được server giới hạn tối đa 100; UI ghi số hiển thị/tổng khi có cắt bớt. Chi tiết rank/match tiếp tục dùng phân trang hiện có.
- Scheduler chỉ trả lượt kiểm tra gần nhất của máy chủ phản hồi, không phải lịch sử bền vững hoặc tình trạng toàn bộ cụm máy chủ. Thời gian hiển thị cho item là thời gian của lượt kiểm tra.
- `BLOCKED_PRECONDITION` không có lý do chi tiết trong DTO; giao diện nói rõ giới hạn này và dẫn đến kiểm tra dữ liệu, không dựng thêm lý do.
- Browser QA dùng fixture kiểm soát được; không xác nhận trạng thái hay cấu hình của production. Runtime production finalize tiếp tục khóa.
- Fixture chặn tài nguyên ngoài origin loopback. Vite ghi nhận cảnh báo tải preload assets trong môi trường này; các kiểm tra không khẳng định console hoàn toàn không có cảnh báo. Không có page error trong ma trận và các luồng đã ghi nhận.

## 8. Files thay đổi trong Phase 10.1

Các đường dẫn frontend dưới `frontend/sporthub-user/`:

| File | Nội dung |
| --- | --- |
| `src/admin/components/season-monitoring.jsx` (mới) | Hai trang, panel chi tiết, card, disclosure, hero/quy trình và trạng thái dữ liệu |
| `src/services/season-monitoring-copy.js` (mới) | Mapping tập trung, fallback an toàn bằng tiếng Việt |
| `src/admin/pages/rank-seasons.jsx` | Tích hợp/re-export và đổi nhãn navigation |
| `tests/rank-seasons.test.mjs` | Cập nhật nhãn, thêm 5 nhóm kiểm thử mapping/scope/unknown/empty/outcomes |
| `tests/rank-season-interactions.test.mjs` | Nhãn mới khi mở kiểm tra điều kiện hủy mùa; giữ kiểm tra callback/VOID |
| `tests/rank-seasons.browser-flows.mjs` | Cập nhật nhãn browser flows hiện có |
| `tests/rank-seasons.visual.mjs` | Fixture bổ sung trường đúng DTO, hỗ trợ port loopback riêng để tránh đụng server đang chạy |
| `tests/rank-seasons.monitoring.browser.mjs` (mới) | Before/after matrix, ảnh và axe |
| `tests/rank-seasons.monitoring-flows.mjs` (mới) | 13 luồng tương tác/read-only/permission/keyboard |
| `docs/audits/rank-seasons-phase10-1-ui-redesign-report.md` | Báo cáo này, nằm ở root repository |

Lệnh tái lập: chạy fixture từ thư mục frontend với `SPORTHUB_VISUAL_PORT=5181`; chạy `node tests/rank-seasons.monitoring.browser.mjs` với `SPORTHUB_MONITORING_ORIGIN=http://localhost:5181`. `--before` chỉ dùng khi muốn chụp giao diện trước thay đổi; `SPORTHUB_MONITORING_FLOWS_ONLY=1` chỉ chạy các luồng. QA tools dùng lại từ `.local-database/rank-seasons-phase10/tools`, không thêm vào dependencies ứng dụng.
