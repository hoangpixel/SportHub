# Dữ liệu QA cho SportHub

Bộ dữ liệu dành cho một schema MySQL riêng trên máy phát triển. Tên cơ sở, đội, giải và hội thoại mẫu có tiền tố `[QA]`. Thời gian đặt sân và mở giải tính theo ngày Việt Nam lúc chạy seed. Thời gian sự kiện và thanh toán lưu UTC.

## Chuẩn bị một schema mới

Trong PowerShell, ở thư mục gốc repo, nhập connection string của MySQL cục bộ cho một schema mới tên `sporthub_qa_<tên>`. Ví dụ dùng `Server=127.0.0.1;Port=3306;Database=sporthub_qa_workflows;User ID=...;Password=...;Pooling=false;AllowLoadLocalInfile=false`. Tài khoản MySQL dùng khi chạy migrations cần quyền tạo schema và chạy các migration của ứng dụng.

```powershell
$env:ConnectionStrings__DefaultConnection = Read-Host 'Connection string của schema MySQL QA' -MaskInput
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:DOTNET_ENVIRONMENT = 'Development'
$env:DemoAccounts__AutoSeedOnFreshDatabase = 'false'
$env:DemoSeed2026__AutoSeedOnStartup = 'false'
$env:QaSeed__Password = Read-Host 'Mật khẩu dùng chung cho các tài khoản QA (12–128 ký tự)' -MaskInput
$project = 'backend/SportHub.API/SportHub.API/SportHub.API.csproj'
dotnet ef database update --project $project --startup-project $project
if ($LASTEXITCODE -eq 0) {
    dotnet run --project $project -c Release --no-launch-profile -- --seed-qa-workflows
}
Remove-Item Env:QaSeed__Password
```

Seed ghi qua một transaction và dùng khóa MySQL để tuần tự hóa hai lần chạy trên cùng schema. Sau khi thành công, chạy lại trả về `QA dataset already installed` và giữ tiến độ hiện tại. Để lặp lại kịch bản từ đầu, chọn tên schema QA mới và chạy lại hai lệnh trên. Các yêu cầu đặt định kỳ và thời hạn mùa sẽ trôi theo thời gian, vì vậy hãy tạo schema mới nếu cần kiểm thử lại trạng thái ban đầu sau một thời gian.

Trong cùng terminal, chạy API QA ở cổng riêng. Sử dụng cùng connection string với lệnh seed.

```powershell
$env:ASPNETCORE_URLS = 'http://localhost:5181'
$env:Cors__AllowedOrigins__0 = 'http://localhost:5182'
$env:Payment__PayOS__Enabled = 'false'
$env:GoogleAuth__Enabled = 'false'
$env:PasswordReset__Enabled = 'false'
$env:PasswordResetSmtp__Enabled = 'false'
$env:RankSeasons__LifecycleScheduler__Enabled = 'false'
$env:RankSeasons__Finalization__Mode = 'Disabled'
dotnet run --project $project -c Release --no-launch-profile
```

Mở terminal thứ hai tại `frontend/sporthub-user` và chạy các lệnh sau. Mở [giao diện QA](http://localhost:5182/login) bằng cửa sổ riêng nếu đang đăng nhập bản Development khác.

```powershell
$env:VITE_API_BASE_URL = 'http://localhost:5181/api'
npm.cmd run dev -- --host localhost --port 5182 --strictPort
```

## Tài khoản

| Tài khoản | Dữ liệu và quyền để thử |
|---|---|
| `qa_admin` | Quản trị, quản lý giải/trận, xét đăng ký, voucher, duyệt đánh giá, hỗ trợ và quản lý mùa |
| `qa_owner`, `qa_staff` | Cơ sở Quận 5, hai sân, kỳ phí hiệu lực, phân công nhân viên, lịch vận hành và hợp đồng |
| `qa_owner_other`, `qa_staff_other` | Cơ sở Gò Vấp, xem chéo quyền truy cập của hai cơ sở |
| `qa_player01`–`qa_player08` | Bốn đội bóng, lịch sử booking, review, Open Play và đội hình thi đấu đã được duyệt |
| `qa_player09` | Đơn đặt định kỳ, lời mời vào đội, booking hết hạn và tài khoản độc lập để thử tham gia Open Play |
| `qa_inactive` | Kiểm tra đăng nhập bị từ chối |

## Kịch bản từ dữ liệu ban đầu

| Luồng | Thao tác kiểm thử và kết quả cần thấy |
|---|---|
| Tài khoản và phân quyền | Đăng nhập theo các vai trò. `qa_staff` chỉ thấy Quận 5, `qa_staff_other` chỉ thấy Gò Vấp trong lịch vận hành. Thử trực tiếp URL điều hành bất kỳ bằng USER và kiểm tra API từ chối thao tác quản trị. |
| Cơ sở, sân và bản đồ | Quận 5 có ghim mẫu; Gò Vấp chưa có ghim. Mở form Gò Vấp và thử `206/12/5` → `206/12/6`, xác nhận lại ghim trước khi lưu. Thử tra cả `273 An Dương Vương, Quận 5, Hồ Chí Minh`. Một sân Pickleball ở trạng thái bảo trì. Sân đang mở có lịch 06:00–23:00 và giá cao điểm từ 18:00. |
| Booking cá nhân | Với `qa_player01`, xem các đơn hoàn tất, rồi đặt khung giờ trống và thử khung giờ đã bị `QA-CHECKIN` giữ. Với `qa_player09`, kiểm tra `QA-HOLD-EXPIRED` hiển thị hết hạn và không chặn đặt mới. Dùng `qa_player02` mở `QA-CANCEL` để xem báo giá hoàn tiền tham khảo. Để thử hủy trực tiếp, tạo một đơn đang giữ chỗ và hủy trước khi thanh toán. |
| Check-in/out và hoàn tất | `QA-CHECKIN` của `qa_player04` diễn ra vào 10:00 ngày hôm sau. Quét trong cửa sổ từ 15 phút trước giờ bắt đầu. `qa_staff` có thể hoàn tất `QA-COMPLETE` vì đơn đã hết giờ và có đủ check-in/check-out. Thử cùng thao tác bằng `qa_staff_other` để kiểm tra phạm vi. |
| Đặt định kỳ | `qa_player09` có yêu cầu đang chờ trên `[QA] Bóng đá A` vào thứ Ba và thứ Sáu. Dùng `qa_owner` gửi đề nghị, sau đó dùng `qa_player09` chấp nhận hoặc từ chối và kiểm tra tổng tiền, lịch buổi và phiên bản đề nghị. |
| Voucher | Thử `QA10` giảm phần trăm, `QAFIXED` giảm tiền, `QAEXPIRED` hết hạn, `QAFUTURE` chưa bắt đầu, `QAQUOTA` đã hết lượt sử dụng. `QA10` đã được `qa_player01` dùng. Hãy thử mã này với một người chơi khác để kiểm tra trường hợp hợp lệ. |
| Open Play | `qa_player09` có thể tham gia rồi rời `[QA] Cầu lông còn chỗ`. Thử tham gia `[QA] Pickleball đã đủ người` và kiểm tra bị từ chối. Dùng nhân viên đúng cơ sở để thử quản lý người chơi và thêm khách. |
| Đánh giá | `qa_player01` có một đánh giá công khai và một đơn sân cầu lông đủ điều kiện tạo đánh giá. `qa_player02` có đánh giá bị ẩn. Dùng admin khôi phục rồi kiểm tra đánh giá xuất hiện ở trang sân. |
| Đội và lời mời | `qa_player09` có lời mời vào `[QA] Sao Mai`. Chấp nhận hoặc từ chối rồi so sánh danh sách thành viên ở hai tài khoản. |
| Giải đấu và điều hành | `[QA] Giải mở đăng ký` có hồ sơ chờ duyệt, duyệt và từ chối. `qa_player07` sở hữu đội chưa đăng ký giải này. Hai giải đang diễn ra có lịch khác nhau để thử chọn đúng giải trong màn hình điều hành. Dùng giải phong trào để thử bắt đầu trận, ghi tỉ số và chuyển đội thắng vào chung kết. |
| Rank và lịch sử trận | `[QA] Giải Elo có lịch` dùng mùa `ACTIVE` và đội hình đã chốt. Chọn cầu thủ của cả hai đội, bắt đầu trận và ghi kết quả để sinh lịch sử/Elo qua nghiệp vụ. Có mùa kế tiếp `UPCOMING`. Các màn hoàn tất mùa và reset Elo dùng chế độ kiểm thử riêng trong hướng dẫn Rank Seasons. |
| Hỗ trợ | Có hội thoại chưa nhận, đã phân công, đã xử lý và đã đóng. Dùng admin hoặc nhân viên có quyền để nhận, phản hồi, đổi trạng thái và kiểm tra người chơi chỉ thấy hội thoại của mình. |
| Hợp đồng, kỳ phí và lương | Hai chủ sân có kỳ phí hiện tại `PAID` và kỳ tiếp theo `UNPAID`. Hai nhân viên có hợp đồng đang hiệu lực. Kỳ lương mẫu của Quận 5 đã xác minh, kỳ lương Gò Vấp còn chờ. Dùng hai chủ sân để kiểm tra danh sách, quyền và trạng thái đối soát tương ứng. |

Thanh toán booking có cờ `IsDemo`/`IsMock`, nên các chỉ số doanh thu thực bỏ qua các khoản này. Kết quả thi đấu và lịch sử Elo mới phát sinh khi ghi kết quả trong ứng dụng. PayOS/bank/webhook, Google OAuth, OTP qua SMTP và kết quả tìm kiếm Mapbox trực tiếp cần cấu hình nhà cung cấp hoặc bộ test giả lập riêng. Ghim QA Quận 5 là tọa độ mẫu để kiểm tra giao diện.

- [Hướng dẫn và test Rank Seasons](rank-seasons-demo-and-test-guide.md)
- [Hướng dẫn cấu hình PayOS](../PAYOS_SETUP.md)
