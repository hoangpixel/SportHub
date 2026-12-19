# SportHub-J2EE — ĐẶC TẢ HỢP ĐỒNG, THANH TOÁN VÀ PHÂN QUYỀN THEO OWNER

**Phiên bản:** v0.2 — 26/11/2026  
**Dành cho:** nhóm BA/DB/Backend/Frontend/QA  
**Trạng thái:** **DESIGN APPROVED IN PRINCIPLE / SCHEMA DRAFT** — chỉ chốt chính sách mô hình Staff, **chưa duyệt SQL/migration/triển khai**.  
**Base đối chiếu:** `feat/net-rank-parity@fdf8ce30a5fc4c2c1edded020bc0b106ff804a25`; không thực hiện thay đổi trên branch Rank/Season.

## 0. Quyết định đã chốt từ v0.1

> **MỘT STAFF chỉ được có MỘT hợp đồng Owner ở trạng thái ACTIVE tại một thời điểm, kể cả khi hai Owner khác nhau hoặc cùng một Owner.**  
> **MỘT OWNER** thuê được **N STAFF**; một Staff được phân công **N VENUE thuộc đúng Owner đang thuê**.  
> Staff **có thể có nhiều hợp đồng lịch sử** với Owner cũ và có thể chuyển sang Owner mới sau khi hợp đồng trước kết thúc; không có hai hợp đồng ACTIVE cùng lúc.  
> Tiền lương chưa được trả **không tự cắt quyền**; quyền yêu cầu *hợp đồng hiệu lực + phân công Venue + quyền tác vụ + entitlement Owner phù hợp*.

**Điểm cần thống nhất bổ sung để triển khai v0.2:** một Staff có thể nhận nhiều lời mời `OFFERED` cùng lúc, nhưng không thể chấp nhận/kích hoạt hai hợp đồng có **khoảng thời gian chồng lấn**. Hợp đồng dự kiến tương lai chỉ được duyệt khi không chồng lấn với bất kỳ hợp đồng đã được chấp nhận/đặt lịch/đang hoạt động; hợp đồng nháp/chưa chấp nhận có thể trùng nhau. Đây là quy tắc đề xuất nhằm tránh trùng hiệu lực ở ngày tương lai.

## 1. Những gì đã có trong repo — REUSE, không tạo bảng trùng

| Bảng hiện có | Quan hệ đã xác minh | Cách sử dụng |
|---|---|---|
| `users`, `roles`, `user_roles`, `permissions` | Tài khoản chung | Admin/Owner/Staff cùng dùng `users`; quyền vai trò chỉ là tầng thứ nhất |
| `venues` | `owner_id → users.id` | Tenant boundary cơ sở = Owner từ Venue |
| `courts` | `venue_id → venues.id` | Quyền xem Court, lịch và booking qua Venue |
| `venue_staff_assignments` (V3) | PK `(venue_id,user_id)`, `is_active`, `assigned_at`, `revoked_at` | Tận dụng để phân công Staff đúng Venue; **không tạo bảng assignment song song** |
| `bookings`, `booking_details` (V4) | Booking tổng và các Court được đặt | Có thể có nhiều Owner trong cùng booking; filter scope theo từng detail |
| `support_conversations`, `support_contact_grants` | Quan hệ customer/staff với scope liên quan Venue | Phải rà soát tenant isolation trước khi tái sử dụng |

**Rủi ro hiện trạng:** StaffMatchController đang kiểm tra authority mà chưa chứng minh scoping từng Owner/Venue; `support_contact_grants` UNIQUE `(operator_id,customer_id)` không đại diện cho nhiều scope Venue. Đừng mở quyền Staff Owner dựa trên role toàn cục hiện có.

## 2. ERD logical v0.2

```mermaid
erDiagram
    USERS ||--o{ VENUES : owns
    VENUES ||--o{ COURTS : contains
    PLATFORM_PLANS ||--o{ OWNER_PLATFORM_CONTRACTS : selected_plan
    USERS ||--o{ OWNER_PLATFORM_CONTRACTS : owner_signs
    OWNER_PLATFORM_CONTRACTS ||--o{ PLATFORM_INVOICES : bills
    PLATFORM_INVOICES ||--o{ PLATFORM_PAYMENTS : has_verified_attempts
    USERS ||--o{ OWNER_STAFF_CONTRACTS : owner_hires
    USERS ||--o{ OWNER_STAFF_CONTRACTS : staff_accepts
    OWNER_STAFF_CONTRACTS ||--o{ STAFF_PAYROLL_PERIODS : salary_due
    STAFF_PAYROLL_PERIODS ||--o{ STAFF_SALARY_PAYMENTS : payment_attempts
    OWNER_STAFF_CONTRACTS ||--o{ VENUE_STAFF_ASSIGNMENTS : authorizes_assignment
    USERS ||--o{ VENUE_STAFF_ASSIGNMENTS : staff
    VENUES ||--o{ VENUE_STAFF_ASSIGNMENTS : assigned_to
    BOOKINGS ||--o{ BOOKING_DETAILS : detail
    COURTS ||--o{ BOOKING_DETAILS : booked
```

> Quan hệ `OWNER_STAFF_CONTRACTS → VENUE_STAFF_ASSIGNMENTS` là **quan hệ nghiệp vụ dự kiến**; bảng assignment hiện tại chưa có khóa ngoại tới hợp đồng. Chỉ thêm sau khi có migration/backfill plan được review.

## 3. Logical schema — 7 bảng mới, không gộp hai loại tiền

### A. Owner trả phí nền tảng (Platform/Admin ↔ Owner)

| Tên bảng | Trường cốt lõi | Key/rule |
|---|---|---|
| `platform_plans` | `id`, `code`, `name`, `fee_amount DECIMAL(18,2)`, `billing_cycle` MONTHLY/YEARLY, `currency`, `max_venues`, `max_staff`, `is_active` | `code` UNIQUE, phí/hạn mức không âm; hợp đồng giữ snapshot giá và điều khoản |
| `owner_platform_contracts` | `id`, `owner_user_id`, `plan_id`, `approved_by_admin_id`, `term_start_at`, `term_end_at`, `agreed_fee`, `currency`, `terms_hash`, `owner_accepted_at`, `admin_approved_at`, `status`, `version`, audit timestamps | FK users/plan, `start < end`; không hai entitlement ACTIVE chồng lấn cùng Owner; không cấp quyền chỉ bởi trạng thái hợp đồng nếu kỳ phí chưa xác nhận |
| `platform_invoices` | `id`, `contract_id`, `period_start_at`, `period_end_at`, `amount_due`, `due_at`, `status`, timestamps | FK contract, UNIQUE `(contract_id, period_start_at, period_end_at)`; có thể phát sinh nhiều kỳ |
| `platform_payments` | `id`, `invoice_id`, `amount`, `currency`, `method`, `provider_ref`, `idempotency_key`, `status`, `submitted_at`, `verified_at`, `verified_by`, `evidence_ref` | FK invoice, UNIQUE provider ref/idempotency khi có; chỉ xác nhận `PAID` từ webhook tin cậy hoặc đối soát được cấp quyền |

**Đơn vị tiền nhận:** tài khoản pháp nhân/đơn vị vận hành nền tảng được cấu hình và xác minh, *không mặc định tài khoản Admin cá nhân*. Không lưu số thẻ, credential gateway hoặc dữ liệu ngân hàng nhạy cảm trực tiếp trong bảng business.

### B. Owner trả lương cho Staff

| Tên bảng | Trường cốt lõi | Key/rule |
|---|---|---|
| `owner_staff_contracts` | `id`, `owner_user_id`, `staff_user_id`, `start_at`, `end_at`, `pay_type`, `agreed_rate DECIMAL(18,2)`, `currency`, `terms_hash`, `status`, `owner_signed_at`, `staff_signed_at`, `version`, timestamps; **generated `active_staff_id`** | FK 2 users; owner ≠ staff; `start < end`; `ACTIVE` duy nhất theo `staff_user_id`; hợp đồng SCHEDULED/ACTIVE không được chồng lấn lịch hiệu lực của Staff |
| `staff_payroll_periods` | `id`, `staff_contract_id`, `period_start_at`, `period_end_at`, `gross_amount`, `adjustment_amount`, `net_amount`, `due_at`, `status`, timestamps | FK staff contract, UNIQUE `(staff_contract_id, period_start_at, period_end_at)`, snapshot tiền đã chốt, không tự thay đổi khi gia hạn |
| `staff_salary_payments` | `id`, `payroll_period_id`, `amount`, `method`, `external_ref`, `idempotency_key`, `status`, `paid_at`, `verified_at`, `verified_by`, `evidence_ref` | FK payroll, chống ghi nhận thanh toán trùng, hỗ trợ trả nhiều lần và đối soát |

**Định nghĩa contract ACTIVE:** phải đồng thời thỏa `status='ACTIVE'` **và** `start_at <= now < end_at`; việc hết ngày không được dựa hoàn toàn vào scheduler đổi status. `SUSPENDED`, `ENDED`, `TERMINATED` đều không cấp quyền tác vụ.

**MVP đề nghị:** trả lương `MONTHLY` theo thỏa thuận, kỳ lương nhập/chốt thủ công có audit. `SHIFT` chỉ triển khai khi nhóm có mô hình ca, chấm công, duyệt công và phương pháp tính lương cụ thể; không tự tính lương theo booking.

### C. Reuse/mở rộng bảng phân công Venue hiện có

Bảng hiện hữu: `venue_staff_assignments(venue_id, user_id, is_active, assigned_at, revoked_at)`.

**Đề xuất mở rộng sau review migration:** nullable `staff_contract_id` FK → `owner_staff_contracts.id` (có kế hoạch backfill/review dòng cũ); `assigned_by_user_id`; audit event append-only nếu cần giữ các lần cấp/thu hồi. Các phép cấp mới phải gắn với đúng hợp đồng Owner đang hiệu lực. Không được gán Venue của Owner khác. Không cho đổi Owner của Venue/contract rồi ngầm giữ assignment cũ.

Vì V3 có PK `(venue_id,user_id)`, tái phân công nhiều lần là update trạng thái + audit history, không thể dựa duy nhất vào hàng này để lưu mọi giai đoạn lịch sử. **Không được thêm cột/hủy constraint V3 ngay bây giờ.**

## 4. Bảo đảm “1 Staff chỉ 1 Owner ACTIVE” ở DB + transaction

**Đề xuất MySQL 8 (minh họa thiết kế, KHÔNG PHẢI migration để chạy):**

```sql
-- Concept only. Column/constraint names phải rà soát trong migration review.
active_staff_id BIGINT GENERATED ALWAYS AS
  (CASE WHEN status = 'ACTIVE' THEN staff_user_id ELSE NULL END) VIRTUAL,
UNIQUE KEY uk_owner_staff_one_active (active_staff_id)
```

MySQL UNIQUE cho phép nhiều `NULL`, nên chỉ contract `ACTIVE` có `active_staff_id` để chặn 2 ACTIVE cho cùng một Staff, **kể cả cùng Owner**. Nếu trạng thái `ACTIVE` bị sót sau `end_at`, cần đóng hợp đồng cũ trong giao dịch chuyển đổi trước khi kích hoạt hợp đồng mới; đồng thời mọi API quyền vẫn kiểm tra thời hạn thật.

Quy tắc xử lý tranh chấp và lịch dự kiến:

1. Dùng **transaction DB**, khóa bản ghi `users(id=staff_user_id)` (hoặc khóa roster/staff chuyên dụng thống nhất), sau đó truy vấn lại hợp đồng của Staff đang accepted/scheduled/active; kiểm tra interval overlap kiểu nửa mở `newStart < oldEnd AND oldStart < newEnd` (với `end_at` mở cần định nghĩa riêng). 
2. Reject hai hợp đồng **đã chấp nhận** có khoảng hiệu lực chồng lấn, kể cả hợp đồng tương lai chưa ACTIVE. Được phép nhiều `OFFERED` chưa chấp nhận; accept phải recheck.
3. `ACTIVE` chỉ được tạo sau khi **cả Owner và Staff đã chấp nhận** và đủ thời điểm bắt đầu, Owner hợp lệ. DB unique là **backstop** cho race, không thay thế check overlap/locks.
4. Nếu hai Owner cố kích hoạt đồng thời, một giao dịch thắng, giao dịch còn lại nhận conflict; không dùng blind retry, không cấp quyền trước commit.
5. Hợp đồng lịch sử `ENDED/TERMINATED/CANCELED/EXPIRED` vẫn giữ để đối soát và tính lương, không xóa để cho phép hợp đồng mới.

**Index đề xuất:** `(staff_user_id, status, start_at, end_at)`, `(owner_user_id, status)`, generated unique ACTIVE key, `(staff_contract_id,period_start_at)` payroll. Constraints thật phải được DB owner review MySQL-version cụ thể.

## 5. State machine — Owner/Platform contract và Staff contract

### 5.1 Platform contract và kỳ phí

```mermaid
flowchart TD
  A[Owner chọn gói] --> B[DRAFT]
  B --> C[PENDING_APPROVAL / Owner accepted]
  C --> D{Admin duyệt điều khoản?}
  D -- Không --> R[REJECTED / CANCELED]
  D -- Có --> E[PENDING_PAYMENT / Invoice kỳ đầu]
  E --> F{Tiền đã đối soát?}
  F -- Chưa --> E
  F -- Rồi --> G[ACTIVE + current billing entitlement]
  G --> H{Đến hạn kỳ tiếp?}
  H -- Gia hạn + thanh toán --> G
  H -- Chưa trả --> I[PAST_DUE / SUSPENDED theo chính sách]
  G --> J[EXPIRED / TERMINATED khi hết hợp đồng]
  I --> J
```

Hợp đồng là record điều khoản dài hạn; `platform_invoices` và `platform_payments` xác nhận *từng kỳ thanh toán*. Quyền được đánh giá theo kỳ hiệu lực/entitlement đã đối soát; không sửa paid invoice để “gia hạn”. Tách hạn hợp đồng với hạn quyền vận hành nếu có grace period.

### 5.2 Owner–Staff: OFFERED → ACCEPTED/SCHEDULED → ACTIVE → ENDED

```mermaid
flowchart TD
  A[Owner tạo lời mời] --> B[OFFERED]
  B --> C{Staff chấp nhận?}
  C -- Không --> D[DECLINED / CANCELED]
  C -- Có --> E{Khoảng hiệu lực có chồng hợp đồng khác?}
  E -- Có --> F[409 CONFLICT - không ký/kích hoạt]
  E -- Không --> G[ACCEPTED / SCHEDULED]
  G --> H{Đã đến start_at và không có ACTIVE khác?}
  H -- Chưa --> G
  H -- Có --> I[ACTIVE - 1 Owner]
  I --> J[Owner assign các Venue thuộc mình]
  J --> K[Staff chỉ thao tác trong Venue được cấp]
  I --> L[Chốt payroll kỳ]
  L --> M[Owner thanh toán và đối soát]
  I --> N[ENDED / TERMINATED / SUSPENDED]
  N --> O[Hết quyền thao tác; giữ lịch sử và nghĩa vụ lương]
  O --> P[Staff có thể ký hợp đồng Owner khác]
```

**Quy tắc chuyển Owner:**

- Owner A chấm dứt/hết hạn hợp đồng Staff; phải kiểm tra và xử lý lịch sử công/lương còn nợ độc lập, không xóa dữ liệu.
- Thu hồi hiệu lực mọi `venue_staff_assignments` liên quan hợp đồng A trong cùng thao tác (nếu khả thi) và luôn kiểm tra contract khi đọc để không phụ thuộc cleanup.
- Owner B có thể gửi OFFER trước, nhưng Staff chỉ chuyển sang ACTIVE của B khi hợp đồng A không ACTIVE và không có overlap accepted/scheduled; phải recheck và ghi transaction.
- Chuyển Owner không mang theo quyền Venue, customers, conversations hoặc bảng lương của Owner A. Owner B cấp Venue assignments mới.
- Cấm tự động chuyển Owner chỉ bằng cách đổi `owner_user_id` trên hợp đồng đã ký. Hợp đồng là bản ghi lịch sử bất biến về chủ thể; thay đổi cần hợp đồng mới.

## 6. Scope Staff — cả hợp đồng lẫn Venue, không chỉ role

**Quy tắc server-side tham chiếu:**

```text
canPerformStaffAction(actor, resource, action, now) =
  hasRequiredActionPermission(actor, action)
  AND EXISTS signed OwnerStaffContract
       WHERE staff_user_id = actor.id
         AND owner_user_id = resource.venue.owner_id
         AND status = ACTIVE
         AND start_at <= now < end_at
  AND EXISTS VenueStaffAssignment
       WHERE user_id = actor.id
         AND venue_id = resource.venue.id
         AND is_active = true AND revoked_at IS NULL
         AND assignment contract belongs to same owner/staff
  AND platformEntitlementAllows(resource.venue.owner_id, action, now)
```

**Khi chưa mở rộng assignment bằng `staff_contract_id`:** phải dùng truy vấn kiểm chứng đồng thời `venue.owner_id = contract.owner_user_id`, `assignment.user_id = contract.staff_user_id`; các assignment lịch sử không được coi là hợp lệ nếu chưa được phân công lại/được xác minh. Việc gán cột contract trong migration có chủ đích giúp tránh bị quyền cũ “sống lại” sau khi Staff chuyển Owner rồi quay lại.

Ví dụ quyền:

| Người dùng | Contract | Assignment | Kết quả |
|---|---|---|---|
| Staff X của Owner A | ACTIVE | Venue A1 active | Được thao tác A1 nếu có permission |
| Staff X của Owner A | ACTIVE | Không được cấp Venue A2 | Không có quyền A2 |
| Staff X của Owner A | ACTIVE | Venue B1 thuộc Owner B | Không có quyền B1 |
| Staff X đổi sang Owner B | A ENDED, B ACTIVE | Chưa được B assign | Không có quyền Venue nào |
| Staff X còn nợ lương | ACTIVE | Venue A1 active | Quyền không tự mất vì payroll chưa trả |
| Staff X hết hạn hợp đồng | Status vẫn ACTIVE nhưng `now >= end_at` | Venue vẫn active | Không có quyền; thời hạn được check tại request |

**Khách hàng không phải “sở hữu” của Owner:** Customer vẫn là tài khoản chung; người đó có thể đặt sân từ nhiều Owner. Chỉ hiển thị dữ liệu booking/booking detail liên quan Venue đang được phân quyền, giảm thiểu PII; không để lộ tổng tiền/note hoặc chi tiết của Owner khác trong mixed-owner booking. `support_conversations` phải lọc theo Venue/contract/grant, không xem global support là Owner Staff.

**Bảo vệ ở read lẫn write:** GET list, search, count, export, details, mutate, bulk jobs và WebSocket đều cần scope; không tin owner/staff/venue từ request. 403/404 khi không có quyền tùy policy, tránh lộ sự tồn tại dữ liệu.

## 7. Payroll và payment — tách quyền, nghĩa vụ và chứng từ

- **Platform fee:** Owner → tài khoản nền tảng; `invoice` + `payment` theo kỳ, phải verify rồi mới tạo entitlement. Proof ảnh chuyển khoản không đủ để đánh dấu PAID.
- **Salary:** Owner → Staff; `payroll_period` là nghĩa vụ trả lương, `salary_payment` là từng lần thanh toán. Tiền còn thiếu được giữ công nợ; không sửa salary đã chốt ngoài quy trình adjustment có audit.
- Cả hai loại tiền dùng `DECIMAL`, currency, bất biến khi verified, idempotency keys/provider refs, hạn chế PII. Không gộp chung một `payments` generic để tránh nhầm nghĩa vụ.
- Xác minh người nhận/cấp quyền đối soát theo phạm vi: Admin platform không tự can thiệp dữ liệu lương Owner nếu không có policy rõ; Owner không thể xem payroll của Owner khác; Staff chỉ xem payslip của mình.
- Mọi sản phẩm có thu phí/lương thật cần review nghĩa vụ pháp lý, kế toán, thuế và xử lý dữ liệu cá nhân trước vận hành công khai; phần này là thiết kế phần mềm, không phải xác nhận tính hợp pháp của mẫu hợp đồng.

## 8. API/UI đề xuất (chưa tồn tại trong code)

| Actor | Endpoint gợi ý | Yêu cầu |
|---|---|---|
| Platform Admin | `POST /api/admin/platform-contracts/{id}/approve` | Approve điều khoản và actor audit, không cấp quyền khi chưa trả tiền |
| Owner | `POST /api/owner/platform-contracts`, `GET /api/owner/billing` | Chỉ hợp đồng và invoices của chính mình |
| Owner | `POST /api/owner/staff-contracts` | Mời Staff; có thể có OFFERED song song |
| Staff | `POST /api/staff/contracts/{id}/accept` | Atomic acceptance + overlap check + active uniqueness |
| Owner | `POST /api/owner/staff-contracts/{id}/activate` | Transaction recheck: signatures, time, no active other contract |
| Owner | `POST /api/owner/staff-contracts/{id}/terminate` | Hết quyền ngay, giữ payroll lịch sử |
| Owner | `PUT /api/owner/staff/{staffId}/venues/{venueId}` | Validate Venue owner và ACTIVE Staff contract |
| Staff | `GET /api/staff/venues`, `GET /api/staff/payslips` | Scoped Venue; payslip only own contract |
| Owner | `GET /api/owner/payroll` | Owner-scoped payroll, không lộ Staff của Owner khác |

**Phân quyền:** `ROLE_STAFF`/JWT claim không phải bằng chứng assignment. Đối chiếu DB mới trong transaction của tác vụ và tại mỗi request; không thêm scope tự động vào `Permissions.ALL` khi chưa review role defaults.

## 9. Acceptance matrix bắt buộc cho nhóm QA

| Case | Expected |
|---|---|
| Owner A và B đồng thời activate cùng Staff X | Chính xác 1 ACTIVE; giao dịch thua 409; không có 2 grant |
| Staff X nhận hai SCHEDULED hợp đồng có interval chồng lấn | Hợp đồng sau bị reject khi ACCEPT, không chờ tới ngày activate |
| Hai hợp đồng lịch sử của Staff với hai Owner, thời gian không trùng | Cho phép; chỉ contract hợp lệ hiện tại có quyền |
| Staff X rời A, B thuê nhưng chưa gán Venue | Không có quyền sân nào |
| Staff X rời A rồi sau này quay về A | Assignment A cũ không tự kích hoạt lại |
| Owner A assign Venue của Owner B | 403/409; không insert/update assignment |
| Staff hết hạn, status scheduler vẫn ACTIVE | Không có quyền vì `end_at` đã qua |
| Staff có contract ACTIVE nhưng chưa được assign Venue | Không có quyền Court/Booking/Support của Venue nào |
| Staff A truy cập GET/update booking thuộc Owner B | Không lộ dữ liệu; 403/404 |
| Mixed-owner booking có detail A và B | Staff A chỉ thấy projection phần A, không thấy B, total/notes/PII ngoài scope |
| Customer đặt Venue của nhiều Owner | Customer là user chung; không bị đổi Owner sở hữu |
| Owner chưa trả lương | Payroll báo nợ; không tự revoke Staff |
| Owner phí nền tảng chưa verify | Owner entitlement chưa ACTIVE; không tự cấp quyền |
| Webhook payment duplicate | Một payment/entitlement, không double count |
| Owner revoke Venue assignment lúc Staff đang dùng | Request tiếp theo mất quyền; token cũ không bypass |
| Owner/Staff không có quyền truy cập payroll người khác | 403/404 hoặc ẩn dữ liệu theo policy |

## 10. Chia việc triển khai theo thứ tự phụ thuộc

| Work package | Owner nhóm | Đầu ra và gate |
|---|---|---|
| C0 — Sign-off | BA + tech lead | Chốt chính sách 1 Staff/1 Owner ACTIVE, lịch SCHEDULED non-overlap, billing model, MVP MONTHLY, quyền Staff |
| C1 — DB review | DB + Backend | ERD, DDL DRAFT cho 7 bảng, generated UNIQUE ActiveStaff, indexes/FKs; đánh giá migration extension `venue_staff_assignments`/legacy rows; KHÔNG apply |
| C2 — Backend contract | Backend Staff | `owner_staff_contracts`: invite/accept/activate/terminate, transaction row-lock/race tests; no admin blanket grants |
| C3 — Access-scope gate | Backend Security + QA | Scoped Venue/Court/booking-detail/support, immediate revoke, multi-owner isolation; đóng lỗ hổng StaffMatch/Support trước khi mở tính năng |
| C4 — Platform billing | Backend Platform | Plans, contracts, invoice, payment reconcile/idempotency, subscription entitlement |
| C5 — Payroll | Backend Staff/Payments | Period ledger, monthly salary due, salary-payment receipts; không cắt quyền khi nợ lương |
| C6 — UI | Frontend | Admin billing, Owner staff roster/assign/payroll, Staff venues/payslips, errors |
| C7 — Acceptance | QA + tất cả | E2E cross-tenant/race/payment, DB migration review, security sign-off, no regression J7C |

**Khuyến nghị sắp xếp song song:** C2 và C4 có thể độc lập sau C1; C3 cần hoàn thành trước production Staff API; C5 cần có C2; C6 bắt đầu mock flows từ C0 nhưng bật thật khi API/gate xanh.

## 11. Chính sách còn cần nhóm chốt trước khi code

1. Owner thuê website theo tháng/năm; giá và hạn mức, grace period/PAST_DUE ra sao?
2. Thanh toán thủ công + admin verify (MVP) hay tích hợp gateway (sprint sau)?
3. Hợp đồng Staff `end_at` bắt buộc hay vô thời hạn? v0.2 MVP đề nghị **bắt buộc**, interval `[start_at,end_at)` rõ ràng.
4. Staff có thể có nhiều OFFERED từ Owner khác nhau? **v0.2 đề nghị Có**, nhưng chỉ một accepted/scheduled/active interval tại một thời điểm.
5. Lương MONTHLY (MVP) hay SHIFT? Nếu SHIFT cần timesheets, approvals và quy tắc tính rõ.
6. Staff được phép xem tất cả booking của Venue hay chỉ booking được phân công ca? MVP đề nghị Venue-level, chỉ các trường dữ liệu cần thiết.
7. Owner subscription hết hiệu lực thì Owner/Staff được thao tác booking cũ và payroll theo policy tối thiểu nào? Không xóa mất quyền xem lịch sử/nợ lương mặc định.
8. Người ký hợp đồng có phải pháp nhân không, cần e-signature hay chỉ acceptance record có audit?

## 12. Cách giữ độc lập với Rank/Season J7C

- Repo branch Rank/Season checkpoint: `feat/net-rank-parity@fdf8ce30a5fc4c2c1edded020bc0b106ff804a25`, J7C **CHƯA TRIỂN KHAI**.
- New workstream Contract/Staff chỉ ở thiết kế; nhánh/worktree riêng phải được duyệt trước khi code.
- Không sửa V1–V6, không connect MySQL thật `localhost:3306`, không chạy seeder, không merge vào `develop`, không commit thay đổi Rank/Season.
- Bản v0.2 không phải migration, không có action thực thi tài chính, không cấp quyền thực tế.

## 13. Tham chiếu source repo đã được đối chiếu

- `sporthub-api/src/main/java/com/sporthub/entity/Venue.java` (`venues.owner_id`)
- `sporthub-api/src/main/java/com/sporthub/entity/Court.java` (`courts.venue_id`)
- `sporthub-api/src/main/resources/db/migration/V3__venue_court_schedule.sql` (`venue_staff_assignments`)
- `sporthub-api/src/main/resources/db/migration/V4__court_reservations.sql` (`bookings`, `booking_details`)
- `sporthub-api/src/main/java/com/sporthub/controller/StaffMatchController.java`
- `sporthub-api/src/main/java/com/sporthub/service/SupportService.java`

**Kết luận giao nhóm:** Mỗi Staff chỉ có **một hợp đồng ACTIVE** và chỉ thao tác dữ liệu **Venue thuộc đúng Owner của hợp đồng đó đã assign**. Chốt DB constraint và scope query/server guard trước khi nối payroll/UI. Thanh toán Owner→Platform và Owner→Staff là hai ledger riêng.
