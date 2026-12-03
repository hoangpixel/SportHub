# Setup thanh toán Booking bằng payOS

SportHub dùng **một kênh payOS, một tài khoản ngân hàng chung cho demo đồ án**. Owner/Staff không cần liên kết ngân hàng. Doanh thu phân bổ theo Owner/Venue/Court là số ghi nhận của booking, không phải số dư rút tiền hay khoản đã chi cho Owner. Không có ví, chia tiền hoặc chi hộ.

## 1. Kênh và credentials

Dùng lại kênh đã có tại <https://my.payos.vn/>. Nếu chưa có, đăng ký payOS, liên kết ngân hàng được hỗ trợ và tạo kênh thanh toán theo <https://payos.vn/docs/>. Trong thông tin kênh, lấy **Client ID, API Key, Checksum Key**. Không tạo lại kênh hiện có hoặc gửi khóa vào chat.

Chỉ điền một lần trong `backend/SportHub.API/SportHub.API/.env` (file đã được Git ignore):

```dotenv
Payment__PayOS__Enabled="true"
Payment__PayOS__ClientId="YOUR_CLIENT_ID"
Payment__PayOS__ApiKey="YOUR_API_KEY"
Payment__PayOS__ChecksumKey="YOUR_CHECKSUM_KEY"
Payment__PayOS__FrontendUrl="http://localhost:5173"
```

Mẫu nằm ở `.env.example` cùng thư mục. Backend tự đọc `.env` khi chạy **Development** thông thường. Biến môi trường tiến trình và command line có độ ưu tiên cao hơn; kiểm tra và bỏ override cũ nếu kết quả khác mong đợi. User Secrets cũ cũng cần được kiểm tra khi bàn giao; máy thực hiện đã chuẩn hóa bộ khóa payOS vào `.env`, giữ bản sao riêng ngoài Git. Không dùng tên biến rút gọn `PAYOS_API_KEY`, không đưa khóa vào biến `VITE_*`.

Đặt `Payment__PayOS__Enabled="false"` để tắt thanh toán online; phần còn lại của ứng dụng vẫn hoạt động. Thiếu một trong ba khóa cũng làm payOS không sẵn sàng, không thay bằng thanh toán giả. Sau khi đổi `.env`, khởi động lại backend. Môi trường ngoài Development dùng biến môi trường tương ứng; không tự đọc bộ khóa payOS từ `.env` Development.

## 2. Database và chạy local

Dùng database local thông thường của nhóm, **không dùng fixture provider cũ**. Migration thêm phân bổ và ghi chú là `AddPaymentRevenueAttribution`: chỉ tạo `PaymentAllocations`, `PaymentReviewNotes`; không backfill quyền sở hữu lịch sử theo chủ sân hiện tại. Backup trước khi chạy migration trên bản DB local của mình. Không chạy lệnh này trên DB thành viên khác.

PowerShell từ thư mục repo:

```powershell
dotnet ef database update --project backend/SportHub.API/SportHub.API
dotnet run --project backend/SportHub.API/SportHub.API
```

Terminal khác:

```powershell
cd frontend/sporthub-user
npm run dev
```

Profile HTTP mặc định: API `http://localhost:5170`, frontend `http://localhost:5173`. `.env` trên máy đã có credentials hợp lệ; không cần nhập lại. Không chạy hai API trên cùng cổng. Frontend phải gọi API5170; bỏ override `VITE_API_BASE_URL` của phiên fixture cũ nếu có.

## 3. Webhook và tunnel miễn phí

Endpoint duy nhất: `POST /api/payments/payos/webhook`. Chỉ webhook được SDK payOS **2.1.1** xác thực mới có thể xác nhận thanh toán. Return/cancel URL từ trình duyệt không xác nhận thanh toán.

Chạy proxy giới hạn đúng một route:

```powershell
node tools/payos-webhook-proxy.mjs
```

Mở terminal khác, dùng Cloudflare Tunnel miễn phí:

```powershell
cloudflared tunnel --url http://127.0.0.1:5109 --no-autoupdate
```

Nếu chưa có `cloudflared`, tải bản Windows từ trang chính thức Cloudflare. Không cần VPS, domain hay gói trả phí. Proxy chỉ nghe loopback, mặc định chuyển webhook tới API5170; các route khác trả404. Có thể đổi bằng `PAYOS_PROXY_PORT`, `PAYOS_PROXY_TARGET` trước khi chạy. Không tunnel thẳng toàn bộ API hoặc database.

Lấy hostname HTTPS mà tunnel vừa in rồi ghép `/api/payments/payos/webhook`. Không hardcode hostname tạm trong source. Giữ cả API, proxy và tunnel chạy.

**Kênh dùng chung chỉ có một webhook hoạt động.** Trước khi thay URL, kiểm tra đúng kênh trong dashboard và thống nhất người đang dùng callback; lưu lại URL cũ. API chính thức `confirm-webhook` cập nhật cấu hình, không phải API chỉ đọc. Script không tự chạy khi khởi động ứng dụng.

Sau khi xác nhận kênh thuộc phiên demo của mình và không ghi đè callback đồng đội:

```powershell
.\tools\payos-channel.ps1 -WebhookUrl "https://YOUR-TUNNEL/api/payments/payos/webhook" -ChannelOwnershipConfirmed
```

Script dùng credentials từ backend `.env`, gọi `POST https://api-merchant.payos.vn/confirm-webhook`, chỉ in URL/kết quả đã lọc, không in khóa hoặc thông tin ngân hàng. payOS gửi webhook kiểm tra có chữ ký; mã đơn kiểm tra không tồn tại chỉ được lưu làm sự kiện `UNKNOWN_ORDER`, không tạo booking thành công. Đổi hostname thì chạy xác nhận lại sau khi kiểm tra quyền dùng chung kênh. Không thay cấu hình kênh của thành viên khác.

## 4. Kiểm tra và demo

1. Customer đăng nhập, chọn sân/khung giờ tương lai, kiểm tra giá/voucher và tạo booking. Backend tính tiền, giữ chỗ và tạo mã riêng.
2. Mở `/payment?bookingId=<ID>`. Trang tự tạo QR payOS và lưu/reuse cùng payment link khi refresh. QR của mọi Owner được tạo bằng cùng kênh; mỗi payment có `orderCode`, số tiền và hạn riêng. Với VietQR Pro, payOS có thể cấp **tài khoản ảo riêng theo đơn**, nên STK trong hai QR khác nhau vẫn cùng tài khoản ngân hàng đã liên kết. Dùng nguyên QR từ API payOS, không tự thay STK hoặc tự dựng lại QR. Xem [FAQ chính thức](https://payos.vn/docs/cau-hoi-thuong-gap/).
3. Kiểm tra link bằng API chính thức, không chuyển tiền:

   ```powershell
   .\tools\payos-channel.ps1 -OrderCode 123456789012345
   ```

4. Chủ tài khoản tự quyết định thực hiện giao dịch thật để demo, đúng QR/số tiền trong hạn giữ chỗ. payOS dùng API thật; các link đã tạo không phải môi trường ngân hàng Sandbox riêng. Người bàn giao không tự chuyển tiền/OTP.
5. Giữ trang thanh toán mở: frontend đọc backend mỗi3giây và tự chuyển sang đã thanh toán/xác nhận sau webhook hợp lệ; không cần reload. Chỉ mở return URL có `status=PAID` sẽ không xác nhận.
6. Vào `/admin/payments`: Admin xem phạm vi toàn hệ thống và ghi chú đối soát; Owner chỉ thấy phân bổ của mình; Staff chỉ thấy venue được phân công theo permission/contract hiện có. Có thể gọi `GET /api/payments?ownerId=...&venueId=...&courtId=...`; bộ lọc chỉ thu hẹp quyền hiện có.

Doanh thu chỉ lấy payment payOS `SUCCESS`, không mock/demo và không có vấn đề đối soát. Mỗi payment lưu snapshot Owner/Venue/Court và phân bổ số tiền sau voucher; đổi chủ sân không chuyển doanh thu cũ sang chủ mới. payOS lịch sử chưa có snapshot được Admin xem riêng là chưa phân bổ, không đoán chủ cũ theo dữ liệu hiện tại.

Webhook trùng không thu hai lần. Sai tiền/link/mã, giao dịch muộn, booking đã hủy/hết hạn được giữ để đối soát, không mở lại booking. Không chuyển thêm tiền khi giao dịch cần đối soát. Hoàn tiền chưa có bằng chứng thực tế sẽ không được đánh dấu đã hoàn; API không hoàn tiền giả.

## 5. Lỗi thường gặp

| Hiện tượng | Cách xử lý |
|---|---|
| Thanh toán online chưa cấu hình | Kiểm tra Enabled/ba khóa `.env`, override tiến trình, rồi restart API. |
| Tạo QR502 hoặc mất phản hồi | Kiểm tra mạng và quyền kênh; thử lại cùng booking để reuse order, không tạo booking liên tục. |
| Tunnel502 / không có log proxy | Kiểm tra tunnel→5109, proxy→5170 và ba tiến trình đang chạy; lấy URL mới nếu tunnel đổi. |
| Probe chữ ký sai trả400 | Đúng: SDK từ chối. Không dùng probe sai chữ ký để xác nhận payOS gửi thành công. |
| payOS PAID nhưng UI còn chờ | Kiểm tra webhook cấu hình đúng kênh/URL, log API, booking/payment/orderCode, hạn giữ chỗ và đối soát; return URL không cập nhật DB. |
| Link hết hạn / tiền đến muộn | Không dùng lại QR; Admin đối soát. Không tự mở lại sân. |
| Không thấy giao dịch trước đây của Owner | Payment cũ chưa có snapshot không được gán theo chủ hiện tại; Admin kiểm tra phần lịch sử chưa phân bổ. |

Tài liệu chính thức: [.NET SDK](https://payos.vn/docs/sdks/back-end/net/), [API và confirm-webhook](https://payos.vn/docs/api/), [dữ liệu webhook](https://payos.vn/docs/du-lieu-tra-ve/webhook/), [môi trường kiểm thử](https://payos.vn/docs/moi-truong-test/).
