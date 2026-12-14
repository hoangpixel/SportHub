# Trợ lý AI tiếng Việt của SportHub

Trợ lý Development dùng React → ASP.NET Core → Gemini API qua Google AI Studio. Ba điểm vào là **Hỏi SportHub** dưới mục Câu hỏi thường gặp, **Tìm bằng AI** trên trang Đặt sân và **Tìm bằng AI** trên Open Play.

## Chạy trên Windows

Chuẩn bị database Development, .NET và Node theo [README](../../README.md#development-dotenv). Đặt cấu hình riêng của trợ lý trong `backend/SportHub.API/SportHub.API/.env`.

```ini
Ai__Enabled=true
Ai__Provider=Gemini
Ai__Gemini__ApiKey=
Ai__Gemini__Model=gemini-3.5-flash-lite
Ai__TimeoutSeconds=60
Ai__RequestsPerMinute=12
```

Điền key Google AI Studio vào biến `Ai__Gemini__ApiKey` chỉ trong file `.env` đã được Git bỏ qua. Giữ model đã cấu hình nếu API của project vẫn chấp nhận model đó. Model mẫu `gemini-3.5-flash-lite` hỗ trợ Structured Outputs và có Free Tier. Quota thực tế phụ thuộc project. [Danh sách model](https://ai.google.dev/gemini-api/docs/models) · [Bảng giá](https://ai.google.dev/gemini-api/docs/pricing)

Từ thư mục gốc của SportHub, chạy lệnh sau trong PowerShell.

```powershell
.\scripts\start-local.ps1
```

Lệnh tự mở API ở `5170` và frontend ở `5173`. Nếu frontend chưa có thư viện, chạy `npm.cmd ci` trong `frontend/sporthub-user` một lần.

Mở [SportHub](http://localhost:5173) khi terminal báo sẵn sàng. Giữ terminal mở trong lúc dùng và nhấn `Ctrl+C` để dừng các tiến trình do lệnh này mở. Khi một dịch vụ đã chạy, lệnh dùng lại tiến trình và cấu hình của nó. Log của các tiến trình mới nằm trong `.tmp/sporthub-local/5170`.

Dùng `-ApiPort` và `-FrontendPort` để chạy một bộ dịch vụ riêng trên cổng khác.

### Chạy từng dịch vụ

1. Từ thư mục gốc, chạy API.

   ```powershell
   Set-Location .\backend\SportHub.API\SportHub.API
   $env:DOTNET_ENVIRONMENT = 'Development'
   $env:ASPNETCORE_ENVIRONMENT = 'Development'
   dotnet run --launch-profile http
   ```

2. Trong terminal khác, từ thư mục gốc, chạy React và mở [http://localhost:5173](http://localhost:5173).

   ```powershell
   Set-Location .\frontend\sporthub-user
   npm ci
   npm run dev
   ```

### Câu hỏi thử

- **FAQ** trên trang chủ. “Tôi muốn tham gia giải đấu” trả hướng dẫn nộp hồ sơ và đường dẫn đến Giải đấu. “Làm sao để hoàn tiền?” hướng dẫn lấy mã đặt sân và gửi yêu cầu qua **Liên hệ hỗ trợ**. “Kiểm tra giúp mình hoàn tiền đơn đặt sân ABC12345” dẫn tới hỗ trợ để đối soát.
- **Đặt sân** tại `/venues`. “Tìm sân cầu lông ở Gò Vấp ngày mai, dưới 200 nghìn một giờ”. Khi muốn thay đổi điều kiện, sửa câu tìm và gửi lại. Nếu trợ lý hỏi đơn vị ngân sách, nhập câu trả lời vào chính ô tìm.
- **Open Play** tại `/open-play`. “Tìm kèo bóng đá ở Tân Bình tối mai còn ít nhất hai chỗ”. Ngày và khu vực có thể thay đổi tùy dữ liệu development.

Đổi `Ai__Gemini__Model` hoặc đặt `Ai__Enabled=false` rồi khởi động lại API. `Ai__TimeoutSeconds` cho phép cấu hình từ 1 đến 300 giây. Khi cần dùng tích hợp cũ, chọn `Ai__Provider=Ollama` cùng `Ai__BaseUrl` và `Ai__Model` của Ollama. Lệnh chạy chung chỉ tự mở Ollama khi provider này được chọn.

Với Gemini, `AI_AUTH_FAILED` báo lỗi key hoặc quyền truy cập, `AI_FREE_TIER_UNAVAILABLE` báo Google từ chối Free Tier của project, `AI_MODEL_MISSING` báo model không khả dụng và `AI_PROVIDER_RATE_LIMIT` báo giới hạn từ Google. `AI_RATE_LIMIT` là giới hạn gửi câu hỏi của SportHub. Khi tìm bằng AI gặp lỗi, người dùng vẫn có thể dùng bộ lọc thường. [Các lỗi cấu hình Gemini](https://ai.google.dev/gemini-api/docs/troubleshooting#project-unavailable)

## API và dữ liệu

| API | Nội dung |
| --- | --- |
| `GET /api/assistant/status` | Trả về `enabled` theo cấu hình. |
| `POST /api/assistant/faq` | Nhận `question` và `conversationId` nếu là câu tiếp nối. Trả câu trả lời, nguồn và hành động nếu có. |
| `POST /api/assistant/search` | Nhận `scope` là `venue` hoặc `openPlay`, kèm `question` và `conversationId` nếu có. Trả lời ngắn kèm thẻ kết quả hoặc một câu hỏi làm rõ. |

- FAQ dùng [các mục trên trang chủ](../../frontend/sporthub-user/src/content/home-faq.json) và [kho hướng dẫn các luồng SportHub](../../frontend/sporthub-user/src/content/assistant-knowledge.json). Câu hỏi khớp một mục hướng dẫn rõ ràng được trả lời từ nội dung đã duyệt. Với cách hỏi còn lại, Gemini chỉ nhận câu hỏi, mã chủ đề và các đoạn hướng dẫn liên quan để chọn nguồn. Khi nhận diện được thông tin cá nhân hoặc yêu cầu tra cứu giao dịch cụ thể, FAQ hướng người dùng đến hỗ trợ trước khi gọi model. Khi Gemini lỗi, API FAQ dùng hướng dẫn đã xác định chắc chắn hoặc hiện nút hỗ trợ.
- Khi thêm hướng dẫn, dùng một mục cho mỗi nhu cầu riêng, bổ sung các cách người dùng có thể hỏi, và trỏ tới màn hình SportHub đã đối chiếu. Câu trả lời hướng dẫn cách tự kiểm tra trạng thái hiện tại của giải, lượt đặt hoặc tài khoản. Trường hợp cần đối soát cụ thể có nút liên hệ hỗ trợ.
- API nhận câu một dòng tối đa 400 ký tự và gọi Gemini `generateContent` với JSON schema. Key chỉ được gửi từ backend qua header `x-goog-api-key` tới máy chủ Gemini. Backend kiểm tra cấu trúc và điều kiện trước khi truy vấn SportHub. Khi tìm bằng AI gặp lỗi, giao diện hiển thị thông báo bằng tiếng Việt.
- Điều kiện tìm được xử lý ở backend. Ngữ cảnh có hiệu lực 10 phút trong cùng khu vực trợ lý. Câu như “đổi sang Phú Nhuận, còn lại giữ nguyên” giữ các điều kiện trước đó. Một câu tìm mới bắt đầu lượt tìm riêng.
- API trả JSON hoàn chỉnh. React hiển thị văn bản dần theo cụm ký tự và có nút **Hiện ngay**. Khi hệ điều hành bật chế độ giảm chuyển động, React hiển thị toàn bộ ngay. Nút **Dừng** hủy yêu cầu đang chờ.
- Ngày và giờ tra cứu dùng giờ Việt Nam. Đặt sân tra trong 7 ngày kể từ hôm nay theo lịch chọn sân hiện có. Giá là VND thực tế của khung đã xác minh. Mức theo giờ quy đổi theo độ dài khung. Với ngân sách cả buổi, hệ thống đối chiếu tổng giá của các khung liền nhau nếu có giờ bắt đầu và kết thúc cụ thể, hoặc gợi ý một khung đặt được khi chưa có thời lượng cụ thể.
- Open Play tra kèo còn mở với số chỗ tối thiểu theo yêu cầu. Khi lọc ngân sách mỗi người, kết quả cần có mức phí mỗi người đã công bố. Tìm theo ngày cụ thể hỗ trợ tối đa 90 ngày kể từ hôm nay.
- Một lượt hiển thị tối đa 8 thẻ. Với giờ trống, hệ thống kiểm tra tối đa 40 sân. Với Open Play, hệ thống kiểm tra tối đa 400 kèo trong các trang phù hợp. Nếu chưa kiểm tra hết, giao diện báo để người dùng có thể thu hẹp bộ lọc.
- Trợ lý đọc lịch và giá. Đặt sân và tham gia kèo tiếp tục qua luồng kiểm tra và xác nhận sẵn có của SportHub.

## Kiểm thử

Từ repository root, chạy build và bộ kiểm thử backend.

```powershell
dotnet build SportHub.sln -c Release
dotnet test .\backend\SportHub.API.Tests\SportHub.API.Tests.csproj -c Release
git diff --check
```

Từ `frontend/sporthub-user`, chạy `npm test` và `npm run build`. Trên máy ít RAM, có thể giới hạn số tiến trình test Node.

```powershell
node --import ./tests/helpers/render-component.mjs --test --test-concurrency=3 tests/*.test.mjs
```

Sau khi chạy API và frontend, thử ba câu mẫu. Dùng mô phỏng để kiểm tra timeout, `429` và phản hồi sai cấu trúc. Hỏi SportHub vẫn trả hướng dẫn có sẵn và các bộ lọc thường của Đặt sân, Open Play vẫn dùng được.
