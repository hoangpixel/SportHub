# Phase 14.1 — Admin Rank Seasons UI và Việt hóa

17/11/2026, Asia/Bangkok. UI-only trên `feat/rank-seasons`. Kế thừa nguyên trạng các thay đổi Phase 14 còn trong working tree (README, audit/guide/checklist và visual fixture/regressions). Không reset/restore/discard hoặc commit/push/merge. Inventory thay đổi kế thừa lưu tại `.local-database/rank-seasons-phase14-1/inherited-stat.txt`.

```text
PHASE14_1_UI_COMPLETE=YES
ALL_ADMIN_LABELS_VIETNAMESE=YES
NAV_PADDING_VERIFIED=YES
FRONTEND_TESTS_PASS=YES
FRONTEND_BUILD_PASS=YES
BROWSER_QA_PASS=YES
BACKEND_CONTRACT_UNCHANGED=YES
PRODUCTION_FINALIZE_ENABLED=NO
SCHEDULER_ENABLED_BY_DEFAULT=NO
```

Phạm vi Việt hóa là presentation của bốn trang Admin; tên riêng SportHub/Elo, dữ liệu người dùng nhập, policy identifiers/machine values trong phần kỹ thuật vẫn giữ nguyên. Không dịch field API, enum, permission, error code hoặc dữ liệu projection. Không chỉnh backend/schema/config/DB hoặc gọi MySQL fixture suites.

## Thiết kế và source

- `src/services/season-admin-copy.js`: mapping Phiên bản dữ liệu/Bản số N, nguồn thao tác, trạng thái unknown, lời thông báo khóa chốt mùa, nhãn kỹ thuật và lỗi tiếng Việt.
- `src/admin/components/season-admin.css`: scoped Admin surfaces/header/card padding/shadow, navigation chung, mobile full-width, reduced motion. Không thay UI library hoặc theme toàn ứng dụng.
- `src/admin/pages/rank-seasons.jsx`: hai React Router Links chung navStyle, bảng cột cân lại 1080px, version tooltip/aria-describedby, detail labels/dialogs/notifications Việt hóa, lịch sử trong details có keyboard focus; hủy mùa/policy codes tách kỹ thuật.
- `src/admin/components/season-monitoring.jsx`: subtitle readiness/scheduler theo yêu cầu, tách điều kiện dữ liệu và quyền chốt mùa chưa kích hoạt, thông báo “Chốt mùa hiện chưa khả dụng”, technical-key presentation, empty state và reset terminology tiếng Việt.
- `src/admin/components/season-finalization-preview.jsx`: giữ Phase 12 GET/projection, đổi version presentation và nhãn hủy mùa.
- `src/admin/components/admin-read-state.jsx`: chỉ sanitize error presentation; original errors giữ nguyên cho permission/refresh handlers. Backend English message/code không trở thành primary copy.
- `src/admin/components/admin-shell.jsx`: đổi nhãn hiển thị Admin Portal/Admin thành Cổng quản trị/Quản trị viên; không đổi role codes, guards hoặc menu permissions.
- Tests copy/interaction/browser được cập nhật cho nhãn mới; không bỏ assertion API payload/version/409/retry/post count. Thêm mapping tests và browser matrix bốn routes với actual computed styles.

Đã đọc AdminShell, Button CVA, shared Card/Table/Badge/ReadState/SeasonStatus, tokens/index.css, copy Phase 10.1 và Phase 14 audit/demo/release guide. Không viết lại lifecycle/search/pagination hoặc engine.

## Padding trước/sau — không suy diễn root cause

Port 5179 đã có process khi bắt đầu; attempt mở server mới bị strictPort từ chối, không kill/ghi đè process đó. Browser đã đọc source Vite đang phục vụ và chụp baseline thực tế tại origin người dùng. Sau sửa, screenshot/DOM xác nhận source mới (Bản số N, nhãn mới và spacing mới). Port 5184 được mở riêng cho preview regression, mock-only.

Baseline **không có lệch padding số học**: cả hai Link đều padding-left/right **10px/10px**, gap **6px**, height **36px**, border **1px**, align-items center, shrink 0. Button CVA lg dùng px-2.5/gap-1.5; icon + nhãn độ dài khác nhau tạo cảm giác gutter/centering chật, không có bằng chứng một bên padding lớn hơn bên kia. Không gán lỗi giả cho border/inheritance. Conditional icon padding của Button chung không cần sửa toàn library.

Shared navigation style mới: **16px/16px**, gap **8px**, height **44px**, border **1px**, cùng radius/line-height, icon16px/shrink0, items/justify center. CSS scoped giữ equal padding ngay cả khi variant khác thay đổi. Desktop/tablet inline-wrap; mobile <640px full-width, không bóp padding của nhãn dài. Width khác nhau desktop là do text, không phải gutter; mobile cùng available width. Vẫn là anchors/React Router Link, không biến thành mutation buttons.

Computed padding/bounds/gap/radius/border/alignment/shrink của cả hai ghi trong before/after results cho 1440/768/390/320 × light/dark. Ảnh list ở mọi viewport chứa hai links. Baseline/after không bị ghi vào historical Phase 10–14 artifacts.

Đo hình học sau sửa ở 1440: icon inset bên trái và text-end inset bên phải đều **17px** (16 padding + 1 border) cho cả hai links; vertical center delta icon/text **0,5px** theo font. Desktop bounds lần lượt khoảng173,55×44 và138,22×44px; mobile links cùng chiều rộng available container. Đây là vị trí thực từ SVG/text Range bounding boxes, không suy ra từ className. Baseline chỉ lưu computed styles/bounds và screenshots, chưa có text Range metrics trước sửa; không tự dựng số liệu đó.

## Các nhãn chính đã đổi

| Trước | Sau |
|---|---|
| Lần cập nhật, vN | Phiên bản dữ liệu, Bản số N |
| Proof enrollment | Bằng chứng kích hoạt mùa |
| Manual / User / Actor | Thủ công / Người dùng / Người thực hiện |
| Scheduler source | Hệ thống |
| Lifecycle machine status | Sắp diễn ra / Đang diễn ra / Đang đối soát / Đã chốt mùa / Đã hủy mùa |
| Audit VOID | Lịch sử hủy mùa |
| VOID terminal | Xác nhận hủy mùa |
| Snapshot / reset / ranked | Bản ghi kết quả cuối mùa / giảm điểm / xếp hạng |
| Candidate pass nhưng khóa chung | Điều kiện dữ liệu: Đã đạt; quyền chốt mùa: Chưa kích hoạt |
| Chưa có lịch sử kiểm tra | Chưa ghi nhận lần kiểm tra tự động nào. |
| Raw English server errors | Thông báo Việt theo 400/401/403/404/409, lỗi khác có fallback trung tính |

Version tooltip đúng yêu cầu: “Phiên bản của dữ liệu mùa giải, dùng để phát hiện xung đột khi nhiều quản trị viên cùng cập nhật.” Không diễn giải version là số lần thay đổi. Unknown source/status/version vẫn Chưa xác định, không tự xem là đạt hoặc thủ công.

## QA và regression

Frontend **94 tests PASS, 0 fail/skip** (baseline 93 + mapping/unknown/error presentation test), production build PASS. Giữ các test cũ, chỉ thay expected display copy/selector khi presentation đổi. Assertions dữ liệu API, numeric values, version/409, clock, permission và request count giữ nguyên.

Dedicated Edge matrix: bốn routes × bốn kích thước × light/dark, reduced motion; axe WCAG AA trong main, focus/semantic table/links, document overflow và equality computed spacing. Đã xem trực tiếp ảnh list mobile light và detail desktop dark. Bảng giữ horizontal-scroll region có label/focus, long names vẫn clamp + title/focus expansion. QA phát hiện intrinsic card width và desktop table overflow trong lúc chỉnh; đã sửa containing width/min-width và cân cột xuống1080, không che overflow bằng cách cắt body.

General existing browser suite được chạy lại để kiểm create/activate/close/VOID/401/403/stale/timeout/keyboard/leaderboard/profile. English-message assertions được đổi sang thông báo Việt tương ứng, giữ request/retry counts. Những lượt development fail/abort giữ log, không tính PASS. Preview suite riêng kiểm dữ liệu server, page/refresh, terminal/empty/pending/error/revoked và GET-only, không POST finalize.

Artifacts chính: `.local-database/rank-seasons-phase14-1/{before,after}/` (32 ảnh mỗi lượt và results.json), tests.log/build.log/browser.log/regression-verified.log/preview.log. Existing general run dùng `.local-database/rank-seasons-phase10/phase14-1-release/`; preview dùng `.local-database/rank-seasons-phase14/phase14-1/preview/` để không overwrite evidence cũ.

Final dedicated matrix log là `browser-final.log`: **32 captures**, 0 document overflow, 0 axe violations. General verified: **48 captures, 28 flows, failures=[]**. Monitoring existing suite: **16 captures, 13 flows PASS**, evidence `.local-database/rank-seasons-phase14/phase14-1/monitoring/`. Preview: **32 captures, 0 violations**, exit0. Tổng 128 matrix captures sau sửa, ngoài 32 baseline screenshots và flow/dialog captures. Browser Edge157.0.4341.60; regression copies đã đổi theo tiếng Việt nhưng vẫn kiểm numeric payload/version/retry/mutation counts. `git diff --check` PASS. Không giảm hoặc bỏ test cũ.

Port5179 đang phục vụ fixture/source mới đã xác nhận qua DOM/screenshots (không tự dừng process của người dùng). Port5184 dùng fixture riêng cho preview, không real API; đã dừng helper do phiên này mở sau QA. Không dùng fake JWT với backend thật. Không mở browser profile của người dùng.

Backend Release/xUnit/MySQL/EF: **NOT_EXECUTED trong UI-only phase**, không có backend/schema/API diff. Baseline Phase 14 backend 231/1 và MySQL audit không được trình bày là vừa chạy lại. Không truy cập DB/user thật. Không manual NVDA/JAWS certification hoặc staging QA; axe/keyboard không thay thế kiểm chứng đó.

## Giữ ranh giới

Không thay version/expectedVersion payload, permission, machine enums/policy IDs, APIs hoặc projection/fingerprint. Không tự tính Elo/tier/position/counters ở React. Không toggle scheduler, POST Finalize hoặc Force Finalize. Candidate pass vẫn không approval, VOID vẫn theo readiness riêng. Production finalize Unavailable và Scheduler Disabled; không staging/production promotion. Những thay đổi Phase 14 kế thừa vẫn nguyên, không commit/push/merge.
