# Đánh giá tiến độ SportHub và checklist hoàn tất

## 1. Phạm vi và kết luận

Đánh giá trên checkout nhánh `dev`, commit `73db3c5`, đối chiếu [NET phân công.docx](./NET%20ph%C3%A2n%20c%C3%B4ng.docx), [luồng hoạt động.docx](./requirements/lu%E1%BB%93ng%20ho%E1%BA%A1t%20%20%C4%91%E1%BB%99ng.docx), mã nguồn hiện tại và kết quả kiểm thử chạy trong checkout này. Không kết nối hoặc kiểm tra trực tiếp database đang triển khai; vì vậy số bảng trong DBML/migration không được xem là số bảng vật lý trong database.

**Kết luận:** Nhiều nghiệp vụ lõi đã có backend thật — Auth/User/Sport, Venue/Court/Availability, PRIVATE Booking/Payment, Team/Tournament, Bracket/Match/Rank/History và Support. Tuy vậy, chưa thể kết luận dự án hoàn tất hoặc sẵn sàng nộp:

1. **OPEN_PLAY chưa có luồng lưu dữ liệu thật**; màn hình đang dùng mock data và chỉ thay đổi state cục bộ.
2. **Xếp lịch Tournament còn thiếu một số ràng buộc nghiệp vụ**: kiểm tra môn của sân khớp môn giải, giới hạn ngày thi đấu của giải và thời gian nghỉ giữa các trận.
3. **Rank eligibility của Tournament chưa được áp dụng** dù DBML có các trường giới hạn rank; snapshot roster/rank hiện được ghi khi duyệt đội, khác với mô tả snapshot khi đăng ký.
4. **Build và test frontend chưa đạt** do thiếu `qrcode.react`; dependency có trong `package.json` nhưng không có trong `pnpm-lock.yaml` hoặc `node_modules`.
5. Backend có **4 test migration thất bại** do kỳ vọng migration cũ; **21 test bị skip**, trong đó các test cần MySQL không chạy vì chưa cấu hình `SPORTHUB_TEST_MYSQL`.
6. Chưa tìm thấy bộ báo cáo cuối cùng, bảng bàn giao đầy đủ UC/Q/TC hoặc bộ 8–12 ảnh giao diện để nộp.

## 2. Trạng thái 12 Use Case

| Mã | Chức năng | Trạng thái hiện tại và việc còn lại |
|---|---|---|
| UC01 | Register | **Đã có backend.** Đối chiếu luồng đăng ký, validation và lỗi thực tế; bổ sung ảnh và đặc tả vào báo cáo. |
| UC02 | Login/JWT | **Đã có backend.** Có login và xác thực JWT; cần bàn giao sequence/token flow và bằng chứng API/UI. |
| UC03 | User profile | **Đã có backend.** Cần đưa các API profile và trường hợp lỗi vào đặc tả/bộ TC. |
| UC04 | Sport CRUD | **Đã có API.** Hoàn tất bằng chứng CRUD, quyền Admin và ảnh giao diện đang gọi API thật. |
| UC05 | Tìm kiếm sân | **Đã triển khai đáng kể.** Tìm/lọc sân và thông tin Venue/Court có backend; cần ảnh và mã Q04 có kết quả thật. |
| UC06 | Availability | **Đã triển khai đáng kể.** Có kiểm tra occupancy Booking/Match; cần xác nhận writer từ các module cùng tuân thủ khóa dùng chung và đưa trường hợp xung đột vào TC. |
| UC07 | Booking PRIVATE | **Backend thật, cần xác nhận frontend/build.** Có luồng Booking/Payment/Voucher/Review; hiện frontend tests và build bị chặn bởi dependency `qrcode.react` thiếu. |
| UC08 | OPEN_PLAY | **Chưa hoàn thành.** [open-play.jsx](../frontend/sporthub-user/src/user/pages/open-play.jsx) lấy dữ liệu từ mock; Join/Leave chỉ cập nhật state trong trang. Cần API và persistence thật. |
| UC09 | Tạo đội và đăng ký giải | **Backend đã có phần lớn, còn thiếu rule.** Team/registration/nomination/approval đã có; chưa thấy thực thi min/max rank eligibility. Snapshot được lưu lúc approval, cần thống nhất với yêu cầu snapshot lúc registration. |
| UC10 | Bracket / xếp lịch Match | **Backend đã có, còn thiếu ràng buộc.** [TournamentBracketStore.cs](../backend/SportHub.API/SportHub.API/Services/TournamentBracketStore.cs) kiểm tra lịch sân và occupancy, nhưng `ScheduleMatchAsync` chưa kiểm tra môn sân khớp môn trận, ngày nằm trong khoảng giải, hoặc `break_duration_minutes`. |
| UC11 | Match result / Rank / History | **Đã có backend đáng kể.** Có xử lý kết quả, roster/history và giao dịch rank; cần chạy lại test tích hợp MySQL và bổ sung bằng chứng TC18–TC19. |
| UC12 | Support 1-1 | **API đã có.** [SupportChatController.cs](../backend/SportHub.API/SportHub.API/Controllers/SupportChatController.cs) có luồng hội thoại/nhắn tin; realtime phụ thuộc cấu hình `SupportRealtime:Enabled`, nên chỉ ghi là realtime đã chạy nếu kiểm chứng đúng môi trường. |

Các trạng thái “đã có backend” không đồng nghĩa đã có đủ UI thật, kiểm thử end-to-end, ảnh minh chứng hay nội dung báo cáo.

## 3. Các hạng mục nộp bài còn thiếu

### 3.1 Bản đồ trách nhiệm theo tài liệu phân công

| Người phụ trách theo tài liệu | Phạm vi chính | Việc phải hoàn tất |
|---|---|---|
| Hoàng | UC01–UC04, Q01–Q03, TC01–TC08 | Đặc tả Auth/User/Sport, kiến trúc Controller–Service–EF, JWT/permission, ảnh và truy vấn thực tế. |
| Huy | UC05–UC06, UC10, Q04–Q05, TC09–TC11 | Tìm sân/availability, overlap Booking–Match, lịch trận, bracket 8 đội và các test xếp lịch. |
| Đạt | UC07, phần đăng ký của UC09, Q06–Q08, TC11–TC15, phần TC18 | Booking/Payment/Voucher/Review và Tournament registration; phân biệt mock với API thật. |
| Nghĩa | UC08, UC11, UC12, Q09–Q10, TC16–TC17, TC19–TC20 | OPEN_PLAY, rank/roster, kết quả/lịch sử trận và Support; chỉ mô tả realtime khi đã xác minh. |

### 3.2 Use Case, truy vấn, test và ảnh

- **12 UC:** Có danh sách và phân công trong tài liệu, nhưng cần hoàn tất từng đặc tả với tiền điều kiện, luồng chính, nhánh lỗi, API/code và trạng thái triển khai.
- **10 truy vấn LINQ/SQL:** Chưa có gói Q01–Q10 được đối chiếu trong báo cáo. Mỗi mục cần truy vấn thật trong code, mục đích, tham số, kết quả mẫu và ảnh/output; không nộp SQL giả định.
- **20 test case:** Suite hiện có nhiều test tự động nhưng chưa thay thế bảng TC01–TC20 của đề bài. Mỗi TC cần bước chạy, dữ liệu đầu vào, expected, actual và kết quả chạy gần nhất.
- **Ảnh giao diện:** Chưa có bộ 8–12 screenshot nộp bài (ngoài hình ERD). Tài liệu phân công dự kiến 12 ảnh: Auth/User/Sport/Admin (4), Venue/Court/Schedule (2), Booking/Payment (2), Tournament/Bracket (2), Open Play/Rank/Support (2). Ghi rõ ảnh mock/demo hay ảnh từ API thật; không chụp token, password hoặc dữ liệu cá nhân thật.
- **Báo cáo:** Chưa thấy bản báo cáo cuối đã điền thông tin nhóm, commit/branch, nguồn hình, caption, mục lục và trạng thái tính năng. Hãy hoàn tất mẫu Word, cập nhật mục lục/danh mục trước khi xuất bản nộp.

## 4. Kết quả kiểm tra trên checkout này

| Hạng mục | Kết quả | Ý nghĩa |
|---|---|---|
| Backend tests: `dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj --no-restore` | **1.999 passed, 4 failed, 21 skipped** (2.024 tổng) | Bốn lỗi nằm ở các test `DatabaseMigrationTests`, `VerifiedSupplementalAdoptionTests`, `OfflineSchemaExportTests`, `SupportSchemaMigrationTests`: chúng còn kỳ vọng danh sách/số migration cũ. Không sửa test bằng cách chỉ đổi số; cần đối chiếu chuỗi migration và ý định từng test trước. |
| Test cần MySQL | **Bị skip** | `SPORTHUB_TEST_MYSQL` chưa được cấu hình; kết quả hiện tại chưa chứng minh hành vi trên MySQL thật. |
| Frontend tests: `npm --prefix frontend/sporthub-user test` | **823 passed, 37 failed** (860 tổng) | Các lỗi ghi nhận import không tìm thấy `qrcode.react` từ `payos-checkout.jsx`; vì vậy nhóm test Booking/Payment liên quan chưa được xác minh. |
| Frontend production build | **Failed** | Vite dừng ở import `qrcode.react` trong `src/components/shared/payos-checkout.jsx`. |
| Schema/migration source | **34 bảng trong DBML; 45 migration source files** | Tài liệu phân công nhắc 30 bảng thiết kế; các con số này không xác nhận schema vật lý hoặc database đang chạy. Cần đối chiếu với database disposable/môi trường triển khai trước khi báo cáo số bảng thực tế. |
| Screenshot/report | **Chưa đủ minh chứng** | Chưa có bộ ảnh giao diện 8–12 ảnh hoặc báo cáo cuối được đối chiếu với trạng thái checkout này. |

`qrcode.react` có khai báo trong [package.json](../frontend/sporthub-user/package.json), nhưng chưa có trong [pnpm-lock.yaml](../frontend/sporthub-user/pnpm-lock.yaml) và không được cài trong `node_modules`. Các kết quả lịch sử trong [CHECKLIST_NGUOI_2.md](./CHECKLIST_NGUOI_2.md) và [MODULE_2_IMPLEMENTATION.md](./MODULE_2_IMPLEMENTATION.md) là bằng chứng của lần kiểm tra trước, không thay thế kết quả trên checkout hiện tại.

## 5. Checklist và hướng dẫn thực hiện

### Giai đoạn A — Làm cho build/test đáng tin cậy

- [ ] **Chốt package manager của frontend.** Đồng bộ lockfile với `package.json`, gồm `qrcode.react`; review diff lockfile rồi cài dependency từ lock đã chốt. Không commit `node_modules`.
- [ ] Chạy lại frontend tests và build sau khi cài đúng dependency. Điều kiện đạt: không còn lỗi import; toàn bộ test pass; production build thành công.
- [ ] **Rà soát bốn test migration thất bại.** Đối chiếu migration mới nhất với các assertion trong bốn test, xác định assertion nào đang kiểm tra invariant và assertion nào chỉ khóa cứng danh sách cũ. Cập nhật test theo schema/migration chủ đích, không xóa assertion để làm xanh giả.
- [ ] Tạo database MySQL disposable, áp dụng migrations và schema supplemental theo hướng dẫn của project; đặt `SPORTHUB_TEST_MYSQL` qua cơ chế bảo mật rồi chạy test liên quan. **Không chạy test ghi dữ liệu trên database production hoặc database dùng chung.**
- [ ] Lưu kết quả build/test mới cùng branch và commit SHA; ghi rõ test nào còn skip và lý do.

### Giai đoạn B — Hoàn thiện nghiệp vụ còn thiếu

- [ ] **OPEN_PLAY:** thêm API đọc danh sách/tạo session/join/leave; lưu participant thật; kiểm tra host, hạn tham gia, min/max, capacity, duplicate join/leave và trạng thái session trong transaction. Thay mock trong [open-play.jsx](../frontend/sporthub-user/src/user/pages/open-play.jsx) bằng service/API; có loading, empty, lỗi và unauthenticated states. Xác nhận OPEN_PLAY không cập nhật rank.
- [ ] **Rank eligibility:** bổ sung dữ liệu giới hạn/rule vào DTO và đường đọc Tournament; áp dụng `min_rating_points`, `max_rating_points`, `rank_eligibility_rule` cho roster theo rule đã thống nhất. Tạo test biên dưới/trên, thành viên chưa có rank và rank thay đổi giữa nomination/approval.
- [ ] **Thời điểm snapshot:** thống nhất snapshot rank/roster được chụp ở thời điểm đăng ký hay khi được duyệt. Cập nhật service, DBML/comment và test cho cùng một quy tắc; hiện [TournamentRegistrationService.cs](../backend/SportHub.API/SportHub.API/Services/TournamentRegistrationService.cs) ghi snapshot lúc approval.
- [ ] **Xếp lịch Tournament:** trong cùng transaction, xác nhận `court.SportId == match.SportId`, ngày/giờ nằm trong thời gian giải, thời lượng trận hợp lệ và khoảng nghỉ `break_duration_minutes` giữa các trận. Bổ sung test cho sân sai môn, ngoài ngày giải, thiếu thời gian nghỉ và tranh chấp với Booking/Match.
- [ ] **Frontend còn mock:** kiểm tra các home/admin payment/dashboard/ticker/chart screens được ghi nhận đang dùng mock; thay bằng API thật hoặc đánh dấu rõ là chưa triển khai. Không dùng screenshot mock để chứng minh API đã chạy.
- [ ] **Support realtime:** kiểm tra Hub, client và cấu hình môi trường thật; nếu chưa bật hoặc chưa kiểm tra end-to-end thì báo cáo Support API là có, realtime là chưa xác minh.

### Giai đoạn C — Chuẩn bị bàn giao và báo cáo

- [ ] Tạo bảng **UC01–UC12**: owner, tiền điều kiện, luồng chính, lỗi, API/source, ảnh, trạng thái code/merge/test.
- [ ] Tạo bảng **Q01–Q10** từ LINQ/SQL đang chạy trong code; ghi tham số và dữ liệu đầu ra kiểm chứng được.
- [ ] Viết bảng **TC01–TC20** với setup, input, bước, expected, actual và pass/fail từ lần chạy mới. Bảo đảm TC16–TC17 bao phủ Open Play sau khi có API; TC18–TC19 bao phủ registration/rank/result; TC20 bao phủ Support.
- [ ] Chụp **8–12 ảnh giao diện**, khuyến nghị đủ 12 theo phân bổ ở mục 3.2. Đặt caption, nguồn, UC liên quan và nhãn `mock`/`API thật`.
- [ ] Đối chiếu ERD/DBML với migration và database disposable. Báo riêng: số bảng thiết kế, số migration, số bảng quan sát được trên database cụ thể; không gọi chúng là một con số duy nhất.
- [ ] Xác nhận nhánh/commit chứa từng module đã merge vào nhánh nộp; ghi commit SHA cuối. Cập nhật contribution sau khi cả nhóm xác nhận.
- [ ] Hoàn thiện báo cáo theo mẫu: đủ chương, Heading/Caption, mục lục/danh mục, nguồn, kết luận giới hạn; điền tên/MSSV/lớp/giảng viên/nhóm sau khi xác minh.

## 6. Điều kiện kết thúc

Chỉ đánh dấu dự án sẵn sàng bàn giao khi:

- [ ] 12 UC có trạng thái và bằng chứng thật; mọi mock/điểm chưa làm đều được nêu rõ.
- [ ] Build backend/frontend thành công; test không còn lỗi migration/dependency chưa xử lý.
- [ ] Test MySQL được chạy trên database disposable; kết quả bỏ qua được giải thích rõ.
- [ ] Đủ 10 truy vấn có code, 20 test case có actual, và 8–12 screenshot có caption/nguồn.
- [ ] Báo cáo khớp branch/commit được nộp; schema thiết kế không bị mô tả nhầm thành database đã triển khai.
