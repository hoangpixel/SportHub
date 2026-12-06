# Đối soát phí nền tảng qua SePay

1. Liên kết tài khoản MB Bank cá nhân dùng để nhận phí trong [SePay](https://docs.sepay.vn/ket-noi-mb-api.html).
2. Trong SportHub, Admin duyệt hợp đồng mở **Hợp đồng → Tài khoản nhận tiền**, chọn **MB Bank** và lưu cùng số tài khoản.
3. Khi chạy Development, đặt `Payment__PlatformSePay__AccountNumber` và `Payment__PlatformSePay__WebhookSecret` trong file `.env` riêng của API, hoặc dùng `Payment:PlatformSePay:AccountNumber` và `Payment:PlatformSePay:WebhookSecret` trong .NET User Secrets. Khi triển khai, dùng hai biến môi trường cùng tên với khóa `.env`. Khởi động lại API sau khi lưu.
4. Trong SePay, [tạo webhook](https://docs.sepay.vn/tich-hop-webhooks.html) cho đúng tài khoản MB nhận phí. Chọn **chỉ tiền vào**, định dạng **JSON**, xác thực **HMAC-SHA256** và đặt cùng Secret Key với SportHub. Nhập URL HTTPS công khai của API với đường dẫn `/api/payments/platform-sepay/webhook`.
5. Owner mở hóa đơn chưa thanh toán và bấm **Thanh toán bằng VietQR** để cấp QR cho hóa đơn. Giữ nguyên nội dung `SHPHI<mã hóa đơn>` và số tiền khi chuyển. Kiểm tra nhật ký webhook SePay và trạng thái hóa đơn trong SportHub.

Nếu thử bằng [SePay Test Mode](https://developer.sepay.vn/en/tien-ich-khac/test-mode/mo-phong-giao-dich), dùng API, DB và Secret Key dành riêng cho môi trường test. Webhook test và live có cùng cấu trúc dữ liệu.

Mỗi bản triển khai hiện cấu hình một tài khoản MB tự động đối soát. Hóa đơn lưu thông tin tài khoản tại lần cấp QR đầu tiên. Nếu QR được tạo trước khi có tính năng này, hãy mở lại nút VietQR trước khi chuyển khoản. Khoản tiền không khớp hoặc chuyển vào tài khoản ngoài cấu hình tiếp tục được Admin đối soát thủ công.
