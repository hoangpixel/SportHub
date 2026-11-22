# Checklist nghiệm thu phần người 2 Venue Court Schedule

Cập nhật ngày 03/11/2026 sau đợt bổ sung chức năng. Phụ trách: Huy, nhánh `feat/venue-court-schedule`.

## Kết luận

Đã bổ sung các thiếu sót trực tiếp của phần Venue–Court–Schedule: sửa môn/trạng thái sân, tra cứu Owner, lọc quản trị và bảng giá, phân công Staff theo cơ sở, vận hành/check-in/kết thúc sân. Trang sân đã nối luồng tạo booking PRIVATE thật ở trạng thái PENDING, không dùng mock và không tự ghi nhận thanh toán.

Đã kiểm chứng 58 test, trong đó có bài tích hợp MySQL kiểm tra tranh chấp booking/lịch/slot, Match chiếm sân và check-in; 34 yêu cầu HTTP với JWT thật; giao diện Owner/Staff và thao tác lưu giá rồi tải lại. Đây không phải tuyên bố hoàn thành toàn bộ đồ án: Payment/Voucher/OPEN_PLAY, quản trị giải đấu, báo cáo và các trang mock thuộc module khác vẫn cần nhóm phụ trách hoàn thiện.

## Nguồn yêu cầu và phạm vi

- Nguồn chính: `D:/NET/BB_DoAn_QuanLySportHub_Nhom12.docx`. Mã I.4, II.5... là mục trong file đăng ký, không phải số trang.
- `D:/NET/NET phân công.docx` giao Huy Venue/Court/Schedule, bàn giao dữ liệu cho người 3 và 4. Báo cáo tiến độ cũ không phải bằng chứng nghiệm thu hiện tại.
- Database chạy chính: `sporthub_db`. Test ghi dữ liệu vào database riêng `sporthub_module2_verify_20261103_171327`, không thêm fixture vào database chính.
- Dấu [x] dưới đây nghĩa là đã triển khai và có bằng chứng kiểm thử trong phạm vi ghi rõ; không mặc định mọi trường hợp thực tế đã được kiểm thử thủ công.

## Checklist hiện tại

| Hoàn thành | Mục đăng ký | Nội dung và bằng chứng |
| --- | --- | --- |
| [x] | Nền tảng DB | Giữ 5 bảng Venue/Court/Schedule/Price/TimeSlot, bổ sung `venue_staff_assignments` và `court_use_sessions`. Migration `20261103100447_AddVenueStaffAndCourtOperations` đã áp dụng sau backup. Không tạo lại các bảng cũ. |
| [x] | I.4 | Public xem sân/cơ sở, lọc nâng cao danh sách sân, sắp xếp/phân trang, lịch và giá thật. Đã mở trình duyệt với API thật. Tab cơ sở vẫn là tìm tên/địa chỉ/khu vực; các bộ lọc môn/giá/ngày/giờ dùng ở tab sân. |
| [x] | I.4, I.5 | Trang sân cho chọn slot, nhập ghi chú, đăng nhập khi xác nhận; API tạo PRIVATE/PENDING, tính lại giá server, lưu unit_price và trả mã booking. Retry cùng requestId không tạo thêm booking. Đã kiểm thử HTTP 401/201/200/409. |
| [x] | I.5 | Booking và Match chặn availability; loại thời gian quá khứ/bảo trì/ngoài lịch. Đã kiểm thử SQL thực với Booking, Match SCHEDULED và Match CANCELLED. |
| [x] | I.5c, II.4 | Ghi booking, sửa lịch/giá/trạng thái cùng dùng transaction và khóa dòng sân. Hai yêu cầu đặt cùng slot chỉ một yêu cầu thành công; cuộc đua đóng lịch/đặt sân không tạo booking trên lịch đã đóng. |
| [x] | II.1-2 | Owner quản lý cơ sở của mình; Owner khác không sửa được sân/phân công nhân viên ngoài phạm vi. Đã thử bằng hai JWT Owner khác nhau và Admin. |
| [x] | II.3 | Thêm sân giữ đúng trạng thái được chọn. Sửa môn hoạt động khi sân chưa có Booking/Match; có lịch sử thì trả 409. UI không còn khóa ô môn khi sửa. |
| [x] | II.3, II.6 | Tìm sân theo tên, lọc trạng thái/môn; chặn ngừng sân/cơ sở còn lịch sử dụng. AVAILABLE cấu hình được phân biệt với trạng thái trống thực tế. |
| [x] | II.4 | Lịch 7 ngày, bật/tắt từng ngày, thời gian hợp lệ đến 24:00, bảo vệ lịch sử dụng đã ghi nhận. HTTP xác nhận lưu thật; test bao gồm lịch bị thu hẹp và tranh chấp đồng thời. |
| [x] | II.5 | Giá theo slot/thứ/khoảng ngày, ưu tiên giá riêng, bật/tắt áp dụng, chống giá âm và khoảng trùng. Bổ sung lọc giờ/giá/thứ/trạng thái/ngày hiệu lực. |
| [x] | II.5b | Lọc bảng giá không xóa dữ liệu đang ẩn. Đã thử trên browser: lọc còn 0/1 dòng, lưu, tải lại vẫn có 1/1 dòng với giá 120000. |
| [x] | II.10 | Owner/Admin tìm tài khoản STAFF đang hoạt động; phân công, thu hồi, phân công lại; tra cứu người đã giao theo tên/trạng thái. Kiểm tra role và phạm vi cơ sở tại backend. |
| [x] | III.3 | Staff chỉ xem sân/cơ sở đang được giao. Thu hồi phân công, khóa tài khoản hoặc mất role STAFF có hiệu lực khi truy vấn tiếp theo kể cả còn JWT cũ. |
| [x] | II.6, III.6 | Màn vận hành có AVAILABLE/RESERVED/IN_USE/MAINTENANCE/UNAVAILABLE/INACTIVE/UNKNOWN. Chỉ check-in booking CONFIRMED đúng sân và đúng giờ; chặn lặp, chặn đổi trạng thái khi đang sử dụng; ghi nhận người bắt đầu/kết thúc. |
| [x] | II.7, III.5/7 phần giao tiếp | Owner/Staff được giao/Admin có thể xác nhận hoặc từ chối booking PENDING bằng mã; chưa thanh toán không bị coi là đã trả tiền. Booking đầy đủ và danh sách quản lý chung vẫn thuộc người 3. |
| [x] | IV.5 | Admin tìm/chọn Owner bằng username/họ tên khi tạo cơ sở; danh sách cơ sở hiển thị chủ sở hữu và hỗ trợ tìm theo Owner. Directory Owner chỉ Admin truy cập. |
| [x] | IV.6 | Trang lịch và vận hành lọc cơ sở/môn/trạng thái/tên; quản lý trong cơ sở có lọc môn. Staff không được dùng màn sửa lịch/giá của Owner. |
| [x] | IV.7 | Khung giờ dùng chung chỉ Admin quản lý. Có kiểm tra overlap, bảo vệ slot có tham chiếu và transaction Serializable; đã thử hai yêu cầu tạo cùng khoảng giờ trên MySQL. |
| [x] | Chuẩn bị demo | Seeder mẫu không còn gán OwnerId/SportId cố định. Chỉ gọi khi Development và `SeedDemoVenues=true`; không tự seed dữ liệu sân vào DB chính trong lần làm việc này. |
| [x] | Kiểm tra chất lượng | Backend build đạt; frontend production build đạt. 58/58 test khi bật MySQL fixture; 34/34 yêu cầu HTTP đúng mã phản hồi. UI desktop 1366px/mobile 390px không tràn ngang tại màn bảng giá đã kiểm tra. |

## Quy tắc mới cần bàn giao

1. Quyền mới `OPERATE_COURTS` được seeder cấp cho OWNER/STAFF/ADMIN. Khởi động lại backend rồi đăng nhập lại để token nhận quyền. Staff vẫn phải có phân công cơ sở hợp lệ.
2. Các API đặt sân tối thiểu ghi vào bảng Booking sẵn có, không tạo bản sao bảng. Không có voucher, thanh toán, OPEN_PLAY, tự hết hạn giữ chỗ hay toàn bộ workflow hủy trong phần bổ sung này.
3. Booking PENDING chiếm lịch cho đến khi được xử lý; Owner/Staff có thể từ chối để giải phóng. Không tự suy diễn trạng thái PAID. Cần thống nhất chính sách hết hạn PENDING với người 3.
4. Check-in áp dụng từng booking_detail trong khung giờ hiện tại, chỉ trạng thái CONFIRMED. Session lưu thời gian UTC; lịch Booking/Match dùng ngày/giờ Việt Nam UTC+7. Booking nhiều slot cần thao tác theo từng slot; không tự coi các slot không liền nhau là một phiên.
5. Session quá giờ nhưng chưa kết thúc được coi là chưa giải phóng sân; lịch tương lai bị chặn bảo thủ cho đến khi nhân viên xác minh và kết thúc phiên. Không tự đánh dấu khách đã rời sân.
6. Person 4 phải dùng cùng khóa dòng sân và kiểm tra Booking/Match trong transaction khi ghi/xếp lại trận. Bộ đọc của người 2 đã được thử với Match thật, nhưng chưa thể đảm bảo một writer module khác không tuân thủ khóa sẽ tránh được race condition.
7. Slot vẫn là danh mục dùng chung do Admin quản lý theo IV.7. Slot riêng 60/90/120 phút theo từng sân là yêu cầu mở rộng, không được ghi là đã làm.
8. Chỉ dùng API từ chối/xác nhận mới cho booking PRIVATE một sân. Booking nhiều sân của module khác trả 404 ở adapter này, tránh cập nhật vượt phạm vi.

## Phần còn thuộc nhóm hoặc cần chốt thêm

- [ ] Người 3: hợp nhất API adapter mới với module Booking chính; voucher/payment/OPEN_PLAY, lịch đặt cá nhân, workflow hủy/hoàn tiền, hết hạn PENDING và các báo cáo.
- [ ] Người 4: tích hợp quy tắc khóa dòng sân vào writer tạo/sửa Match, chốt trạng thái và múi giờ. Không coi test đọc fixture Match là nghiệm thu toàn bộ Tournament.
- [ ] Nhóm: quyết định có cần toàn bộ bộ lọc nâng cao áp dụng cả tab cơ sở hay không; hiện thao tác lọc nâng cao theo sân.
- [ ] Nhóm: quyết định lịch bảo trì theo khoảng thời gian/lý do. File đăng ký ghi tính năng này có điều kiện; hiện hỗ trợ trạng thái bảo trì, không có lịch bảo trì độc lập.
- [ ] Nghiệm thu cuối cùng trên bộ dữ liệu nhóm và các nhánh đã merge. Không dùng dashboard/reviews/booking pages còn mock làm bằng chứng toàn dự án hoàn thành.

## Cách kiểm tra lại

```powershell
dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj
npm --prefix frontend/sporthub-user run build
```

Mặc định test MySQL được báo skipped. Để chạy đủ 58 test, tạo database kiểm thử tên bắt đầu `sporthub_module2_verify_`, áp dụng EF migrations và schema bổ sung, đặt biến môi trường `SPORTHUB_TEST_MYSQL` bằng connection string qua cơ chế bảo mật, rồi chạy test. Không trỏ vào `sporthub_db`; bài test có ghi dữ liệu và cố ý tạo tranh chấp.

Chạy API với database kiểm thử ở cổng 5171, Development; sau đó:

```powershell
./scripts/verify-module2-http.ps1 -ConfirmDisposableDatabase
```

Script ghi tài khoản/cơ sở/sân/booking vào DB của API kiểm thử, không dùng cho production. Không in token. Dùng `SPORTHUB_TEST_PASSWORD` nếu đổi mật khẩu của các tài khoản demo. Dữ liệu test được giữ lại để đối chiếu, không tự xóa database.

Bật dữ liệu demo sân có chủ đích trong Development:

```powershell
dotnet run --project backend/SportHub.API/SportHub.API -- --SeedDemoVenues=true
```

Seeder chọn một Owner hoạt động và môn Football/Badminton có sẵn; không tạo lại venue khi đã có venue. Không bật seed demo trên database có dữ liệu thật ngoài mục đích đã thống nhất.

## File triển khai chính

- `D:/NET/SportHub/backend/SportHub.API/SportHub.API/Controllers/VenueStaffController.cs:1`: directory và phân công/thu hồi Staff.
- `D:/NET/SportHub/backend/SportHub.API/SportHub.API/Controllers/CourtOperationsController.cs:1`: phạm vi vận hành, quyết định booking và check-in/kết thúc.
- `D:/NET/SportHub/backend/SportHub.API/SportHub.API/Controllers/CourtReservationsController.cs:1`: đặt PRIVATE, kiểm tra giá/lịch và idempotency.
- `D:/NET/SportHub/backend/SportHub.API/SportHub.API/Services/CourtBookingStore.cs:1`: SQL adapter và price snapshot trên bảng sẵn có.
- `D:/NET/SportHub/backend/SportHub.API/SportHub.API/Services/CourtWriteLock.cs:1`: giao thức khóa sân.
- `D:/NET/SportHub/frontend/sporthub-user/src/admin/components/venue-operations.jsx:1`: quản lý Staff, directory và vận hành sân.
- `D:/NET/SportHub/frontend/sporthub-user/src/admin/components/schedule/court-configuration.jsx:1`: lọc giá nhưng giữ toàn bộ collection khi lưu.
- `D:/NET/SportHub/backend/SportHub.API.Tests/Module2MySqlTests.cs:1`: kiểm thử tích hợp MySQL, bao gồm tranh chấp Booking/Schedule/TimeSlot và Match.
- `D:/NET/SportHub/scripts/verify-module2-http.ps1:1`: kiểm thử HTTP/JWT thật có thể chạy lại.
- `D:/NET/SportHub/docs/CONTRACT_MODULE_2.md:1`: contract API và quy tắc phối hợp.
