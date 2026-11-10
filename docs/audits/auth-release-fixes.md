# Khắc phục sau Release Readiness Review

Ngày 2026-11-09. Đã đọc toàn bộ `release-readiness-review.md`, đối chiếu source hiện tại và lưu baseline trước khi sửa. Báo cáo review cũ được giữ nguyên như bằng chứng lịch sử; bảng dưới đây là trạng thái sau đợt khắc phục này.

## Thay đổi và bằng chứng

| File | Sửa đổi trong đợt này | Bằng chứng |
| --- | --- | --- |
| `frontend/sporthub-user/src/services/authService.js` | Logout vẫn xóa accessToken/user và về login; nhận callback optional trước redirect. Xóa session đồng bộ trước khi chờ callback; finally vẫn redirect nếu callback lỗi. Caller logout không truyền argument giữ hành vi cũ. | Test default logout, callback pending, callback lỗi; kiểm tra request tiếp theo không có Authorization cũ. |
| `frontend/sporthub-user/src/user/pages/change-password.jsx` | Sau API thành công dùng authService.logout; thông báo thành công/yêu cầu đăng nhập lại, rồi về `/login`. Không chờ đóng thông báo mới xóa token. Lỗi API không tự xóa phiên còn hợp lệ. | Chạy submit handler thực của component với mock state/notification/API; token bị xóa trước khi thông báo đóng; failure/confirmation mismatch không logout. |
| `frontend/sporthub-user/src/components/auth/ProtectedRoute.jsx` | Dùng helper isAuthenticated thay vì chỉ kiểm tra có token; giữ replace redirect và `state.from`. | SSR với router thật: missing/malformed/expired/missing-expiry/future-nbf/literal-null/undefined không render child; valid token vẫn render. Kiểm tra Navigate props tới login và giữ location. |
| `frontend/sporthub-user/tests/auth-session.test.mjs` | 14 regression tests mới, dùng Node test/Vite/React đã có. Test component thực, không trích handler từ source hoặc thêm package test. | 14/14 pass; cùng 6 authz tests cũ thành 20/20. |
| `frontend/sporthub-user/package.json` | Thêm `npm test` chạy toàn bộ `tests/*.test.mjs`. Không đổi dependency/lockfile. | `npm.cmd test` exit 0. |

Kiểm tra token phía frontend dùng helper có sẵn: decode/expiry/nbf là kiểm tra UI; chữ ký/quyền hiện hành vẫn do API xác minh. Không tuyên bố client có thể xác thực chữ ký JWT hoặc hủy request đã gửi trước khi logout.

## Kết quả chạy thực tế

| Nhóm | Đã chạy | Kết quả / giới hạn |
| --- | --- | --- |
| Frontend tests | `npm.cmd test` | **20 Pass, 0 Fail, 0 Skipped**. Gồm 14 ca mới và 6 ca cũ. Test state/router/handler/service, chưa browser E2E. |
| Frontend build | `npm.cmd run build` | Exit 0; Vite build thành công. Còn warning bundle >500KB; Node test còn warning package thiếu type module. |
| Default official restore | `dotnet restore SportHub.sln` | Exit 1, bị từ chối đọc `%APPDATA%/NuGet/NuGet.Config`. |
| Official restore với obj riêng | Official NuGet config + `OfficialReview.props` chỉ tách đường dẫn obj | Exit 1, NU1801/NU1101/NU1900: không tải service index/vulnerability data từ nuget.org; cache thiếu Swagger 10.3.0. Không kết luận package không tồn tại trên NuGet. |
| Official Release build | `dotnet build SportHub.sln --configuration Release --no-restore` với obj riêng ở trên | Exit 1, 2 errors từ dependency chưa restore. **Chưa Pass Release**; không kết luận source không compile với dependency đúng. |
| Backend regression | Chạy lại `tests/SportHub.ModuleTests/bin/Debug/net10.0/SportHub.ModuleTests.dll` với MySQL riêng | **98 Pass, 0 Fail, 0 Skipped**. Dùng binary đã build trước với Swagger 10.2.3; không restore/build bằng offline override trong đợt này và không dùng kết quả này để đóng R01. Backend source không đổi trong đợt này. |
| Migration preflight | Chạy nguyên `tests/preflight-role-name.sql` qua MySqlDataReader trên fixture riêng | **4 Pass, 0 Fail, 0 Skipped**, chi tiết bên dưới. |
| Whitespace/baseline | `git diff --check`, so SHA256 với baseline trước sửa | Không lỗi whitespace. Chỉ các file liệt kê ở trên và báo cáo mới này thay đổi; các thay đổi người dùng có trước được giữ nguyên. |

Lần đầu bộ test mới bị lỗi do Vite externalize module trước test adapter; đã sửa adapter test, sau đó chạy lại đầy đủ 20 ca thành công. Không có lỗi ứng dụng được che bằng skip hoặc xóa assertion. Các ca R04 kiểm tra trong lúc notification còn pending để phát hiện việc sử dụng lại token, không chỉ kiểm tra sau redirect.

Chưa chạy browser E2E, Azure thật, clean official Release backend tests, upgrade/backup/restore trên dữ liệu nhóm. `dotnet test` không discover console runner; 98 ca ở đây được chạy bằng lệnh `dotnet <runner.dll>`, không lấy exit code trống của `dotnet test` làm bằng chứng pass.

## Trạng thái R01–R05

| Blocker | Trạng thái hiện tại | Điều kiện còn lại |
| --- | --- | --- |
| R01 — official dependency/build | **BLOCKED bởi môi trường, chưa hoàn thành** | Máy/CI có NuGet.Config truy cập được và kết nối NuGet; restore obj sạch đúng Swagger 10.3.0, build Release, kiểm tra assets/dependency audit, test đúng Release DLL. Không đổi package version. |
| R02 — migration upgrade | **Đã kiểm tra/preflight fixture; còn deployment gate** | Chưa có bản sao dữ liệu nhóm để chứng minh upgrade an toàn. Cần backup/rehearsal/preflight dữ liệu thật và recovery như quy trình dưới đây. Migration cũ/mới không bị chỉnh sửa. |
| R03 — Support permission rollout | **NEEDS_DECISION của nhóm** | Đã đối chiếu seeder hiện tại/cached Support branch, đề xuất rollout bên dưới; không sửa/gán quyền trong module Support. |
| R04 — password session | **Đã sửa và có test** | Session bị xóa trước thông báo, yêu cầu đăng nhập lại, redirect login. Bổ sung browser smoke trên môi trường tích hợp khi có thể. |
| R05 — protected route | **Đã sửa và có test** | Token thiếu/lỗi/hết hạn không render trang được bảo vệ; redirect login giữ destination. Client vẫn phụ thuộc API để xác thực chữ ký/quyền. |

## Preflight và quy trình migration an toàn

Migration `20261109150352_EnforceUniqueRoleName` vẫn chỉ thu hẹp `Roles.Name` longtext → varchar(50), tạo `IX_Roles_Name` unique; designer/snapshot không đổi trong đợt này. Không sửa migration lịch sử, không chạy `database update` lên DB dùng chung.

Preflight chạy trên MySQL riêng bind loopback, cổng ngẫu nhiên; mỗi fixture có database `sporthub_preflight_<GUID>`, bảng Roles mô phỏng cột longtext trước migration, collation utf8mb4_0900_ai_ci. Probe thực thi nguyên file SQL trong repo và kiểm tra row count không đổi:

| Fixture | Kết quả SELECT tên dài | Kết quả SELECT nhóm trùng | Kết luận |
| --- | --- | --- | --- |
| USER, ADMIN | 0 | 0 | Hợp lệ theo hai query hiện có. |
| ADMIN, admin | 0 | 1 | Phát hiện collision theo collation case-insensitive. |
| Một tên 60 ký tự | 1 | 0 | Phát hiện oversized name trước ALTER. |
| DUP, DUP, một tên 60 ký tự | 1 | 1 | Phát hiện đồng thời hai loại lỗi. |

Đây là fixture cột Role.Name, không phải bản sao đầy đủ dữ liệu nhóm hoặc bằng chứng đã upgrade DB nhóm. Kết quả nâng cấp/partial DDL/truncation của vòng review trước vẫn có giá trị lịch sử; không apply migration vào fixture lỗi trong đợt này. Các DB fixture do probe tự tạo được drop sau kiểm thử; server thử nghiệm được shutdown. MySQL80 hiện hữu không bị dừng hay sửa dữ liệu.

Quy trình đề xuất trước deploy:

1. Ghi lại DB/server version, migration history, schema Roles.Name/index, charset/collation, SQL mode, row counts và counts UserRoles/RolePermissions. Xác minh đúng database và baseline tích hợp của nhóm.
2. Tạo backup có consistency theo engine/FK và lịch bảo trì; kiểm tra restore thành công vào database riêng. Bản backup chưa thử restore không đủ để đóng gate.
3. Trên bản sao, chạy nguyên preflight SQL, thêm kiểm tra whitespace/blank/trailing spaces và collision theo collation đích thực tế. Nếu có tên dài/trùng, dừng; nhóm quyết định rename/merge và association mapping có audit. Không tự cắt tên/xóa dữ liệu.
4. Bật strict SQL mode ở connection migration; serialize migration runner, chặn role writes trong cửa sổ nâng cấp. Strict mode không thay thế preflight.
5. Rehearsal migration trên bản sao; đo thời gian khóa bảng, kiểm tra index unique và history được ghi, dữ liệu/grants/associations được bảo toàn; smoke login/admin/role CRUD. Chạy lại preflight và kiểm tra model sau khi hợp nhất feature branches.
6. Chỉ apply DB nhóm sau khi nhóm xác nhận dữ liệu/rehearsal/backup và có recovery owner. Đợt này không thực hiện bước đó.
7. Nếu thất bại, dừng rollout và xác minh trạng thái thực tế trước retry: ALTER có thể đã commit nhưng CREATE INDEX/history chưa xong. Không blindly rollback/retry hoặc tự chèn migration history. Nếu đã mất tên do truncation, Down không phục hồi; restore backup đã kiểm chứng hoặc dùng phương án sửa được nhóm duyệt, rồi preflight lại.

## Đề xuất permission rollout cho Support — chưa thực thi

RoleSeeder trả IDs role mới; PermissionSeeder chỉ cấp default cho IDs này, giữ nguyên quyền quản trị đã sửa trên role cũ. Giữ hành vi này trong đợt khắc phục để tránh tự cấp lại quyền đã bị thu hồi.

Cached Support branch `2789450` chuyển sang permissions granular; role cũ sẽ không tự nhận chúng. USER defaults trong cached branch chưa có CREATE_CONVERSATION dù endpoint tạo conversation yêu cầu quyền đó. Chưa xác nhận remote mới nhất; không sửa code/permissions của thành viên khác.

Đề nghị nhóm thống nhất rồi triển khai bằng migration dữ liệu hoặc script admin một lần có version, transaction và khả năng chạy lặp an toàn:

- Chốt ma trận role → permission mới, gồm CREATE_CONVERSATION cho vai trò nào, quyền xem/gửi/assign/update và cách xử lý custom roles. Không suy ra OWNER/STAFF được mọi quyền chỉ từ tên role.
- Chốt tên contract hiện có, gồm `UPDATE_CONVESATION_STATUS` trong cached branch; nếu sửa chính tả phải đồng bộ policy/constants/frontend/dữ liệu, không tự đổi một phía.
- Lập dry-run chỉ đọc liệt kê grants thiếu theo ma trận đã duyệt. Chỉ thêm cặp RoleId/PermissionId chưa tồn tại; không reset toàn bộ grants, không tự áp default mới lên custom role hoặc khôi phục quyền cũ đã bị admin thu hồi.
- Thực hiện schema/catalog/grant rollout theo thứ tự trước khi enable endpoints policy mới, serialize seed. Kiểm tra role hiện hữu/fresh/customized, thiếu quyền trả 403, token cũ nhận quyền DB hiện hành đúng thiết kế. Recovery chỉ gỡ grants do chính đợt rollout thêm, không gỡ chỉnh sửa admin sau đó.

Các bước này là đề xuất, chưa có ma trận được nhóm duyệt và chưa được apply. R03 vì vậy chưa được đánh dấu hoàn thành.

## Diff và đánh giá PR

[Diff chỉ các sửa đổi của vòng này](../../.local-database/auth-followup-20261109/followup.patch), so với snapshot working tree ngay trước task, gồm cả file mới. [Gói bàn giao](../../.local-database/auth-followup-20261109/auth-release-fixes.zip) có patch, source mới sửa, log thực tế, nguồn probe và manifest hashes. Patch không gộp lại các sửa đổi backend/frontend của vòng audit trước hoặc tài liệu người dùng có trước.

R04/R05 đủ bằng chứng tự động để reviewer xem phần fix. **Toàn bộ thay đổi hiện tại vẫn chưa ready-to-merge/release vì R01; R02 là gate triển khai DB và R03 là gate tích hợp Support.** Có thể tạo Draft PR ghi rõ ba điều kiện này, chưa commit/push/merge tự động. Không sửa các P2 ngoài ưu tiên được yêu cầu: custom-role navigation, tối ưu query, test runner Release path, Azure/full decoder/GC và seed nhiều instance; các mục cần quyết định nghiệp vụ trước vẫn giữ NEEDS_DECISION.
