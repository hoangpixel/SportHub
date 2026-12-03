# Nghiệm thu Live Booking/Payment .NET — 03/12/2026

**Đạt luồng thanh toán Live bằng payOS.** Người dùng tự chuyển khoản4.000đ qua QR, webhook giao dịch thực tế trảHTTP200 và đi qua bước xác thực chữ ký của SDKpayOS2.1.1. GET APIpayOS chính thức xác nhận PAID, amountPaid4000, amountRemaining0; orderCode/linkID/transaction reference/số tiền khớp event và payment trong database.

Booking chuyển CONFIRMED, Payment chuyển SUCCESS, IsMock=false, IsDemo=false, không có lý do đối soát bất thường. Customer API trả receipt xác nhận. User trực tiếp xác nhận frontend tự chuyển sang thành công mà không reload. Công cụ browser không được phép đọc cửa sổ vì không xác minh được URL; kết luận UI dựa trên quan sát của user và API, không phải screenshot do agent chụp.

Doanh thu mới4.000đ được phân bổ đúng Owner/Venue/Court từ snapshot. Hai allocation của hai khung giờ, mỗi dòng2.000đ, thuộc cùng một payment. Chỉ một payment SUCCESS, một event xác nhận và một transaction/reference từ provider; ReceivedAmount4000, không ghi nhận hai lần. Owner khác không thấy payment này và không được cộng thêm doanh thu. Doanh thu payOS lịch sử chưa có snapshot được Admin xem riêng.

Không tự tạo callback thành công cho live order hoặc ép DB để xác nhận. Ca replay được kiểm chứng bằng fixtures cô lập trước đó; không tuyên bố đã yêu cầu provider replay giao dịch Live. Không chuyển thêm tiền, chi/hoàn tiền, sửa nghiệp vụ Huy/J2EE hoặc triển khai thêm chức năng.

## Kiểm tra và bàn giao

- Kế thừa regression đã đạt:1.995 backend passed/21 skipped;855 frontend regression passed và các test bổ sung payment/report đã đạt. Không chạy lại toàn bộ test trong lần đối soát Live.
- Source Booking chỉ dùng payOS; không còn mock-result hoặc dịch vụ/route/DI vận hành SePay/BankHub. Giữ migration đã áp dụng và mapping/entity lịch sử để bảo toàn dữ liệu, không xóa migration/schema lịch sử.
- Đã review diff, cấu hình mẫu và file dự kiến commit; không đưa credentials thật, JWT, mật khẩu tài khoản demo, STK/chủ tài khoản, backup hoặc raw payload vào Git. Thông tin giao dịch định danh đã được lược khỏi bản audit chia sẻ này.
- Bằng chứng chi tiết và tài liệu kiểm kê commit giữ local trong thư mục được ignore; không commit file danh sách cá nhân, log hoặc artifact. Chưa stage/commit/push/merge.
- Hướng dẫn cấu hình biến môi trường, migrate database, webhook và tunnel: [PAYOS_SETUP.md](../PAYOS_SETUP.md).

Đây là nghiệm thu một giao dịch Live cho demo có kiểm soát, không phải chứng nhận triển khai thu hộ thương mại hoặc kết luận mọi tình huống đều đã chạy bằng tiền thật.
