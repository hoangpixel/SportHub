# CONTRACT BÀN GIAO MODULE 2: VENUE + COURT + SCHEDULE
**Thành viên phụ trách**: Người 2 (Huy)  
**Đối tượng sử dụng**: Người 3 (Booking, Payment) & Người 4 (Team, Tournament, Match)

**Cập nhật 2026-11-03:** Phạm vi và trạng thái triển khai theo file đăng ký
`BB_DoAn_QuanLySportHub_Nhom12.docx` được đối chiếu tại `MODULE_2_IMPLEMENTATION.md`.
Giữ route `base-slots` và bổ sung alias `availability-base`; endpoint `availability`
mới có kiểm tra Booking/Match. Danh mục khung giờ dùng chung chỉ Admin được sửa.
Đã kiểm thử MySQL, HTTP/JWT thật và bổ sung adapter đặt PRIVATE/PENDING,
phân công Staff và vận hành sân. Phần bổ sung và giới hạn được ghi ở mục 3.
Checklist hiện tại: `CHECKLIST_NGUOI_2.md`.

---

## 1. Danh sách DTOs Bàn Giao

### 1.1 `CourtSummaryDto`
Dùng cho **Người 3** hiển thị tên sân trên Đơn đặt sân (Booking) và **Người 4** hiển thị tên sân cho Trận đấu (Match).

```csharp
namespace SportHub.API.DTOs
{
    public class CourtSummaryDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public int VenueId { get; set; }
        public string? VenueName { get; set; }
        public int SportId { get; set; }
        public string? ImageUrl { get; set; }
        public bool IsActive { get; set; }
    }
}
```

### 1.2 `CourtBaseSlotDto` (Lịch trống nền & Bảng giá)
Dùng cho **Người 3** lấy danh sách các khung giờ hoạt động và giá tiền tương ứng theo thứ trong tuần để kiểm tra tính khả dụng (Availability).

```csharp
namespace SportHub.API.DTOs
{
    public class CourtBaseSlotDto
    {
        public int TimeSlotId { get; set; }
        public TimeSpan StartTime { get; set; }
        public TimeSpan EndTime { get; set; }
        public decimal Price { get; set; }
        public bool IsAvailable { get; set; } = true;
    }
}
```

---

## 2. API Endpoints Bàn Giao Dùng Chung

### 2.1 Lấy khung giờ mở cửa & giá cơ bản theo ngày
- **HTTP Method**: `GET`
- **Route**: `/api/courts/{id}/availability-base?date=YYYY-MM-DD`
- **Quyền**: Public (`[AllowAnonymous]`)
- **Mô tả**: Trả về danh sách các `CourtBaseSlotDto` hoạt động trong ngày chỉ định cùng mức giá đã được cấu hình.
- **Quy trình kết hợp cho Người 3**:
  1. Người 3 gọi `/api/courts/{id}/availability-base?date=...` từ Người 2 để có danh sách slot nền.
  2. Người 3 query bảng `Bookings` (Người 3) và `Matches` (Người 4) trong ngày đó.
  3. Đánh dấu `IsAvailable = false` cho những `TimeSlotId` trùng với Booking hoặc Match đã được xếp.

### 2.2 Lấy thông tin tóm tắt Sân
- **HTTP Method**: `GET`
- **Route**: `/api/courts/{id}`
- **Quyền**: Public (`[AllowAnonymous]`)

### 2.3 Lấy danh sách Sân (có phân trang & lọc)
- **HTTP Method**: `GET`
- **Route**: `/api/courts?sportId=...&venueId=...&pageNumber=1&pageSize=10`
- **Quyền**: Public (`[AllowAnonymous]`)

## 3. API bổ sung sau đối chiếu yêu cầu

### 3.1 Directory và phân công Staff

| Method | Route | Quyền và phạm vi |
| --- | --- | --- |
| GET | `/api/venue-people?role=OWNER\|STAFF&keyword=...` | UPDATE_OWN_VENUE, Owner/Admin; directory OWNER chỉ Admin; trả tối đa 30 tài khoản hoạt động, không trả email/mật khẩu. |
| GET | `/api/owner/venues/{venueId}/staff` | Owner của cơ sở hoặc Admin, UPDATE_OWN_VENUE. |
| PUT | `/api/owner/venues/{venueId}/staff/{userId}` | Phân công hoặc kích hoạt lại STAFF đang hoạt động; cùng phạm vi Owner/Admin. |
| DELETE | `/api/owner/venues/{venueId}/staff/{userId}` | Thu hồi phân công, không xóa tài khoản hay dòng lịch sử phân công. |
| GET | `/api/staff/venues` | VIEW_VENUES; STAFF và phân công hiện hành, tài khoản/role hiện hành được kiểm lại trong DB. |

### 3.2 Vận hành sân

`GET /api/operations/courts?venueId=...&sportId=...&keyword=...&status=...`
đòi VIEW_COURTS. Admin thấy toàn bộ, Owner thấy sân mình, Staff thấy sân của cơ sở
đang được giao. Trả `configuredStatus`, `status`, `sessionId`, `startedAt`,
`scheduledEndAt`, `isOverdue`. RESERVED là lịch đang chiếm sân; IN_USE cần check-in
thật. UNKNOWN không có nghĩa sân trống. Thời gian session là UTC.

Các thao tác ghi cần cả VIEW_COURTS và OPERATE_COURTS, luôn kiểm tra phạm vi:

| Method | Route | Body |
| --- | --- | --- |
| PUT | `/api/operations/courts/{id}/status` | `{ "status": "AVAILABLE\|MAINTENANCE\|UNAVAILABLE" }` (chọn một giá trị). |
| POST | `/api/operations/courts/{id}/reservation-decision` | `{ "bookingCode": "SH...", "status": "CONFIRMED\|REJECTED" }` (chọn một giá trị); chỉ booking PENDING một sân. |
| POST | `/api/operations/courts/{id}/check-in` | `{ "bookingCode": "SH..." }`; booking CONFIRMED, đúng sân, đang trong slot. |
| POST | `/api/operations/courts/{id}/sessions/{sessionId}/finish` | Không cần body; session đang hoạt động của sân đó. |

Check-in theo từng booking_detail, không cho thực hiện lại trên detail đã từng
check-in. Kết thúc phiên không tự đổi booking thành COMPLETED/PAID và không hoàn
tiền. Session quá giờ mà chưa kết thúc chặn lịch tương lai bảo thủ. Người vận hành
phải xác minh đã rời sân rồi kết thúc. Nhân viên bị thu hồi phân công không thể
kết thúc phiên; Owner/Admin hoặc Staff còn quyền có thể xử lý tiếp.

### 3.3 Adapter đặt sân thật

`POST /api/courts/{courtId}/reservations` cần CREATE_BOOKING và tài khoản hoạt động.

```json
{
  "date": "2026-11-10",
  "timeSlotIds": [1, 2],
  "note": "Ghi chú tùy chọn",
  "requestId": "b1a0eedb-6de9-4bd4-b8d1-010d451147b3",
  "expectedTotal": 240000
}
```

Date là ngày Việt Nam, tối đa 24 slot khác nhau. Backend tính giá theo cấu hình
hiện hành và lưu snapshot `booking_details.unit_price`; expectedTotal chỉ dùng
phát hiện giá đã thay đổi, không quyết định giá ghi DB. Trả 201 với
`{ id, bookingCode, status: "PENDING", totalAmount }`. Cùng requestId và cùng
nội dung trả 200 với booking cũ; tái dùng requestId cho nội dung khác trả 409.

Không có voucher/payment/OPEN_PLAY/tự hết hạn trong adapter này. PENDING chiếm
lịch cho đến khi xử lý; từ chối sẽ giải phóng. Xác nhận không có nghĩa đã thanh
toán. Người 3 cần hợp nhất adapter với workflow Booking chính, không tạo thêm
endpoint ghi bỏ qua quy tắc khóa. Không hỗ trợ quyết định booking nhiều sân
qua API một sân này nhằm tránh vượt quyền.

### 3.4 Giao thức chống xung đột bắt buộc cho writer liên module

1. Bắt đầu transaction Serializable và khóa dòng `courts` bằng
   `CourtWriteLock.BeginAsync(context, courtId)` trước khi đọc lịch và ghi.
2. Đọc lại trạng thái sân/cơ sở, lịch tuần, giá và Booking/Match trong cùng
   transaction; so sánh khoảng `[start, end)` theo UTC+7 cho lịch.
3. Ghi booking + detail hoặc match, sau đó commit. Với nhiều sân, khóa theo ID
   tăng dần để giảm deadlock. Không gọi nested BeginAsync trong transaction có sẵn.
4. Lỗi duplicate/deadlock/lock timeout được middleware trả 409. Client tải lại
   hoặc retry có chủ đích; với booking giữ cùng requestId khi retry nội dung cũ.

Schedule/price/court-status và adapter Booking đã dùng giao thức này. Writer
Match của người 4 cần áp dụng tương ứng; test đọc Match không chứng minh writer
ở nhánh khác đã chống trùng. Không xóa booking_detail có lịch sử court_use_sessions;
BookingDetailId là tham chiếu adapter, không phải FK vật lý trong migration EF.

### 3.5 Triển khai và kiểm thử

Migration mới: `20261103100447_AddVenueStaffAndCourtOperations`.
Backend startup bổ sung permission OPERATE_COURTS; đăng nhập lại để nhận claim.
Database chính vẫn `sporthub_db`; backup và kết quả xem
`database/DATABASE_INTEGRATION.md`. Kết quả: 58 test và 34 yêu cầu HTTP thực;
script chạy lại tại `scripts/verify-module2-http.ps1` trên database kiểm thử.
