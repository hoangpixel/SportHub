# Local configuration và credential owner actions

`appsettings.json` không chứa database connection credential, Azure key hoặc JWT signing key. Runtime và EF design-time tools dùng ASP.NET configuration providers hiện có; thiếu/blank `ConnectionStrings:DefaultConnection` làm fail trước startup/EF use. Không còn fallback sang một database/user mặc định.

## Thiết lập local

Dùng **Manage User Secrets** của IDE cho project `backend/SportHub.API/SportHub.API` (project đã có UserSecretsId), hoặc cấu hình process environment qua secret manager được owner cho phép. File user-secrets nằm ngoài repository. Không copy credential từ Git history; lấy credential hợp lệ từ owner qua kênh quản lý bí mật.

Tên cấu hình cần dùng:

| ASP.NET configuration | Environment variable |
| --- | --- |
| `ConnectionStrings:DefaultConnection` | `ConnectionStrings__DefaultConnection` |
| `Jwt:Key` | `Jwt__Key` |
| `Jwt:Issuer` | `Jwt__Issuer` |
| `Jwt:Audience` | `Jwt__Audience` |
| `AzureStorage:ConnectionString` | `AzureStorage__ConnectionString` |
| `AzureStorage:ContainerName` | `AzureStorage__ContainerName` |

Không chạy lệnh dump/list secrets vào logs, không chụp màn hình hoặc commit giá trị. Tài liệu này không yêu cầu chỉnh user-secrets, environment toàn máy, rotate hoặc thử credential trong phiên remediation.

`.env` local hiện hữu chỉ hỗ trợ whitelist Azure/JWT; **không đọc database connection**. Không thêm password DB vào file đó. `.env.example` chỉ chứa placeholders. Priority từ thấp đến cao: optional local dotenv defaults → appsettings JSON → environment-specific JSON → Development user-secrets → process environment → command-line providers. Explicit blank của provider ưu tiên cao vẫn thắng; blank database connection bị từ chối. Runtime và design-time cùng validation, không thêm secret loader mới.

Loader đọc `.env` nếu file có trong content root; không có guard Development-only. Không triển khai file đó như một cách mở feature hoặc thay secret store. File `.env` bị ignore và cấm copy/publish; bin/obj/dist, dumps, `.local-database` và browser storage/evidence không được commit. Config feature/TTL không nằm trong whitelist dotenv. Giữ production finalization/scheduler Disabled.

## Owner-action matrix

| Material | Code hiện tại | External action/status |
| --- | --- | --- |
| Database password/connection trong history | Đã bỏ khỏi tracked defaults; không copy sang file khác | **NOT_VERIFIED**: owner đánh giá validity/scope, quyết định rotate/revoke nếu còn dùng, xác nhận connection/account/least privilege ngoài phạm vi này |
| Historical JWT signing material | JSON không chứa key; standard providers giữ quyền ưu tiên | **NOT_VERIFIED**: owner xác định effective deployment signing keys, rotation/revocation và ảnh hưởng token/session; không suy ra key runtime giống history |
| Historical Azure AccountKey | JSON không chứa key | **OWNER_CONFIRMED_ROTATED/REVOKED**, chưa có độc lập kiểm chứng; không gọi Azure để thử key |
| Git history / prior publication | Không rewrite trong remediation | Owner/security quyết định incident record, history disposition, coordination với collaborators và release approval; xóa current value không xóa history |

A01 chỉ đóng hoàn toàn sau khi owner/security xác minh hoặc chấp nhận disposition cần thiết. Unit tests với synthetic values không xác minh validity/rotation của credential thật.

## E2E registry v2

Ownership dùng API/controlled-insert receipts và validated natural keys của service-generated children, không dùng baseline difference hoặc prefix để nhận ownership. Rank creation cung cấp `X-SportHub-Rank-Created`; worker transition report cung cấp AuditId/Version. Registry chỉ nhận acknowledge mới, không coi Already* là một creation mới.

`baseline-content.json` ghi PKs + deterministic content hashes/schema hash, không raw row values. `scenario-registry.json` v2 ghi creation operation, identity hash/columns và required owned parents. Giữ cả hai nếu bị ngắt; không đổi sang legacy `fixtures.json` hoặc dùng recovery source-write cũ để replay registry mới.

Cleanup chỉ exact target `localhost:3306/sporthub_rs_e2e_phase143b`, TCP, có effective-database guard. SERIALIZABLE transaction khóa rows/ranges, kiểm PKs/FKs và schema/triggers; foreign reference hoặc thiếu provenance chặn trước DELETE. Delete theo dependency order, exact PK (kể cả composite), rollback toàn bộ khi lỗi. Foreign unrelated rows được giữ nguyên và `DatabaseRestoredToBaseline=false`; không báo Verified đầy đủ. Baseline IDs/content và foreign preservation báo riêng với protected database comparisons.

Không tự tiếp quản row chưa có receipt sau timeout/response loss. Nếu không chứng minh được identity hoặc foreign row tham chiếu fixture, giữ registry và chờ owner duyệt recovery. Không tự xóa foreign dependencies, disable FK checks, reset AUTO_INCREMENT, DROP/TRUNCATE hoặc giả content preservation. Database owner/malicious direct SQL và deployment least privilege vẫn cần review riêng.

Registry v2/lock behavior cần một lượt MySQL integration được **ủy quyền mới** trước sử dụng thật. Phiên remediation chỉ build/offline tests; không có cleanup hoặc startup DB thật.
