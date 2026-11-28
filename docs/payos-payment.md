# Thanh toán QR payOS

SportHub dùng SDK .NET chính thức `payOS` 2.1.1. Backend giữ mock cho test nội bộ. payOS và chế độ demo đều mặc định tắt; không có khóa bí mật trong frontend hay repository.

## Cấu hình và migration

Thực hiện trong `backend/SportHub.API/SportHub.API`. Giữ connection string ở user-secrets hoặc môi trường như cấu hình DB hiện tại. Áp dụng migration mới `20261127064707_AddPayOSPayments` bằng tài khoản migration, trước khi chạy API mới:

```powershell
dotnet ef database update
dotnet user-secrets set "Payment:PayOS:ClientId" "<client-id>"
dotnet user-secrets set "Payment:PayOS:ApiKey" "<api-key>"
dotnet user-secrets set "Payment:PayOS:ChecksumKey" "<checksum-key>"
dotnet user-secrets set "Payment:PayOS:Enabled" "true"
dotnet user-secrets set "Payment:PayOS:FrontendUrl" "http://localhost:5173"
```

Nhập giá trị thực tại máy local; không gửi khóa vào chat, source hoặc audit. Ở server triển khai, dùng biến môi trường `Payment__PayOS__ClientId`, `Payment__PayOS__ApiKey`, `Payment__PayOS__ChecksumKey`, `Payment__PayOS__Enabled=true`, `Payment__PayOS__FrontendUrl=https://<frontend>`. Các tên rút gọn `PAYOS_API_KEY` không được tự ánh xạ. `.env` của repo có allowlist riêng; dùng user-secrets hoặc biến môi trường tiến trình cho payOS.

Mock được điều khiển bằng `Payment:MockEnabled`; có thể tắt mock khi thử payOS để khách chỉ thấy lựa chọn chuyển khoản thật.

## Demo chuyển tiền nhỏ

```powershell
dotnet user-secrets set "Payment:PayOS:DemoEnabled" "true"
```

Chỉ bật với môi trường `Development`, MySQL `localhost` và DB demo `sporthub_development` hoặc `sporthub_manual_test`. Cấu hình khác khiến ứng dụng từ chối khởi động. Không đổi tên hoặc dùng DB nghiệp vụ thật để vượt rào này. Tắt bằng `DemoEnabled=false` khi kết thúc thử nghiệm.

Demo tính `max(2000, floor(TotalAmount / 100))` cho tổng lớn hơn 0 trên tổng backend sau voucher, lưu kết quả vào `Payment.Amount`, gắn `IsDemo=true`. Ví dụ tổng đơn 195.000đ tạo yêu cầu 2.000đ; giao diện khách hiển thị **Giá đặt sân 195.000đ** cùng nhãn **Demo**, không hiển thị số tiền thử hoặc thực thu ở màn QR/thành công. Cạnh QR nhắc khách kiểm tra số tiền trong ứng dụng trước khi xác nhận; số tiền thật vẫn nằm trong QR payOS và dữ liệu backend để đối soát. Giá booking, discount và voucher snapshot giữ nguyên. Yêu cầu hiện cho phép số nguyên VND từ 1.000đ; đơn miễn phí dùng mock nội bộ. Ngoài demo, `Payment.Amount` bằng chính tổng sau voucher.

Đây là tiền thật: payOS không có sandbox riêng. Người dùng tự chuyển tiền trong app ngân hàng. Demo vẫn tiêu thụ voucher khi xác nhận thành công theo nghiệp vụ hiện tại. `ReceivedAmount` lưu số thực thu từ những reference ngân hàng khác nhau; chữ ký webhook được SDK kiểm tra trước mọi thay đổi.

## Webhook HTTPS khi chạy local

1. Chạy `dotnet dev-certs https --trust` nếu máy chưa tin certificate Development.
2. Chạy API bằng profile HTTPS: `dotnet run --launch-profile https` (HTTPS local mặc định `https://localhost:7148`). Chạy frontend qua `npm run dev`.
3. Mở tunnel tới **HTTPS upstream**: `ngrok http https://localhost:7148`. Dùng HTTPS upstream tránh vòng redirect do `UseHttpsRedirection`. Giữ tunnel và API hoạt động suốt thử nghiệm.
4. Trong kênh thanh toán tại `https://my.payos.vn`, cấu hình webhook thành `https://<ten-tunnel>/api/payments/payos/webhook`. Đổi lại khi URL tunnel đổi. Endpoint không cần bearer token; bắt buộc chữ ký SDK hợp lệ. Webhook kiểm tra kênh có orderCode chưa biết được ghi nhận `UNKNOWN_ORDER` và trả 200, không thay đổi booking.
5. Tạo booking mới còn hạn, vào `/payment?bookingId=<id>`, chọn **Chuyển khoản QR qua payOS**. Xác nhận hai số tiền trước khi dùng app ngân hàng quét QR. Giữ trang máy tính mở: trang tự đọc backend mỗi 3 giây và hiện **Đã xác nhận đặt sân** sau webhook hợp lệ.

FrontendUrl có thể là localhost vì dùng để quay lại trình duyệt khách. Webhook phải là HTTPS công khai để payOS gọi được. Return/cancel URL và nút khách bấm không được dùng để ghi nhận SUCCESS.

## Luồng lưu trữ và đối soát

- `POST /api/bookings/{id}/payment/payos`: kiểm tra owner, trạng thái, slot còn hợp lệ, deadline, revision và snapshot tổng. Khóa court/booking theo cơ chế chung với hủy đơn và sweep. Lưu intent/orderCode trước gọi SDK; bấm lại và reload dùng attempt còn hiệu lực. Link không được hết hạn sau deadline giữ sân.
- Nếu response tạo link bị mất, backend thử lại cùng orderCode và tra cứu qua SDK. API tra cứu payOS không trả chuỗi QR; trường hợp phục hồi này cung cấp trang checkout payOS để mở QR, không tạo order mới. GET thường trả nguyên QR đã lưu.
- `POST /api/payments/payos/webhook`: SDK xác minh chữ ký, rồi đối chiếu orderCode, paymentLinkId, amount, currency và `data.code=00` trong dữ liệu đã ký. Không dựa vào outer success/code chưa được ký. `PayOSWebhookEvents` lưu từng event đã xác minh với reference ngân hàng, số tiền, thời điểm provider, thời điểm nhận và kết quả xử lý.
- Cập nhật `Payment SUCCESS`, `PaidAt`, voucher usage và `Booking CONFIRMED` trong cùng transaction. Khóa voucher và kiểm tra deadline lần cuối trước xác nhận. Event trùng và reference trùng không cộng tiền hoặc trừ lượt voucher lần nữa.
- Deadline được kiểm tra khi xử lý webhook sau khi đã lấy khóa. Tiền đến đúng/sau deadline, hoặc webhook tới muộn sau khi sân được giải phóng, **không** phục hồi booking dù thời gian giao dịch provider ghi trước deadline. Lưu `LATE_PAYMENT` để nhân viên đối soát/hoàn tiền thủ công. Đây là chính sách bảo vệ slot đã có thể được đặt lại.
- Sai tiền, sai link, attempt bị vô hiệu do đổi giá/voucher, voucher hết lượt hoặc đơn đã đóng đều được lưu để đối soát. Tiền hợp lệ từ đúng link được ghi vào `ReceivedAmount` dù không xác nhận được booking. Không dùng `Payment.Amount` hay `Booking.TotalAmount` để suy ra thực thu trong trường hợp này.
- Khi đối soát, đọc `PayOSWebhookEvents` cùng `Payment.ReconciliationReason`, `ReceivedAmount`, `IsDemo` và `OrderCode`. Lịch sử event vẫn được giữ nếu một phản hồi thất bại trước đó được theo sau bằng thanh toán hợp lệ. Không có chức năng hoàn tiền payOS tự động; hoàn mock hiện có vẫn chỉ áp dụng cho payment mock.
- Doanh thu thật dùng `context.Payments.RealRevenueAmountAsync()` hoặc filter `RealRevenue()` rồi cộng `ReceivedAmount`: chỉ SUCCESS, loại `IsMock`, `IsDemo`, và giao dịch chưa đối soát. Dashboard admin hiện vẫn dùng `mock-data`; chưa phải báo cáo tài chính từ DB.

## Kiểm thử

```powershell
dotnet test backend/SportHub.API.Tests/SportHub.API.Tests.csproj
cd frontend/sporthub-user
npm run build
npm test
```

`PayOSPaymentTests` kiểm tra SDK xác minh chữ ký thật (không gọi mạng), success thường/demo, sai tiền/link/kết quả, webhook lặp/concurrent, reference lặp, khoản chuyển thêm, hết hạn/sweep, sát deadline, ownership/revision, quota voucher, reload/retry và rào cấu hình demo. Test giao diện thanh toán kiểm tra số tiền, khôi phục QR, polling, lỗi mạng, hết hạn và không xác nhận từ redirect.

Để kiểm tra end-to-end thật: cấu hình kênh, migration và webhook như trên, tạo đơn demo tổng 195.000đ, xác nhận `Payment.Amount=2000`, tự chuyển tiền, rồi đối chiếu SUCCESS/CONFIRMED, `ReceivedAmount=2000`, `IsDemo=true` và doanh thu thật không tăng. Audit chạy thực tế nằm trong `docs/audits` và để ngoài commit.

Tài liệu chính thức: https://payos.vn/docs/sdks/back-end/net/ · https://payos.vn/docs/api/ · https://payos.vn/docs/du-lieu-tra-ve/webhook/ · https://payos.vn/docs/moi-truong-test/
