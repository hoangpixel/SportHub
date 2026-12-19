# Chọn vị trí cơ sở

`POST /api/owner/venues/geocode` nhận `{street, ward, district, city}` từ owner/admin có quyền xem cơ sở. Query nối các phần khác rỗng theo thứ tự `street, ward, district, city, Vietnam`. API trả `{location:null}` khi không tìm được ứng viên. Các kết quả có `latitude`, `longitude`, `displayName`, `matchLevel`, `provider`, `canSave`.

- `exact`: Mapbox khớp toàn bộ số nhà/hẻm, tên đường, khu vực và metadata đạt yêu cầu. Kết quả vẫn cần người dùng xác nhận trước khi lưu.
- `address-suggestion`: Khớp số nhà/hẻm và đường nhưng thiếu dữ liệu để xác nhận. Kết quả Photon có mức cao nhất là mức này.
- `street` và `area`: Chỉ dùng để đưa camera tới đường hoặc khu vực. Người dùng chọn ghim trên bản đồ.

Backend gửi một truy vấn đầy đủ tới Mapbox. Khi kết quả rỗng hoặc gần đúng, nếu bật Photon, backend thử thêm một truy vấn đầy đủ qua Photon. SportHub chưa có bảng ánh xạ tên hành chính cũ/mới đã xác minh. Có thể tắt Photon bằng `VenueGeocoding__PhotonEnabled=false` hoặc đặt máy chủ Photon HTTPS bằng `VenueGeocoding__BaseUrl`.

## Token và lưu kết quả

- Backend đọc `MAPBOX_ACCESS_TOKEN` hoặc `Mapbox__AccessToken` tương thích với cấu hình cũ. `VENUE_GEOCODING_BASE_URL` mặc định là `https://api.mapbox.com`. Frontend chỉ dùng `VITE_MAPBOX_ACCESS_TOKEN` của bản đồ Mapbox GL JS.
- Mặc định Mapbox dùng chế độ temporary. Ứng dụng chỉ xem trước kết quả temporary và không cache hoặc áp dụng trực tiếp tọa độ đó vào hồ sơ. Người dùng có thể tự đặt ghim.
- Chỉ đặt `Mapbox__PermanentGeocoding=true` sau khi xác nhận tài khoản đủ điều kiện dùng [Permanent Geocoding](https://docs.mapbox.com/api/search/geocoding/#storing-geocoding-results). Khi đó API gửi `permanent=true` và cho phép xác nhận điểm khớp chính xác. Chỉ kết quả Mapbox được phép lưu mới được cache tọa độ. Kết quả rỗng được cache 10 giây.

Backend gộp truy vấn đang chạy theo bộ trường đã trim và giới hạn từng provider. Khi người gọi cuối cùng hủy, yêu cầu HTTP đang chạy bị hủy. Deadline là 8 giây mỗi HTTP request và 18 giây cho toàn lượt. API phân biệt `429` (kèm `Retry-After` và nguồn `internal`, `mapbox` hoặc `photon`), `503` khi upstream lỗi hoặc timeout và `200` rỗng. Khi upstream trả `429`, lượt tra cứu không tiếp tục sang provider khác.

Frontend debounce 650 ms, hủy lượt cũ và kiểm tra phiên bản trước khi áp dụng kết quả. Khi sửa địa chỉ, form bỏ tọa độ đã xác nhận khỏi payload mới và giữ ghim đó làm lựa chọn dùng lại. Chọn **Dùng lại ghim cũ** và **Xác nhận vị trí** mới đưa ghim cũ vào payload. Chọn ghim tay vẫn hoạt động khi tra cứu chậm, bị giới hạn hoặc rỗng.
