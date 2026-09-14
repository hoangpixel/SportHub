# CONTRACT BÀN GIAO MODULE 2: VENUE + COURT + SCHEDULE
**Thành viên phụ trách**: Người 2 (Huy)  
**Đối tượng sử dụng**: Người 3 (Booking, Payment) & Người 4 (Team, Tournament, Match)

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

