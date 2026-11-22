# Phase 10.2 — Admin Season UI và Leaderboard UX

Kiểm chứng **17/11/2026, Asia/Bangkok**, trên nhánh `feat/rank-seasons`.

**SCHEDULER_ENABLED_BY_DEFAULT = NO.**  
**PRODUCTION_FINALIZE_ENABLED = NO.**  
**CLONE_ACCESSED = NO.**

Đã chỉnh sửa trực tiếp Admin `/admin/rank-seasons` và `/leaderboard`. Giữ các thay đổi Phase 10/10.1 có sẵn trong working tree; lưu bản trước sửa của các file liên quan tại `.local-database/rank-seasons-phase10-2/baseline/`. Không commit/push/merge/rebase/reset, không thay package/lockfile, appsettings, secrets hoặc migrations.

## 0. Khôi phục sau khi phiên làm việc bị ngắt

Phiên tiếp tục ngày 17/11/2026 đã đọc lại yêu cầu, kiểm tra `git status --short`, `git diff --stat`, diff hiện tại và danh sách file chưa theo dõi. Đối chiếu với code, test và bằng chứng giữ lại cho thấy **implementation Phase 10.2 đã hoàn thành trước khi ngắt**: Admin table/links, server-side search, API client, Combobox, paging, chống stale responses, bản dịch và các bộ kiểm thử đều đã có. Những thay đổi khác của Phase 10/10.1 vẫn được giữ nguyên, gồm lazy routes, focus/dialog, monitoring UI và tối ưu own-history reads.

Trước khi ngắt đã thực sự chạy: 77 frontend tests; production build; backend Release/xUnit; MySQL 20 nhóm/119 assertions cùng hồi quy Phase 2–7; 24 cấu hình browser và 34 luồng tương tác. Các log/ảnh cũ không bị thay thế. Phần chưa kết thúc là bước xác nhận/bàn giao cuối sau khi khôi phục phiên.

Trong phiên tiếp tục, không viết lại hoặc tạo implementation trùng lặp, không xóa test. Đã lưu diff, status và SHA-256 các file kế thừa tại `.local-database/rank-seasons-phase10-2/resume-20261117/`. Chỉ bổ sung `SPORTHUB_POLISH_RUN` cho browser runner để ghi bằng chứng vào thư mục mới, có validation tên thư mục, và hoàn thiện phần bàn giao trong báo cáo này. Core backend/frontend nghiệp vụ được giữ nguyên.

Kết quả xác nhận lại và bằng chứng của phiên tiếp tục được ghi ở mục 11 bên dưới; các bảng ở mục 7–8 giữ thông tin lần kiểm chứng trước khi ngắt để phân biệt hai lượt chạy.

## 1. Giao diện trước sửa và nguyên nhân hai bộ phân trang

Đã mở Edge/Playwright thật trước khi sửa, chụp **4 ảnh** ở 1440×900 và 390×844. Đã xem trực tiếp ảnh trước/sau.

- Hai link công cụ Admin là chữ gạch chân; link chi tiết chưa có thiết kế chung với Button.
- Header `Enrollments` còn tiếng Anh. Tên mùa dài có dấu gạch dưới làm một hàng cao nhiều dòng.
- Leaderboard dùng native select cho mùa; nội dung chỉ là một trang 20 options.
- Bộ phân trang phía trên điều khiển **danh sách mùa**, không phải người chơi. `onPage` gọi `setSeasonPage`, hook gửi `api.seasons(sportId,{page:seasonPage,size:20})`, response thay `seasons.data.items` và render lại options. `seasonId` và player `page` không thay đổi, nên bảng đang xem giữ nguyên. Nếu mùa đã chọn không nằm trên trang options mới, code cũ thêm lại một option cho lựa chọn đó.
- Vì bộ điều khiển này nằm ngoài select, giữa select và bảng, việc bấm Trước/Sau không tạo thay đổi dễ thấy. API/paging vẫn hoạt động; vấn đề chính là đặt điều khiển sai phạm vi và không có tìm kiếm toàn bộ mùa.

Ảnh trước: [Admin desktop](../../.local-database/rank-seasons-phase10-2/before/admin-light-1440.png), [Leaderboard mobile](../../.local-database/rank-seasons-phase10-2/before/leaderboard-light-390.png).

## 2. Admin Season

### Navigation và thao tác

Hai công cụ vẫn là React Router Link, giữ URL `/admin/rank-seasons/readiness` và `/admin/rank-seasons/scheduler`. Dùng `buttonVariants` outline, icon, padding, border-radius, hover và focus-visible theo Button SportHub. Kết hợp `cn` để loại class màu viền xung đột; browser kiểm tra viền thực tế **1px, không trong suốt**, không chỉ kiểm tra tên class. Các link wrap trên mobile.

Header cuối bảng đổi thành **Thao tác**. Mỗi hàng dùng link outline nhỏ với icon mắt, chữ **Xem chi tiết**, accessible name chứa số và tên mùa, ví dụ “Xem chi tiết mùa 5: SportHub · Mùa 5”. Đây là điều hướng GET, không phải mutation.

### Người chơi đầu mùa

Header **Người chơi đầu mùa** thay `Enrollments`. Có title/help text và mô tả liên kết qua `aria-describedby`:

> Số người chơi đã được ghi nhận dữ liệu xếp hạng khi bắt đầu mùa giải.

Giữ nguyên `enrollmentCount`: `0` hiển thị **0**; null/undefined hiển thị **Chưa xác định**. Không thay null bằng số không hoặc số fixture trong runtime.

### Tên mùa và bảng

Bảng có độ rộng cột rõ ràng, tối thiểu 1100px và cuộn ngang trong region có tên/focus. Tên mùa mặc định tối đa **2 dòng**, ngắt được chuỗi gạch dưới; title giữ tên đầy đủ. Khi focus tên, bỏ giới hạn dòng để người dùng bàn phím đọc hết; link chi tiết cũng có toàn bộ tên trong accessible name. Không cắt dữ liệu nguồn.

Mobile giữ cuộn ngang bên trong bảng và có lời nhắc. Không để bảng mở rộng body. Bộ lọc tìm tên hiện có ở Admin vẫn ghi rõ **Tìm trong trang hiện tại**; không tuyên bố là tìm toàn bộ database.

## 3. Searchable Season Picker

Kiểm tra source/package cho thấy chưa có Select2/jQuery/React Select được dùng cho bộ chọn này. Dự án đã có `@base-ui/react`; bản cài thực tế **1.8.0**, có Combobox. Tái sử dụng thư viện này cùng Button/tokens hiện có, không thêm dependency và không thao tác DOM bằng jQuery.

Component mới `components/shared/season-picker.jsx` dùng Base UI Root, Trigger, Input, Portal, Positioner, Popup, List, Item và ItemIndicator. Label **Chọn mùa giải**, input tìm tên/số mùa, kết quả có tên, số mùa và trạng thái tiếng Việt. Trigger giữ lựa chọn hiện tại rõ ràng, có title đầy đủ khi tên dài.

- Tải options khi mở dropdown, **20 mùa/trang**; debounce tìm kiếm **250ms**.
- Tìm kiếm và phân trang được gửi đến server, không lọc riêng trang options đã tải và không tải vô hạn toàn bộ mùa.
- Trước/Sau của options nằm **trong dropdown**, ghi số **mùa**. Chỉ giữ một trang options trong bộ nhớ; lựa chọn là object độc lập nên không mất khi chuyển trang/tìm kiếm.
- Có loading, không tìm thấy, lỗi và Thử lại. Trong thời gian debounce/request mới, không cho chọn kết quả của từ khóa cũ.
- Có **Xóa tìm kiếm mùa** và **Về mùa hiện tại**. Xóa từ khóa không đổi bảng; về mùa hiện tại đặt lại selection và player page.
- ArrowUp/ArrowDown/Enter chọn kết quả; Escape đóng popup và trả focus về trigger. Có tên cho input/listbox và thông báo loading/error.
- Popup dùng fixed positioning, dịch vào vùng nhìn thấy, giới hạn chiều cao theo viewport, vùng kết quả cuộn riêng. Đã sửa trường hợp mobile gần mép màn hình làm vùng kết quả bị ép về chiều cao 0 trong vòng QA đầu.

Bộ chọn môn thể thao vẫn dùng native select hiện có; yêu cầu searchable áp dụng cho bộ chọn **mùa**.

## 4. Hợp đồng GET tìm kiếm phía server

Source thực tế ban đầu chỉ có `page`/`size`; chưa có server search. Đã mở rộng read-only endpoint:

```http
GET /api/season-rankings/sports/{sportId}/seasons?page=1&size=20&search=...
```

Giữ DTO `{total,page,size,items}` và public policy hiện có. Không thay các endpoint/method cũ hoặc thêm mutation.

| Quy tắc | Hành vi |
| --- | --- |
| Không truyền search, chuỗi rỗng hoặc toàn khoảng trắng | Giữ kết quả không lọc như trước |
| Từ khóa văn bản | Trim, tìm chuỗi con trong tên mùa theo collation DB hiện hành |
| Từ khóa số nguyên không dấu hợp lệ | Khớp tên chứa từ khóa **hoặc** `SeasonNumber` bằng số đã parse |
| Số mùa | So sánh số chính xác, không tìm chuỗi con của field SeasonNumber; ví dụ `000025` khớp mùa 25 |
| Ký tự `%`, `_`, `!`, dấu nháy | Nội dung literal qua EF parameterized `Contains`; không coi là wildcard hay SQL |
| Độ dài search | Tối đa 150 ký tự, vượt quá trả 400; input UI cũng có maxLength 150 |
| Pagination | Giữ validation hiện có: page hợp lệ, size 1–100; UI dùng 20 |
| Thứ tự | SeasonNumber giảm dần, rồi Id giảm dần để có thứ tự ổn định |
| Phạm vi | Luôn giới hạn Sport trước khi lọc; Sport không tồn tại trả 404 |

Lưu ý semantics OR: khi tìm `5`, một tên chứa ký tự `5` cũng có thể xuất hiện dù số mùa khác 5. Không diễn giải kết quả đó là tìm chuỗi con trên field số mùa. Tổng và items đều dùng cùng predicate lọc trước khi phân trang, trong read-only snapshot transaction.

Các caller cũ của `SeasonsAsync` vẫn dùng được vì search là tham số tùy chọn. Không có schema/index/migration mới. Cần triển khai backend read API này cùng frontend để việc tìm kiếm hoạt động đầy đủ.

## 5. Player pagination và async state

Loại bỏ season pager khỏi main leaderboard; chức năng truy cập trang options được chuyển vào popup và đã kiểm tra GET `page=2` thật.

Pager người chơi chỉ nằm dưới bảng, ghi **Trang 1 / 4 · 65 người chơi**, có chevron và disabled/loading states. Giữ metadata tổng đã nhận của **đúng scope môn/mùa** khi tải trang người chơi để pager ổn định. Dữ liệu hàng cũ vẫn bị ẩn trong lúc request pending; không dùng tổng từ mùa/môn trước.

Base UI `focusableWhenDisabled` giữ focus trên nút pager trong lúc đang tải nhưng chặn thao tác lặp. Đã kiểm tra keyboard Enter → loading → kết quả trang 2 và focus vẫn ở nút đó.

Đổi môn remount scope theo sportId: selection về mùa hiện tại, player page về 1, options thuộc môn mới. Đổi mùa đặt player page về 1. Tìm kiếm/đổi trang options không tự đổi mùa đang xem hoặc gọi lại bảng người chơi.

Shared `useSeasonRead` tiếp tục bỏ qua response của effect đã cleanup, đồng thời so sánh request key để ẩn dataset cũ **ngay trong render đổi request**, trước khi effect chạy. Browser đã giữ request mùa cũ/từ khóa cũ pending rồi trả sau response mới; chúng không ghi đè lựa chọn hay bảng mới.

ACTIVE/CLOSING vẫn dùng dữ liệu và season-only counters do backend xác minh/tính. CLOSED đọc immutable FinalPosition; đã kiểm tra trang 4 với hạng **#61**. VOIDED/UPCOMING không dựng achievement snapshot hoặc hàng giả. Không sort/tính lại điểm hay bộ đếm trận bằng React.

## 6. Việt hóa

- `SportHub Ranking` → **Xếp hạng SportHub**.
- `Enrollments` → **Người chơi đầu mùa**; `Chi tiết` → **Thao tác**.
- Nhãn giữ đúng: Sắp diễn ra, Đang diễn ra, **Đang đối soát**, Đã chốt mùa, Đã hủy mùa.
- Tie order diễn đạt bằng **mã người chơi** thay UserId; snapshot/baseline/proof trong phần hiển thị liên quan được diễn đạt thành bản ghi kết quả, dữ liệu đầu mùa, quá trình khởi động mùa.
- Bậc IRON/BRONZE/SILVER/GOLD/PLATINUM/EMERALD/DIAMOND/MASTER/GRANDMASTER/CHALLENGER hiển thị Sắt/Đồng/Bạc/Vàng/Bạch kim/Lục bảo/Kim cương/Cao thủ/Đại cao thủ/Thách đấu trong bảng. Không đổi machine values.
- Enum/data status chưa biết dùng fallback tiếng Việt, không dùng raw code làm nhãn chính.

## 7. Kiểm thử frontend, browser và accessibility

| Kiểm tra cuối | Kết quả |
| --- | --- |
| `npm.cmd test` | **77/77 PASS**, không skip |
| `npm.cmd run build` | **PASS**, không cảnh báo chunk >500 kB |
| Hai trang × bốn viewport × hai theme | **16/16 PASS** |
| Dropdown mở × bốn viewport × hai theme | **8/8 PASS** |
| Luồng Phase 10.2 mới | **6/6 PASS** |
| Luồng browser hồi quy Phase 10 | **28/28 PASS** |
| `git diff --check` | **PASS** |

Viewport: **1440×900, 768×1024, 390×844, 320×700**, light/dark. Microsoft Edge **157.0.4341.60**, Playwright **1.65.1**, axe-core/playwright **4.14.0**; locale vi-VN và timezone Asia/Bangkok. Điều khiển Edge headless thật với context riêng và fake JWT của loopback fixture `localhost:5182`, không thao tác Brave hoặc session người dùng.

**24 cấu hình** không có body overflow ngang, page error hoặc vi phạm axe với WCAG 2 A/AA, 2.1 A/AA tags. Đã xem ảnh trực tiếp ở desktop, tablet, mobile, cả hai theme; không chỉ dựa vào assertions. Vòng review ảnh đã phát hiện xung đột class làm viền outline trong suốt; đã sửa và thêm kiểm tra computed border color/width trong browser.

6 nhóm luồng mới bao gồm: link/route/outline thực tế; enrollment 0/null; tên dài/focus; tải trang options 2; giữ selected Season khi đổi trang/tìm kiếm; tên/số mùa; empty/loading/error/retry/clear; chỉ một pager người chơi ngoài popup; hạng #61; active/closing/closed/voided/upcoming; đổi môn; hai response đến trễ trong cùng môn và khác môn; reset player page; loading ẩn dữ liệu cũ; pager focus; ArrowUp/ArrowDown/Enter/Escape/Tab/Shift+Tab. Request log của 6 nhóm này chỉ có GET.

28 luồng cũ kiểm tra lại Auth/strict grant, CRUD mùa hiện có, xác nhận/VOID, conflict refresh, API errors/timeout, drawer/resize, lịch tự động, profile và route loading. Frontend suite giữ các regression Auth/User/Team và SSR routing hiện có.

Label/aria-labelledby gắn cho bộ chọn; listbox có tên riêng; trạng thái lỗi dùng alert và loading dùng status; pager thông báo trang bằng aria-live. Các bảng có caption, th/col scope và region cuộn có focus ring. Chưa thử NVDA/JAWS hoặc bàn phím ảo trên điện thoại vật lý; đây không phải chứng nhận WCAG đầy đủ.

Build chunk leaderboard cuối **41.13 kB / gzip 14.70 kB**. Combobox được nạp cùng route; không thêm dependency hoặc đưa code fixture/JWT giả vào runtime app.

### Ảnh và bằng chứng

- [Admin desktop sau sửa](../../.local-database/rank-seasons-phase10-2/after/admin-light-1440.png)
- [Admin mobile 320, dark](../../.local-database/rank-seasons-phase10-2/after/admin-dark-320.png)
- [Leaderboard tablet](../../.local-database/rank-seasons-phase10-2/after/leaderboard-light-768.png)
- [Dropdown desktop](../../.local-database/rank-seasons-phase10-2/after/picker-light-1440.png)
- [Dropdown mobile 320, dark](../../.local-database/rank-seasons-phase10-2/after/picker-dark-320.png)
- [Tìm tên mùa](../../.local-database/rank-seasons-phase10-2/after/picker-pagination-selection-search-player-pages-name-search.png)
- [Loading khi đổi mùa](../../.local-database/rank-seasons-phase10-2/after/sport-season-switch-hide-old-board-stale-safe-season-loading.png)
- [Mùa sắp diễn ra tên dài](../../.local-database/rank-seasons-phase10-2/after/sport-season-switch-hide-old-board-stale-safe-upcoming-long-name.png)
- [Loading trang người chơi](../../.local-database/rank-seasons-phase10-2/after/rapid-season-switch-late-board-and-player-loading-player-loading.png)

Kết quả authoritative cuối: [after/results.json](../../.local-database/rank-seasons-phase10-2/after/results.json), gồm 24 cấu hình và 6 luồng mới. Log frontend tests/build/backend/browser trong `.local-database/rank-seasons-phase10-2/`. Ảnh `*-failed.png` từ vòng thử trước được giữ làm lịch sử điều tra; không phải kết quả cuối.

Browser hồi quy: [.local-database/rank-seasons-phase10/phase10-2-regression/browser-results.json](../../.local-database/rank-seasons-phase10/phase10-2-regression/browser-results.json). Fixture đã cập nhật lọc/sort/paging, enrollment 0/null và CLOSING provisional để phản ánh behavior thực tế. Ngoài loopback bị chặn; có thể có cảnh báo preload assets trong fixture, không khẳng định console hoàn toàn không có cảnh báo.

## 8. Backend/MySQL regression và cleanup

Đã chạy `scripts/verify-rank-seasons-phase8.ps1 -Verify`: Release build **0 warnings/errors**; backend unit tests **221 PASS, 1 SKIP** (legacy external-DB test không được bật); MySQL Phase 8/9/10.2 **20 nhóm, 119 assertions, không lỗi**; các hồi quy Phase 2–7 hoàn tất; EF **không có pending model changes**.

Nhóm mới có **15 assertions MySQL**: search Unicode/name, numeric có leading zeros, total/page ổn định, không trùng trang, literal `%/_/!/quote`, SQL-like input không mở rộng query, Sport isolation, blank search tương thích, trang vượt cuối rỗng và validation. HTTP bổ sung **5 assertions** cho anonymous public search, payload, SQL-like text, 400 và 404; các kiểm tra JWT/current-account/strict permission cũ được giữ nguyên.

Evidence chính: `.local-database/rank-seasons-phase8/20261117-042733_45b59d15b2e5487d8a82c15fe4542e3e/` với `results.json`, registry, before/after và cleanup.

Chỉ dùng **localhost:3306/sporthub**, target guard bắt buộc. Fixture commit journal ghi các ID thuộc prefix riêng; cleanup chính xác những record đã đăng ký. Sau suite: **33 tables, 32 business tables đều 0 rows; 16 migrations đã áp dụng giữ nguyên**. Schema và content khớp trước/sau, FixturesCleaned=true. Schema hash:

```text
614ED718655EE16B80D788047679055CC1ABAF9B2938165D3060F4938E1974C8
```

Không replay migration, DROP/TRUNCATE/reset DB/AUTO_INCREMENT, cấp quyền user thật, truy cập clone Phase 7, hoặc chạy application seeders/destructive module runner. Không đổi Team Elo V1, enrollment/baseline, provenance, immutable snapshots, VOID audit hoặc Season lifecycle. Scheduler mặc định tắt, production finalize vẫn unavailable.

## 9. Files thay đổi trong Phase 10.2

| File | Thay đổi |
| --- | --- |
| `frontend/sporthub-user/src/admin/pages/rank-seasons.jsx` | Semantic outlined links, bảng mùa, nhãn/help/count/name clamp |
| `frontend/sporthub-user/src/user/pages/leaderboard.jsx` | Picker, một player pager, scope/loading/focus metadata, tiếng Việt |
| `frontend/sporthub-user/src/components/shared/season-picker.jsx` (mới) | Remote searchable Combobox |
| `frontend/sporthub-user/src/components/shared/season-ui.jsx` | Chặn stale render, pager noun/focus, bậc/trạng thái tiếng Việt |
| `frontend/sporthub-user/src/services/season-contract.js` | Nhãn presentation; giữ fields/codes |
| `frontend/sporthub-user/tests/rank-seasons.test.mjs` | 5 nhóm SSR/contract tests mới và nhãn cập nhật |
| `frontend/sporthub-user/tests/rank-seasons.visual.mjs` | Mock search/order/paging/counts/status/sport names |
| `frontend/sporthub-user/tests/rank-seasons.browser-flows.mjs` | Semantic link/picker tương tác mới trong regression cũ |
| `frontend/sporthub-user/tests/rank-seasons.browser.mjs` | Cho phép origin loopback 5182 cho regression |
| `frontend/sporthub-user/tests/rank-seasons.polish.browser.mjs` (mới) | Before/after, matrix đóng/mở, axe |
| `frontend/sporthub-user/tests/rank-seasons.polish-flows.mjs` (mới) | 6 luồng tổng hợp UI/async/keyboard |
| `backend/SportHub.API/SportHub.API/Controllers/SeasonRankingsController.cs` | Optional GET search parameter |
| `backend/SportHub.API/SportHub.API/Services/SeasonRankingReader.cs` | Bounded, parameterized Sport-scoped search; giữ tối ưu Phase 10 có sẵn |
| `backend/SportHub.API.Tests/SeasonRankingReadTests.cs` | Search normalization/bounds/public GET contract |
| `tests/SportHub.RankSeasons.Phase8.Verify/Phase102SearchChecks.cs` (mới) | Owned MySQL search integration |
| `tests/SportHub.RankSeasons.Phase8.Verify/Phase8Suite.cs` | Đăng ký case mới |
| `tests/SportHub.RankSeasons.Phase8.Verify/Phase8HttpChecks.cs` | Public search HTTP regression |
| `docs/audits/rank-seasons-phase10-2-ui-polish-report.md` (mới) | Báo cáo này |

## 10. Tái lập và giới hạn

Từ thư mục frontend, chạy fixture với `SPORTHUB_VISUAL_PORT=5182`, sau đó `node tests/rank-seasons.polish.browser.mjs`. Cờ `--before` chụp baseline trước sửa; `SPORTHUB_POLISH_FLOWS_ONLY=1` chỉ chạy luồng. QA tools dùng lại `.local-database/rank-seasons-phase10/tools`, không sửa dependencies ứng dụng. Hồi quy cũ dùng `SPORTHUB_QA_ORIGIN=http://localhost:5182`, `SPORTHUB_QA_FLOWS_ONLY=1`.

`SPORTHUB_POLISH_RUN=resume-browser-20261117` ghi lần chạy tiếp tục vào thư mục riêng, giữ nguyên ảnh/log của lượt trước; chỉ chấp nhận tên thư mục gồm chữ, số, dấu gạch ngang hoặc gạch dưới.

Search là substring theo collation hiện có, chưa có fuzzy search, sửa lỗi chính tả hay bộ chỉ mục tìm kiếm chuyên biệt. Bounded paging và debounce ngăn việc tải toàn bộ lịch sử vào browser. Cần triển khai backend search cùng frontend; backend cũ có thể bỏ qua query lạ nên không được dùng để tuyên bố search toàn bộ đã hoạt động.

QA browser dùng dữ liệu giả được kiểm soát; MySQL integration kiểm chứng query thật và cleanup. Không xác nhận cấu hình của một production deployment khác. Migrations/model và các cơ chế an toàn nghiệp vụ được giữ nguyên.

## 11. Xác nhận lại trong phiên tiếp tục — 17/11/2026

Đã chạy lại thực tế, không suy ra PASS từ log cũ:

| Kiểm tra | Kết quả phiên tiếp tục |
| --- | --- |
| Frontend tests | **77/77 PASS**, không skip |
| Frontend production build | **PASS**; bundle hashes giữ nguyên so với lượt trước |
| Backend Release build | **PASS**, 0 warnings/errors |
| Backend xUnit | **221 PASS, 1 SKIP**, không lỗi |
| MySQL Phase 8/9/10.2 | **20 nhóm / 119 assertions PASS**, gồm search GET và HTTP contract |
| Backend regression Phase 2–7 | **PASS**, toàn bộ script hoàn tất exit 0 |
| EF pending model changes | **Không có** |
| Edge matrix hai trang và dropdown mở | **24/24 PASS**, không body overflow ngang/page error/axe violation |
| Browser flows Phase 10.2 | **6/6 PASS**, gồm chuột, keyboard, paging, stale response và reset scope |
| Browser regression Phase 10 | **28/28 PASS**, không xóa/giảm test cũ |
| `git diff --check` | **PASS** |

Các test frontend hiện có tiếp tục kiểm tra Auth/User/Team, strict permission, SSR/routing và presentation Phase 10.1. Không chạy lại performance benchmark Phase 10 vì core implementation không đổi; đã xác nhận lại những luồng liên quan qua browser và backend regressions.

Bằng chứng mới được lưu riêng:

- [Browser matrix và sáu flows](../../.local-database/rank-seasons-phase10-2/resume-browser-20261117/results.json).
- [28 browser regression flows](../../.local-database/rank-seasons-phase10/phase10-2-resume-20261117/browser-results.json).
- [Frontend tests](../../.local-database/rank-seasons-phase10-2/resume-20261117/frontend-tests.log), [production build](../../.local-database/rank-seasons-phase10-2/resume-20261117/frontend-build.log), [backend/MySQL regression](../../.local-database/rank-seasons-phase10-2/resume-20261117/backend-regression.log).
- [MySQL results và cleanup](../../.local-database/rank-seasons-phase8/20261117-085726_21350ce553214a80848e0ad642f8b4eb/results.json).
- Ảnh review trực tiếp lần mới: [Admin desktop](../../.local-database/rank-seasons-phase10-2/resume-browser-20261117/admin-light-1440.png), [dropdown mobile 320 dark](../../.local-database/rank-seasons-phase10-2/resume-browser-20261117/picker-dark-320.png). Bộ ảnh đầy đủ gồm cả bốn viewport và hai theme trong cùng thư mục.

MySQL results xác nhận `FixturesCleaned=true`, business rows sau cleanup bằng 0, schema/content không đổi, **16 migrations đã áp dụng** giữ nguyên. Các lượt regression sau đó cũng hoàn tất preflight/cleanup và model checks; không truy cập clone, không bật scheduler/finalize, không cấp quyền user thật hoặc thay nghiệp vụ Elo.

Đối chiếu SHA-256 **38 file kế thừa** xác nhận chỉ hai file được cập nhật trong phiên tiếp tục: báo cáo này và browser runner để chọn thư mục evidence riêng. Không có thay đổi thêm vào core implementation, test nghiệp vụ hoặc file schema. Không còn lỗi compile/import/JSX/API integration được phát hiện qua các kiểm tra trên. Các giới hạn triển khai và kiểm chứng ở mục 10 vẫn áp dụng; frontend search cần đi cùng backend search đã được kiểm thử.
