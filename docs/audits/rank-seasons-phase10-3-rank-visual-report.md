# Phase 10.3 — Màu bậc xếp hạng và hiển thị Elo

Kiểm chứng **17/11/2026, Asia/Bangkok**, nhánh `feat/rank-seasons`. Baseline HEAD `e9b0dd1`, working tree sạch khi bắt đầu. Không commit/push/merge/reset Git.

**SCHEDULER_ENABLED_BY_DEFAULT = NO.**  
**PRODUCTION_FINALIZE_ENABLED = NO.**  
**DATABASE_ACCESSED = NO.**

## 1. Source và phạm vi

Đã đọc Leaderboard, shared Season UI, Profile Season History, theme tokens, Badge/Button và Admin Season table. Backend `Enums/RankTier.cs` có đủ 10 bậc; `Domain/Ranking/RankTierCalculator.cs` là nơi xác định bậc theo điểm. Không thay enum, thứ tự bậc, calculator/ngưỡng, Season lifecycle, API hoặc database.

Leaderboard và Profile history cùng dùng `Standings`, nên tích hợp tại component này để tránh hai bộ giao diện khác nhau. Profile chính không có một component RankTier riêng cần thay thế. Các caller dùng `rankTierLabel` vẫn hoạt động qua re-export từ mapping chung mới.

Đã chụp 6 ảnh trước sửa ở desktop/mobile cho Leaderboard, Profile và Admin. Trước sửa, bậc là chữ thuần; Elo chưa có nhấn màu theo bậc; cột phiên bản chưa giải thích rõ là phiên bản dữ liệu mùa giải.

## 2. RankTierBadge dùng chung

Component mới `components/shared/rank-tier.jsx`, stylesheet riêng `rank-tier.css`, mapping presentation tập trung `services/rank-appearance.js`. Tái sử dụng shared Badge, font/tokens, Lucide và tiện ích `cn` hiện có. Không thêm dependency, ảnh hoặc artwork Riot.

| Machine tier | Nhãn | Icon Lucide | Màu tham khảo | Chữ light | Chữ dark |
| --- | --- | --- | --- | --- | --- |
| IRON | Sắt | Shield | `#737B84` | `#49525C` | `#B7C1CD` |
| BRONZE | Đồng | Swords | `#AD754C` | `#77451F` | `#E5AD7E` |
| SILVER | Bạc | ShieldCheck | `#94A7BA` | `#455E75` | `#C5D7E7` |
| GOLD | Vàng | Medal | `#D4A32E` | `#795A08` | `#F4CD68` |
| PLATINUM | Bạch kim | Gem | `#3EA9A5` | `#12615E` | `#7CDBD0` |
| EMERALD | Lục bảo | Sparkles | `#159B6A` | `#07633F` | `#66D5A0` |
| DIAMOND | Kim cương | Diamond | `#58B7E6` | `#155E85` | `#91D7F8` |
| MASTER | Cao thủ | Flame | `#9664DB` | `#63349B` | `#CCA6FF` |
| GRANDMASTER | Đại cao thủ | Crown | `#BD354E` | `#942339` | `#FF9BAC` |
| CHALLENGER | Thách đấu | Trophy | `#BEEFFF` | `#16566C` | `#D4F5FF` |

Mỗi bậc có nền/viền cùng tông và cặp foreground/background riêng cho light/dark. Màu chữ được làm đậm trên light và sáng hơn trên dark để giữ contrast; không dùng màu trắng xanh tham khảo làm chữ trên nền trắng.

Badge gọn khoảng 22px, nhãn tiếng Việt luôn hiện, icon trang trí `aria-hidden` và không nhận focus. Không dùng màu làm tín hiệu duy nhất. Unknown/null/tên thuộc tính kế thừa như `__proto__` hiển thị **Chưa xác định**, icon trung tính; không tự gán sang Sắt hoặc bậc khác.

MASTER/GRANDMASTER/CHALLENGER có đường sáng trong nhẹ và glow rất nhẹ khi hover. Transition 200ms; không có animation/keyframes vô hạn. `prefers-reduced-motion: reduce` tắt transition; có CSS fallback cho forced colors, chưa chứng nhận mọi cấu hình high-contrast của hệ điều hành.

## 3. Elo và Profile

`EloValue` hiển thị đúng giá trị API, font bold, `tabular-nums`, màu chữ theo tier đã được API cung cấp, hover text-shadow nhẹ 200ms. Không nội suy, đếm số bằng animation, thêm +16/-16, tính delta hoặc suy tier từ điểm. Giá trị 0 và số âm được giữ; thiếu/non-finite hiển thị **Chưa xác định**.

Chữ “Điểm Elo” dành cho screen reader, số điểm vẫn hiển thị bình thường. Label bậc nằm trong cột có header “Bậc”; icon không lặp thêm nội dung đọc và badge không tạo Tab stop thừa.

Standings dùng chung cập nhật cả current Leaderboard và immutable history. Vị trí/bộ đếm/điểm vẫn đọc nguyên từ DTO, giữ thứ tự items của server. Không tính lại season-only counters hoặc FinalPosition.

Trong Profile, Elo cuối mùa dùng tier của bản ghi cuối mùa. **Elo khởi đầu mùa kế tiếp dùng màu trung tính** vì DTO không cung cấp tier tương ứng; không suy tier của điểm kế tiếp từ ngưỡng hoặc từ tier cuối mùa.

## 4. Admin Version UX

Cột danh sách mùa đổi **Phiên bản → Lần cập nhật**, giữ `v1/v2/v3` và dữ liệu `version` nguyên trạng. Tooltip và help text liên kết qua `aria-describedby`:

> Số phiên bản dữ liệu của mùa giải, dùng để tránh xung đột khi có nhiều quản trị viên cập nhật cùng lúc.

Không đổi `expectedVersion`, payload, optimistic concurrency hoặc xử lý 409. Các luồng conflict/refresh có sẵn đã được chạy lại bằng browser, không reset Version để phục vụ hiển thị.

## 5. Tests và build

| Kiểm tra | Kết quả |
| --- | --- |
| Frontend `npm.cmd test` | **83/83 PASS**, không skip |
| Frontend production build | **PASS**, không cảnh báo chunk >500 kB |
| Edge visual matrix | **24/24 PASS** |
| Reduced motion/keyboard/theme switch | **2/2 PASS** |
| Browser regression Phase 10 | **28/28 PASS** |
| Browser regression Phase 10.2 | **6/6 PASS** |
| `git diff --check` | **PASS** |

Thêm 6 nhóm test: đủ 10 badge/icon/nhãn; contrast palette trên nền badge/table/hover; unknown/null fallback; điểm nguyên vẹn/0/âm/missing và không suy tier; Profile final/next Elo; Admin version tooltip và giá trị v3. Giữ toàn bộ test cũ, không xóa assertion nghiệp vụ để làm pass.

Browser regression kiểm tra lại select/search/pagination/stale response, immutable hạng #61, Profile lifecycle states, Admin create/activate/close/VOID, 409 refresh, strict permission, timeout, drawer và focus. Những POST trong regression chỉ gọi mock fixture loopback, không gọi backend thật.

Không chạy backend/MySQL suite trong Phase 10.3 vì **không sửa backend/read contract/model/migration**. Đã kiểm tra diff backend rỗng; không truy vấn DB hoặc clone để tạo màu/rank.

## 6. Visual QA, contrast và accessibility

Microsoft Edge **157.0.4341.60**, Playwright **1.65.1**, axe-core/playwright **4.14.0**, vi-VN, Asia/Bangkok. Điều khiển browser thật trong context headless riêng, không thao tác session Brave của người dùng. Chặn request ngoài loopback fixture `localhost:5182`.

Matrix gồm **3 route × 4 viewport × 2 theme**:

- `/leaderboard`, `/profile`, `/admin/rank-seasons`.
- 1440×900, 768×1024, 390×844, 320×700.
- Light và dark.

Fixture DTO riêng cho QA có đủ 10 tier và một unknown trên Leaderboard; Profile có current và các CLOSED history entries đủ 10 tier. Các điểm mẫu phù hợp ngưỡng backend hiện có; không đưa fixture hoặc logic sinh điểm vào runtime app. Dữ liệu chỉ được intercept trong browser, không sửa database thật.

Mọi cấu hình không có body overflow ngang/page error/axe violation với WCAG 2 A/AA và 2.1 A/AA tags. Browser đọc màu foreground và nền composite thực tế của badge/Elo; **contrast nhỏ nhất khoảng 5,97:1**, vượt 4,5:1 cho chữ nhỏ. Unit tests còn kiểm tra cả nền table và nền hover. Hàng Standings cao tối đa **47px**, không có hàng tăng bất thường do badge.

Đã xem trực tiếp ảnh palette desktop sáng/tối, bảng sau khi cuộn ngang trên mobile 320, Profile mobile và giao diện trước sửa. Hai luồng reduced motion kiểm tra transition 0s, animation none, cuộn bảng bằng ArrowRight, không có Tab stop trên badge/icon và đổi theme bằng nút thật mà điểm Elo không thay đổi. Có kiểm tra label/header/tooltip bằng SSR/browser; chưa chạy NVDA/JAWS bằng giọng nói trên máy thật.

Ảnh và kết quả tại `.local-database/rank-seasons-phase10-3/`: **6 ảnh trước, 42 ảnh sau**, gồm ảnh toàn trang, crop bảng và reduced motion. Crop mobile chủ động cuộn tới cột Elo/Bậc; các cột ngoài vùng nhìn thấy vẫn truy cập bằng cuộn ngang.

- [Palette sáng đủ 10 bậc và unknown](../../.local-database/rank-seasons-phase10-3/after/palette-leaderboard-light-1440.png)
- [Palette tối](../../.local-database/rank-seasons-phase10-3/after/palette-leaderboard-dark-1440.png)
- [Elo/Bậc trên mobile 320 dark](../../.local-database/rank-seasons-phase10-3/after/palette-leaderboard-dark-320.png)
- [Profile mobile](../../.local-database/rank-seasons-phase10-3/after/profile-light-390.png)
- [Admin và Lần cập nhật](../../.local-database/rank-seasons-phase10-3/after/admin-light-1440.png)
- [Metrics/axe/matrix/reduced motion](../../.local-database/rank-seasons-phase10-3/after/results.json)

Hồi quy cũ: [.local-database/rank-seasons-phase10/phase10-3-regression/browser-results.json](../../.local-database/rank-seasons-phase10/phase10-3-regression/browser-results.json); [Phase 10.2 flows](../../.local-database/rank-seasons-phase10-2/phase10-3-regression/flows.json). Logs frontend tests/build/browser lưu trong thư mục Phase 10.3. Cảnh báo preload tài nguyên ngoài origin có thể xuất hiện do fixture chặn mạng; bài test error boundary chủ động gây lỗi import. Không tuyên bố console hoàn toàn không có cảnh báo/lỗi mô phỏng.

## 7. Files thay đổi

| File | Nội dung |
| --- | --- |
| `src/services/rank-appearance.js` (mới) | Nhãn, icon key, token light/dark và fallback; không có threshold |
| `src/components/shared/rank-tier.jsx` (mới) | RankTierBadge và EloValue |
| `src/components/shared/rank-tier.css` (mới) | CSS có scope, hover 200ms, elite glow và reduced motion |
| `src/components/shared/season-ui.jsx` | Tích hợp shared badge/Elo vào Standings, giữ re-export label |
| `src/user/components/profile-season-history.jsx` | Tái sử dụng EloValue cho điểm đầu mùa kế tiếp |
| `src/admin/pages/rank-seasons.jsx` | Nhãn/help Lần cập nhật; giữ version/payload |
| `tests/rank-seasons.test.mjs` | 6 nhóm test mới; 83 tests tổng cộng |
| `tests/rank-seasons.rank-fixtures.mjs` (mới) | DTO fixture chỉ dành cho browser |
| `tests/rank-seasons.rank-visual.browser.mjs` (mới) | Matrix, computed contrast, row height, screenshot và reduced motion |

Các đường dẫn trên thuộc `frontend/sporthub-user/`. Báo cáo mới: `docs/audits/rank-seasons-phase10-3-rank-visual-report.md`. Không sửa package/lockfile, App routes, backend, schema hoặc global theme stylesheet.

## 8. Tái lập và giới hạn

Từ frontend, chạy visual fixture hiện có với `SPORTHUB_VISUAL_PORT=5182`, rồi `node tests/rank-seasons.rank-visual.browser.mjs`. `--before` chỉ dành cho chụp baseline trước sửa. QA tools tái sử dụng `.local-database/rank-seasons-phase10/tools`; không cài dependency ứng dụng mới.

QA là Edge desktop với các viewport mobile mô phỏng; chưa kiểm tra thiết bị iOS/Android vật lý. Axe và computed contrast kết hợp review ảnh không thay thế chứng nhận WCAG đầy đủ. Palette lấy cảm hứng màu sắc được yêu cầu, không dùng crest/icon/artwork Riot. Không hiển thị biến động Elo vì endpoint hiện tại không cung cấp before/after phù hợp.

Không đổi Team Elo V1, rank calculator, enrollment/baseline, immutable snapshots, VOID audit hoặc concurrency. Không bật scheduler/finalize, không cấp quyền thật, không thêm/replay migration và không truy cập clone Phase 7.
