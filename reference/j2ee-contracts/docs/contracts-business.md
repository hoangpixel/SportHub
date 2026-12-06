# Hợp đồng: điều khoản, hạn mức và tra cứu

Migration V18 bổ sung điều khoản gói, phiên bản, SHA-256 và hạn mức cơ sở/Staff. Hợp đồng mới lưu bản chụp điều khoản, hạn mức, thời điểm Owner chấp nhận và mức phí đã có. Khi Admin sửa nội dung điều khoản phải đổi phiên bản; thay đổi gói không sửa hợp đồng đã ký. API đăng ký kiểm tra cả hash điều khoản và hash lựa chọn (giá, tiền tệ, chu kỳ, hạn mức), tránh chấp nhận thông tin cũ.

Hợp đồng cũ không được gán giả thời điểm chấp nhận hay nội dung đã ký. Hạn mức NULL nghĩa là không giới hạn theo hành vi cũ; 0 nghĩa là không được tạo cơ sở/nhận thêm Staff. Admin có thể đặt hạn mức cho các gói dùng cho đăng ký mới.

Hạn mức cơ sở đếm tất cả cơ sở đang thuộc Owner, gồm cơ sở tạm ngưng. Kiểm tra khi tạo cơ sở hoặc chuyển chủ sở hữu, bao gồm thao tác Admin. Các hợp đồng chưa kết thúc có hạn mức hữu hạn được bảo vệ cả khi chờ duyệt. Khi chưa có hợp đồng gói, Admin vẫn có thể chuẩn bị cơ sở cho Owner; khi Owner đăng ký hoặc Admin duyệt, hệ thống kiểm tra số lượng hiện có.

Hạn mức Staff đếm hợp đồng đã ký ACTIVE/SCHEDULED cùng thời điểm, không giữ chỗ cho lời mời chưa ký. Dùng khoảng thời gian [bắt đầu, kết thúc); hai hợp đồng nối tiếp không chiếm hai chỗ. Kiểm tra khi Staff chấp nhận, Owner kích hoạt hoặc bộ chạy tự động kích hoạt. Khóa hàng Owner để hai yêu cầu đồng thời không vượt hạn mức.

Bộ chạy Staff hoạt động mặc định mỗi 30 giây (`CONTRACT_SCHEDULER_ENABLED`, `CONTRACT_SCHEDULER_DELAY_MS`). Chỉ kích hoạt hợp đồng SCHEDULED đã ký, đã đến ngày bắt đầu, tài khoản Staff hoạt động, Owner còn quyền vận hành, không trùng hợp đồng và còn hạn mức. Thiếu quyền/hạn mức thì giữ chờ, thử lại ở vòng sau. Hết hạn thì kết thúc và thu hồi phân công; không xóa lịch sử hay lương.

Trang Hợp đồng có tìm kiếm, lọc và phân trang 10 bản ghi trên dữ liệu đã tải. Chi tiết hợp đồng hiển thị thời hạn, thời điểm ký/duyệt, bản điều khoản đã ký, hạn mức, kỳ hóa đơn và thông tin đối soát hiện có. Form mời Staff chọn tài khoản theo tên. Staff có quyền hỗ trợ mặc định với khách đã đặt sân tại cơ sở đang được phân công theo hợp đồng có hiệu lực. Truy cập vẫn tuân theo quyền hỗ trợ của tài khoản.

Không thay đổi API ghi nhận thanh toán, chứng từ, hoàn tiền hoặc quy trình đối soát. Phần chi tiết chỉ đọc thông tin xác nhận đã tồn tại.
