# Rank Seasons — visual và keyboard checklist

Ngày kiểm chứng: **2026-11-16, Asia/Bangkok**. Evidence và giới hạn nằm trong [báo cáo Phase 10](../audits/rank-seasons-phase10-report.md).

## Môi trường an toàn và cách chạy lại

- Dùng `frontend/sporthub-user/tests/rank-seasons.visual.mjs`; chỉ bind loopback `localhost:5179`, API mock dưới `/__fixture/api`. Không trỏ fake JWT vào API thật.
- Browser automation đã chạy bằng **Playwright 1.65.1 / Edge headless 157.0.4341.60**, context/profile riêng, URL được xác minh và request ngoài origin fixture bị chặn. Không điều khiển Brave qua host không xác minh được URL.
- QA tools cài trong `.local-database/rank-seasons-phase10/tools`, không sửa dependencies/lockfile frontend:

```powershell
# Repository root; chỉ cần nếu chưa có bộ công cụ QA.
npm.cmd install --prefix .local-database/rank-seasons-phase10/tools --no-save --package-lock=false --ignore-scripts playwright@1.65.1 @axe-core/playwright@4.14.0

# Terminal thứ nhất, từ frontend/sporthub-user:
node tests/rank-seasons.visual.mjs

# Terminal thứ hai, cùng directory:
node tests/rank-seasons.browser.mjs
```

Mặc định runner chạy 4 viewport × 2 theme × 6 route và các flow. Kết quả/screenshot chỉ ghi vào thư mục QA gitignored. Có thể dùng `SPORTHUB_QA_FLOWS_ONLY=1`, `SPORTHUB_QA_FLOW=<tên flow,phân cách bằng dấu phẩy>` và `SPORTHUB_QA_RUN=<tên lượt>` để chạy lại lỗi cụ thể. Không chạy hai browser suites đồng thời vì API fixtures chia sẻ state; runner reset fixture trước mỗi flow.

Manual trên Brave: tự mở `http://localhost:5179/admin/rank-seasons?fixtureAuth=manager`. Chỉ dùng origin test này. Các mode `anonymous`, `expired`, `user`, `admin-denied`, `manager` đặt bằng query `fixtureAuth`. Script đặt fake session ở origin test, không vào bundle ứng dụng. Đóng server bằng Ctrl+C sau QA.

## Ma trận visual đã tự động kiểm tra và lưu screenshot

Các ô PASS bao gồm light/dark, kiểm tra page overflow/control ngoài màn hình và screenshot. Scan WCAG tags chạy thêm ở 1440 và 320; không phải chứng nhận đầy đủ WCAG.

| Route | 1440×900 | 768×1024 | 390×844 | 320×700 |
|---|---|---|---|---|
| `/admin/rank-seasons` | PASS | PASS | PASS | PASS |
| `/admin/rank-seasons/8` | PASS | PASS | PASS | PASS |
| `/admin/rank-seasons/readiness` | PASS | PASS | PASS | PASS |
| `/admin/rank-seasons/scheduler` | PASS | PASS | PASS | PASS |
| `/leaderboard` | PASS | PASS | PASS | PASS |
| `/profile` | PASS | PASS | PASS | PASS |

- [x] Sidebar/navbar/drawer đúng breakpoint; small mobile không tràn header.
- [x] Tên mùa dài 150 ký tự không đẩy toàn bộ cột khác ra khỏi desktop; dialog wrap nội dung.
- [x] Bảng mobile cuộn ngang trong vùng riêng, có focus và hướng dẫn; ArrowRight thực sự cuộn bảng.
- [x] Filter, server paging, loading, empty, retry 500/network và status badges có chữ.
- [x] Tạo mùa, activate, close, VOID và scheduler chỉ đọc đã thao tác trên browser thật.
- [x] Profile/BXH phân biệt CURRENT/CLOSING/CLOSED/VOIDED/UPCOMING; historical position #61 và next baseline hiển thị từ DTO snapshot.
- [x] Sáu route tải được từ bundle production build riêng có API fixture; không dùng fake JWT với API localhost:5170.

## Keyboard và form — đã thực nghiệm trên browser

- [x] Tab và Shift+Tab nhiều vòng trong create/activate dialog và hai drawer.
- [x] Enter/Space mở thao tác, Escape đóng khi idle; có focus indicator.
- [x] Focus trở về opener sau create; VOID terminal trả về nút refresh còn tồn tại.
- [x] Khi submit, buttons disabled; Enter lặp không tạo POST thứ hai.
- [x] VOID pending không đóng bởi Escape hoặc click backdrop.
- [x] Reason trắng bị chặn và có alert; reason/body không nhận actor/time/policy từ UI.
- [x] Ngày local được gửi một lần thành UTC Z; browser timezone Asia/Bangkok: 09:30 → 02:30Z.
- [x] Label profile liên kết với inputs/selects; tables có header semantics và vùng cuộn nhận keyboard.
- [x] Resize drawer đang mở từ mobile sang desktop gỡ inert/scroll lock và đóng menu.
- [x] 401/expired dẫn về login; user/ADMIN thiếu grant bị chặn; 403 không toast thành công và ẩn mutation controls.
- [x] 409 tải detail/version/readiness mới, không tự retry POST; timeout thật 30 giây chuyển từ loading sang alert.
- [x] Chunk-load failure có loading/error boundary và thao tác tải lại.

## Checklist cho reviewer khi chạy manual lại

Ghi tên reviewer, browser/version, viewport, theme, thời điểm và artifact vào biên bản riêng. Không đánh dấu đã chạy manual nếu chỉ đọc checklist.

- [ ] Kiểm tra sáu route ở bốn viewport và hai theme trên browser mục tiêu của deployment.
- [ ] Dùng Tab/Shift+Tab hoàn toàn, không chuột, qua create/close/VOID; kiểm tra focus không mất sau response.
- [ ] Kiểm tra date picker bàn phím, font zoom 200%, high contrast và reduced motion theo thiết bị thực tế.
- [ ] Kiểm tra bằng Narrator/NVDA hoặc screen reader deployment yêu cầu; nghe label/status/error announcements.
- [ ] Kiểm tra touch/scroll trên điện thoại thật; viewport emulation không chứng nhận phần cứng mobile.
- [ ] Kiểm tra Firefox/WebKit/Brave nếu thuộc support matrix; Phase 10 đã chạy Edge, chưa chứng nhận các engine khác.
- [ ] Thực hiện staging E2E với tài khoản disposable và quyền được cấp theo quy trình riêng; không dùng fake JWT của fixture.
- [ ] Đo performance trên workload có Match/receipt đại diện và mạng/deployment thực tế, theo budget được duyệt.

Các mục manual cuối chưa được thực hiện trong Phase 10. Scheduler mặc định Disabled và production finalize Unavailable tiếp tục là ràng buộc vận hành.
