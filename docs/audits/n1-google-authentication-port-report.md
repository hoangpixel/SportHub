# SportHub .NET N1 Google Login và Account Link

Ngày 23/11/2026, Asia/Bangkok. N1 đã có implementation backend/React, migration source và targeted offline tests; **migration chưa áp dụng, chưa nghiệm thu bằng Google thật hoặc MySQL thật**.

Checkout giữ nguyên branch `develop`, HEAD `7e23dcf36ed5bf9beffa0585e9f6fa7498e22a47`; khác SHA N0 `7b7a624a0d274737fb223c2d3563617ebd032a74` được cung cấp. Không checkout/reset/merge/rebase. Các untracked docs/scripts và handoff cũ được giữ nguyên.

## Contract và implementation

| API | Request | Success | Lỗi có chủ đích |
|---|---|---|---|
| `POST /api/auth/google` | `{ "idToken": "<GOOGLE_ID_TOKEN>" }` | 200, `LoginResponse` .NET hiện có: accessToken/userId/username/email/avatarUrl/roles/permissions | 400 validation; 401 GOOGLE_TOKEN_INVALID/ACCOUNT_UNAVAILABLE; 409 GOOGLE_EMAIL_CONFLICT/GOOGLE_IDENTITY_CONFLICT; 503 GOOGLE_AUTH_NOT_CONFIGURED/GOOGLE_AUTH_UNAVAILABLE |
| `POST /api/auth/google/link` | Bearer JWT SportHub + `{ "idToken": "<GOOGLE_ID_TOKEN>", "currentPassword": "<CURRENT_SPORTHUB_PASSWORD>" }` | 204; retry cùng link vẫn reauthenticate và trả 204 | 401 missing/invalid bearer hoặc account không ACTIVE; 403 GOOGLE_LINK_PASSWORD_INVALID; 409 GOOGLE_IDENTITY_CONFLICT; 400/401 provider/503 như trên |
| `GET /api/users/me` | Bearer SportHub hiện có | Thêm `hasPassword`, `googleLinked`; không xuất provider subject/password/hash | Quyền/private subject giữ nguyên |

Google request DTO chỉ nhận ID token (tối đa 10000 ký tự) và currentPassword của link (tối đa 200). Không nhận email, userId, roles hoặc profile do client tự khai. Google JWT không được dùng trực tiếp làm SportHub bearer.

`GoogleTokenVerifier` dùng Microsoft IdentityModel đã có trong dependency graph của JwtBearer, không thêm package. Backend lấy signing keys qua fixed HTTPS Google OIDC discovery/JWKS với cache của ConfigurationManager; token không được gửi tới tokeninfo hoặc provider endpoint. Validation buộc RSA SHA256 signature, issuer Google được phép, exact audience từ cấu hình, expiration chưa hết hạn, subject không rỗng, issued-at không quá 5 phút phía tương lai và `email_verified=true` với email hợp lệ. Google/JWKS không khả dụng hoặc chưa cấu hình đều fail-closed. Không log token/password/claims hoặc trả underlying exception cho client.

Nguồn kỹ thuật: [Google server-side ID token verification](https://developers.google.com/identity/gsi/web/guides/verify-google-id-token) và [Microsoft OIDC configuration retriever](https://learn.microsoft.com/en-us/dotnet/api/microsoft.identitymodel.protocols.openidconnect.openidconnectconfigurationretriever). Implementation: `Services/GoogleTokenVerifier.cs`, `Program.cs`.

Identity đã có được tìm bằng `GOOGLE + ProviderSubject`, không bằng email có thể thay đổi. Account phải ACTIVE. JWT được phát bởi `JwtHelper` và `LoginResponse` factory chung với password login, giữ roles/permissions hiện tại. Identity mới có email trùng trả 409, không tự link. Email mới tạo user Google-only `PasswordHash=null`, username ngẫu nhiên, profile từ claims đã xác minh và duy nhất role USER hiện hữu; không tạo password giả hoặc cấp ADMIN/OWNER/STAFF/season grants.

`GoogleAuthService` xác minh provider trước transaction ghi; new-user graph (user/profile/USER/provider) lưu trong một transaction READ COMMITTED. Link xác thực password trước provider work rồi kiểm tra lại account/password sau khi lock Users row FOR UPDATE. Unique constraints phân xử concurrent create/link giữa các users; duplicate key trả conflict, rollback qua transaction disposal, không retry/merge ngầm. Liên kết cùng identity/user là idempotent, identity đã thuộc user khác hoặc user có Google khác bị từ chối. Không có unlink.

`JwtHelper.CredentialVersion` giữ byte-for-byte HMAC từ password hash cho account cũ. Google-only dùng HMAC có domain separator và gắn UserId/provider subject; không HMAC chuỗi rỗng dùng chung. `UserRepository` nạp provider cùng account; `CurrentAccountJwtEvents` vẫn kiểm tra current ACTIVE account, credential_version và rehydrate DB grants. Account không có password và không có Google credential hợp lệ bị từ chối. Google-only password login/change-password bị chặn an toàn; first-password/OTP nằm ngoài N1.

React dùng GIS button trên panel đăng nhập/đăng ký hiện hữu và phần link nhỏ trong Profile. Chỉ một panel Google được mount cùng lúc; same-flight callbacks bị chặn, không auto retry ghi. Google token/currentPassword không được lưu localStorage; chỉ SportHub JWT/session theo authService cũ được lưu. Link không thay session, roles hay profile. Axios phân biệt 401 `GOOGLE_TOKEN_INVALID` ở đúng Google endpoints với invalid SportHub bearer: lỗi provider giữ session; account/JWT failure vẫn clear/redirect như cũ.

## Đối chiếu J2EE tại SHA chỉ định

Reference repository `hoangpixel/SportHub-J2EE`, branch được owner chỉ định `feat/email-notifications`, pinned SHA `26a40040e9e27210f871f6f282d5b99b8da542d9`. Đã đọc trực tiếp GoogleAuthController/GoogleAuthService/GoogleTokenVerifier/UserAuthProvider/User/SecurityConfig, request DTOs/provider repository, GoogleSignIn/GoogleAccountLink và targeted verifier/service/integration/schema tests tại SHA này.

Nguồn chính: [GoogleAuthService.java](https://github.com/hoangpixel/SportHub-J2EE/blob/26a40040e9e27210f871f6f282d5b99b8da542d9/sporthub-api/src/main/java/com/sporthub/service/GoogleAuthService.java), [GoogleTokenVerifier.java](https://github.com/hoangpixel/SportHub-J2EE/blob/26a40040e9e27210f871f6f282d5b99b8da542d9/sporthub-api/src/main/java/com/sporthub/security/GoogleTokenVerifier.java), [UserAuthProvider.java](https://github.com/hoangpixel/SportHub-J2EE/blob/26a40040e9e27210f871f6f282d5b99b8da542d9/sporthub-api/src/main/java/com/sporthub/entity/UserAuthProvider.java).

Các khác biệt có chủ đích để giữ hệ thống .NET và scope owner:

- Giữ JWT/permission representation .NET, không copy bigint credential_version hoặc Spring ROLE_ prefix. Dùng IdentityModel sẵn có thay thư viện Google Java.
- Giữ physical naming/ID int và email limit 150 của .NET; provider limits 20/255 và hai unique directions tương đương J2EE.
- Không port startup auto-ALTER từ `GoogleAuthSchemaCompatibility`: schema .NET chỉ là EF migration chờ review, không tự chạy DDL/startup repair.
- Không copy Flyway/Hibernate DDL, password hashes, IDs hoặc Google fixture data từ Java.
- J2EE có avatar sync khi login/link; N1 .NET giữ nguyên profile của account đã tồn tại theo yêu cầu owner. Chỉ profile account mới nhận name/picture đã xác minh; picture phải HTTPS, Google image host đúng, không userinfo/fragment/port lạ và không bị truncate thành URL hỏng.
- Các test J2EE thiết lập password đầu tiên không được chuyển vào N1; không triển khai N2–N5, reset OTP, SMTP, Support hoặc Rank/Elo/Seasons.

## Schema delta cần owner duyệt

Migration [20261123082459_AddGoogleAuthentication.cs](../../backend/SportHub.API/SportHub.API/Migrations/20261123082459_AddGoogleAuthentication.cs) có bốn operations trong Up:

1. `Users.PasswordHash varchar(255) NOT NULL` → nullable; không thay type/length, không update/re-hash/xóa dữ liệu cũ, không default password rỗng.
2. Tạo `UserAuthProviders`: Id int identity, UserId int, Provider varchar(20), ProviderSubject varchar(255), CreatedAt datetime(6); FK tới Users, delete RESTRICT.
3. Unique `(Provider, ProviderSubject)`; provider/subject collation `utf8mb4_bin` để không gộp định danh khác case.
4. Unique `(UserId, Provider)` để một user chỉ có một Google identity.

Designer và ModelSnapshot đi kèm. Down chủ động throws NotSupportedException vì tự drop provider hoặc ép password NOT NULL/default rỗng sẽ làm mất identity/passwordless semantics. Nếu cần rollback sau khi có Google users, phải có forward recovery plan được review riêng.

Migration được scaffold bằng design-time factory `--offline-schema`: dùng cấu hình synthetic riêng, không đọc appsettings/.env/User Secrets, không mở connection. Chỉ metadata/model tests được thực thi. **Không chạy database update, SQL, migration history query hoặc seeder.** Schema thực tế/grants/in-flight writers chưa được xác minh.

Deploy/start phiên bản source mới cần migration đã được owner review và áp dụng: UserRepository nay đọc provider table trong auth/account requests. Không coi code mới tương thích runtime với DB chưa có bảng mới. Không khởi động backend trong lượt N1 này; startup hiện có có thể seed demo accounts theo cấu hình riêng nên owner phải chủ động kiểm soát chế độ đó khi nghiệm thu.

## Cấu hình và nghiệm thu chờ owner

- Backend: `GoogleAuth__Enabled=true`, `GoogleAuth__ClientId=<WEB_CLIENT_ID>`. Loader chỉ bổ sung hai key này; `GoogleAuth__ClientSecret` không dùng trong ID-token flow và vẫn không được load.
- Frontend: `VITE_GOOGLE_CLIENT_ID=<SAME_WEB_CLIENT_ID>` là public client ID, không phải secret; restart dev server hoặc rebuild sau khi cấu hình. Không đặt client secret vào Vite.
- `.env.example` chỉ được cập nhật mô tả N1 và tên key được hỗ trợ. Tệp `.env` thật và User Secrets không được mở/đọc/chỉnh. Giá trị thực, OAuth origins/consent screen và network Google hiện tại chưa được xác minh.
- Owner review migration/schema thực tế, backup và cửa sổ triển khai trước khi áp dụng bằng quy trình riêng. N1 này dừng ở source chuẩn bị, không thực thi bước đó.
- Sau khi migration được duyệt/áp dụng và cấu hình đúng: Swagger kiểm tra Google login trả JWT .NET; login bằng identity có sẵn; email trùng 409 rồi password-login→Profile→link; wrong password403, anonymous401, banned account không login. Browser kiểm tra GIS origin/consent/popup và link status; không cung cấp ID token/password thật trong chat/log/report.
- Test concurrent requests/unique-key arbitration/rollback/locking trên MySQL và live GIS còn **NEEDS VERIFICATION**. InMemory tests không được coi là bằng chứng real DB concurrency.

## Kết quả build và targeted tests

| Check đã chạy | Kết quả |
|---|---|
| Backend Release build `dotnet build ...SportHub.API.csproj -c Release --no-restore` | PASS, 0 warning/0 error |
| Backend tests GoogleTokenVerifierTests, GoogleAuthenticationTests, GoogleAuthSchemaTests + targeted migration chain/model snapshot | PASS 37, 0 fail, 0 skip |
| Frontend `node --test tests/google-auth.test.mjs tests/auth-session.test.mjs tests/authz.test.mjs` | PASS 33, 0 fail, 0 skip |
| Frontend `npm.cmd run build` | PASS |
| `git diff --check` | PASS |

RSA verifier tests sử dụng signing keys giả và IdentityModel thực; không Google token thật, không network. Service/JWT tests dùng EF InMemory; schema tests dựng MySQL provider metadata nhưng connection luôn closed. Bao gồm forged/unsigned/malformed/wrong issuer/audience/expired/unverified/missing-subject tokens, disabled/missing config, email conflict, Google identity của user khác, replacement conflict, locked users, anonymous link, wrong password, Google-only no password, password registration/login/change/JWT invalidation và không nâng role. Frontend kiểm tra DTO/session, error code an toàn, duplicate callbacks, unmount, missing config và phân biệt provider401/bearer401.

Test output có warning có sẵn về package module type/Vite HMR port và JSDOM không thực hiện navigation; các runner vẫn exit 0. Hai existing demo test files chỉ thêm Assert.NotNull trước VerifyHashedPassword để biên dịch sạch khi PasswordHash nullable; **không chạy demo tests hoặc demo seeders**.

Không thêm dependencies, không truy cập MySQL/SMTP/Gmail, không đổi Rank/Elo/Seasons/Support, không stage/commit/push/reset/stash/clean. N1 dừng tại implementation và migration review; chưa áp dụng schema thật.

## Danh sách file thay đổi

Danh sách dưới đây chỉ gồm file N1; các tệp untracked kế thừa không thuộc change set.

- S?a: [backend/SportHub.API.Tests/DatabaseMigrationTests.cs](../../backend/SportHub.API.Tests/DatabaseMigrationTests.cs)
- S?a: [backend/SportHub.API.Tests/DevelopmentDemo2026Tests.cs](../../backend/SportHub.API.Tests/DevelopmentDemo2026Tests.cs)
- S?a: [backend/SportHub.API.Tests/DevelopmentDemoAccountsTests.cs](../../backend/SportHub.API.Tests/DevelopmentDemoAccountsTests.cs)
- S?a: [backend/SportHub.API/SportHub.API/.env.example](../../backend/SportHub.API/SportHub.API/.env.example)
- S?a: [backend/SportHub.API/SportHub.API/Controllers/AuthController.cs](../../backend/SportHub.API/SportHub.API/Controllers/AuthController.cs)
- S?a: [backend/SportHub.API/SportHub.API/DTOs/User/UserMeResponse.cs](../../backend/SportHub.API/SportHub.API/DTOs/User/UserMeResponse.cs)
- S?a: [backend/SportHub.API/SportHub.API/Data/AppDbContext.cs](../../backend/SportHub.API/SportHub.API/Data/AppDbContext.cs)
- S?a: [backend/SportHub.API/SportHub.API/Entities/User.cs](../../backend/SportHub.API/SportHub.API/Entities/User.cs)
- S?a: [backend/SportHub.API/SportHub.API/Helpers/CurrentAccountJwtEvents.cs](../../backend/SportHub.API/SportHub.API/Helpers/CurrentAccountJwtEvents.cs)
- S?a: [backend/SportHub.API/SportHub.API/Helpers/JwtHelper.cs](../../backend/SportHub.API/SportHub.API/Helpers/JwtHelper.cs)
- S?a: [backend/SportHub.API/SportHub.API/Helpers/LocalDotEnvConfiguration.cs](../../backend/SportHub.API/SportHub.API/Helpers/LocalDotEnvConfiguration.cs)
- S?a: [backend/SportHub.API/SportHub.API/Migrations/AppDbContextModelSnapshot.cs](../../backend/SportHub.API/SportHub.API/Migrations/AppDbContextModelSnapshot.cs)
- S?a: [backend/SportHub.API/SportHub.API/Program.cs](../../backend/SportHub.API/SportHub.API/Program.cs)
- S?a: [backend/SportHub.API/SportHub.API/Repositories/UserRepository.cs](../../backend/SportHub.API/SportHub.API/Repositories/UserRepository.cs)
- S?a: [backend/SportHub.API/SportHub.API/Services/AuthService.cs](../../backend/SportHub.API/SportHub.API/Services/AuthService.cs)
- S?a: [backend/SportHub.API/SportHub.API/Services/UserService.cs](../../backend/SportHub.API/SportHub.API/Services/UserService.cs)
- S?a: [frontend/sporthub-user/src/config/axiosClient.js](../../frontend/sporthub-user/src/config/axiosClient.js)
- S?a: [frontend/sporthub-user/src/services/authService.js](../../frontend/sporthub-user/src/services/authService.js)
- S?a: [frontend/sporthub-user/src/user/components/ModernAuthSlider.jsx](../../frontend/sporthub-user/src/user/components/ModernAuthSlider.jsx)
- S?a: [frontend/sporthub-user/src/user/pages/profile.jsx](../../frontend/sporthub-user/src/user/pages/profile.jsx)
- T?o: [backend/SportHub.API.Tests/GoogleAuthSchemaTests.cs](../../backend/SportHub.API.Tests/GoogleAuthSchemaTests.cs)
- T?o: [backend/SportHub.API.Tests/GoogleAuthenticationTests.cs](../../backend/SportHub.API.Tests/GoogleAuthenticationTests.cs)
- T?o: [backend/SportHub.API.Tests/GoogleTokenVerifierTests.cs](../../backend/SportHub.API.Tests/GoogleTokenVerifierTests.cs)
- T?o: [backend/SportHub.API/SportHub.API/DTOs/Auth/GoogleAuthRequests.cs](../../backend/SportHub.API/SportHub.API/DTOs/Auth/GoogleAuthRequests.cs)
- T?o: [backend/SportHub.API/SportHub.API/Data/Configurations/UserAuthProviderConfiguration.cs](../../backend/SportHub.API/SportHub.API/Data/Configurations/UserAuthProviderConfiguration.cs)
- T?o: [backend/SportHub.API/SportHub.API/Entities/UserAuthProvider.cs](../../backend/SportHub.API/SportHub.API/Entities/UserAuthProvider.cs)
- T?o: [backend/SportHub.API/SportHub.API/Exceptions/GoogleAuthException.cs](../../backend/SportHub.API/SportHub.API/Exceptions/GoogleAuthException.cs)
- T?o: [backend/SportHub.API/SportHub.API/Migrations/20261123082459_AddGoogleAuthentication.Designer.cs](../../backend/SportHub.API/SportHub.API/Migrations/20261123082459_AddGoogleAuthentication.Designer.cs)
- T?o: [backend/SportHub.API/SportHub.API/Migrations/20261123082459_AddGoogleAuthentication.cs](../../backend/SportHub.API/SportHub.API/Migrations/20261123082459_AddGoogleAuthentication.cs)
- T?o: [backend/SportHub.API/SportHub.API/Services/GoogleAuthService.cs](../../backend/SportHub.API/SportHub.API/Services/GoogleAuthService.cs)
- T?o: [backend/SportHub.API/SportHub.API/Services/GoogleTokenVerifier.cs](../../backend/SportHub.API/SportHub.API/Services/GoogleTokenVerifier.cs)
- T?o: [backend/SportHub.API/SportHub.API/Services/Interfaces/IGoogleTokenVerifier.cs](../../backend/SportHub.API/SportHub.API/Services/Interfaces/IGoogleTokenVerifier.cs)
- T?o: [docs/audits/n1-google-authentication-port-report.md](../../docs/audits/n1-google-authentication-port-report.md)
- T?o: [frontend/sporthub-user/src/components/auth/GoogleAccountLink.jsx](../../frontend/sporthub-user/src/components/auth/GoogleAccountLink.jsx)
- T?o: [frontend/sporthub-user/src/components/auth/GoogleSignIn.jsx](../../frontend/sporthub-user/src/components/auth/GoogleSignIn.jsx)
- T?o: [frontend/sporthub-user/src/services/google-identity.js](../../frontend/sporthub-user/src/services/google-identity.js)
- T?o: [frontend/sporthub-user/tests/google-auth.test.mjs](../../frontend/sporthub-user/tests/google-auth.test.mjs)
