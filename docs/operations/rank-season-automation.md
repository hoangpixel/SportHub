# Vận hành mùa giải và reset Elo

Sau khi hoàn tất thiết lập tài khoản, giữ các tùy chọn demo tắt. Với backend chạy trong môi trường `Development`, đặt các dòng sau trong `.env` của API hoặc biến môi trường của tiến trình:

```dotenv
DemoAccounts__AutoSeedOnFreshDatabase=false
DemoAccounts__Enabled=false
DemoSeed2026__Enabled=false
DemoSeed2026__AutoSeedOnStartup=false
RankSeasons__LifecycleScheduler__Enabled=true
RankSeasons__Finalization__Mode=LocalDevelopment
```

Ở môi trường `Production`, dùng cùng cấu hình với `RankSeasons__Finalization__Mode=Production`. Đặt chuỗi kết nối và bí mật triển khai qua cấu hình riêng của môi trường. `Disabled` tắt cả chốt mùa lẫn scheduler, kể cả khi cờ scheduler bật. Đặt riêng cờ scheduler thành `false` để tạm dừng tự động hóa và vẫn cho phép Admin chốt thủ công trong chế độ vận hành.

Hai chế độ vận hành truy vấn toàn bộ môn và mùa trong database đã cấu hình. Có thể xóa các khóa `SeasonIds` và `SportId` cũ vì hệ thống bỏ qua chúng trong hai mode này. `ControlledE2E` vẫn dùng phạm vi thử nghiệm riêng. Chu kỳ mặc định là 60 giây với tối đa 50 mùa mỗi lượt.

## Triển khai

Trước khi khởi động API bản mới, backup database và dùng kết nối triển khai đã được kiểm tra để áp dụng các migration còn thiếu. Từ thư mục gốc:

```powershell
$api = 'backend/SportHub.API/SportHub.API'
dotnet ef database update --project $api --startup-project $api
```

Migration `20261206153804_AddRankSeasonFinalizationAuditSource` giữ nguyên lịch sử cũ, gán nguồn `MANUAL` cho các audit hiện có, cho phép `SCHEDULER` ghi với ActorUserId null, và giữ FK cùng các trigger kiểm tra snapshot và tính bất biến. Migration chỉ hỗ trợ nâng cấp. Runtime account cần quyền đọc và ghi theo luồng scheduler trên bảng mùa, enrollment, rank, snapshot và audit. Dùng quy trình quyền và kết nối trong [hướng dẫn triển khai](fresh-clone-setup.md).

```powershell
# Terminal backend, từ thư mục gốc
$env:DOTNET_ENVIRONMENT = 'Development'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project backend/SportHub.API/SportHub.API --no-launch-profile --urls http://localhost:5170

# Terminal frontend, từ thư mục gốc
Set-Location frontend/sporthub-user
$env:VITE_API_BASE_URL = 'http://localhost:5170/api'
npm.cmd run dev -- --host localhost --port 5173 --strictPort
```

## Nghiệm thu trên môi trường kiểm thử

1. Đăng nhập Admin, mở **Quản lý mùa giải → Lịch tự động**, xác nhận mode và chu kỳ. Tạo mùa sắp bắt đầu cho hai môn trong lúc API đang chạy.
2. Sau giờ bắt đầu, kiểm tra chuyển sang **Đang diễn ra** và audit ghi nguồn hệ thống. Tạo và bắt đầu trận xếp hạng hợp lệ, rồi để ít nhất một trận chưa ghi kết quả đến hết mùa.
3. Xác nhận mùa chuyển sang **Đang đối soát** và scheduler báo còn trận chưa hoàn tất. Giải quyết trận, đợi lượt tiếp theo, kiểm tra mùa đã chốt, nhật ký ghi **Hệ thống tự động**, lịch sử cuối mùa hiển thị và Elo hiện tại đã áp dụng đúng reset.
4. Khởi động lại API trên database kiểm thử và kiểm tra Elo, lịch sử và số bản ghi audit vẫn giữ nguyên. Tạo mùa mới và kiểm tra điểm đầu mùa lấy từ Elo sau reset.
5. Kiểm tra riêng một mùa rỗng và một mùa UPCOMING đã quá hạn. Cả hai cần Admin xem xét theo quy trình hiện có. Để nghiệm thu chốt thủ công, tắt cờ scheduler và dùng trang chi tiết của một mùa đủ điều kiện với tài khoản có quyền.
