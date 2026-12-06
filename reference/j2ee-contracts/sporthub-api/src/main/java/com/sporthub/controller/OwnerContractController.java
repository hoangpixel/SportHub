package com.sporthub.controller;

import com.sporthub.exception.*;
import com.sporthub.security.AuthHelper;
import com.sporthub.service.ContractScope;
import jakarta.validation.Valid;
import jakarta.validation.constraints.*;
import lombok.RequiredArgsConstructor;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.security.access.prepost.PreAuthorize;
import org.springframework.security.core.Authentication;
import org.springframework.transaction.annotation.Isolation;
import org.springframework.transaction.annotation.Transactional;
import org.springframework.web.bind.annotation.*;

import java.math.BigDecimal;
import java.time.*;
import java.util.List;
import java.util.Map;
import java.util.UUID;

@RestController
@RequestMapping("/api")
@RequiredArgsConstructor
@Transactional(isolation = Isolation.READ_COMMITTED)
public class OwnerContractController {
    private static final ZoneId CONTRACT_ZONE = ZoneId.of("Asia/Ho_Chi_Minh");
    private final JdbcTemplate jdbc;
    private final AuthHelper auth;
    private final ContractScope scope;

    @GetMapping("/platform-plans")
    @PreAuthorize("hasAnyRole('ADMIN','OWNER')")
    public List<Map<String,Object>> plans() {
        var plans=jdbc.queryForList("SELECT * FROM platform_plans WHERE is_active=true ORDER BY id");
        plans.forEach(plan -> plan.put("selection_hash",selectionHash(plan)));
        return plans;
    }

    @PostMapping("/admin/platform-plans")
    @PreAuthorize("hasRole('ADMIN')")
    public void plan(@Valid @RequestBody Plan request) {
        String code = "PLAN-" + UUID.randomUUID().toString().replace("-", "");
        jdbc.update("INSERT INTO platform_plans(code,name,fee_amount,billing_cycle,currency,terms,terms_version,terms_hash,max_venues,max_staff) VALUES (?,?,?,?,?,?,?,?,?,?)",
            code, request.name(), request.amount(), request.cycle(), request.currency(),request.terms(),request.termsVersion(),hash(request.terms()),request.maxVenues(),request.maxStaff());
    }

    @PutMapping("/admin/platform-plans/{id}")
    @PreAuthorize("hasRole('ADMIN')")
    public void editPlan(@PathVariable long id,@Valid @RequestBody Plan request) {
        var prior=row("SELECT * FROM platform_plans WHERE id=? FOR UPDATE",id);
        if (!hash(request.terms()).equals(prior.get("terms_hash")) && request.termsVersion().equals(prior.get("terms_version")))
            throw new ConflictException("Khi đổi điều khoản, cần đặt phiên bản mới.");
        jdbc.update("UPDATE platform_plans SET name=?,fee_amount=?,billing_cycle=?,currency=?,terms=?,terms_version=?,terms_hash=?,max_venues=?,max_staff=? WHERE id=?",
            request.name(),request.amount(),request.cycle(),request.currency(),request.terms(),request.termsVersion(),hash(request.terms()),request.maxVenues(),request.maxStaff(),id);
    }

    @PostMapping("/owner/platform-contracts")
    @PreAuthorize("hasRole('OWNER')")
    public void requestContract(@Valid @RequestBody PlatformRequest request) {
        long owner = auth.getCurrentUserId();
        lockUser(owner);
        var start = utc(request.startAt());
        var end = termEnd(request.startAt(), request.durationMonths());
        dates(start, end);
        var plan=row("SELECT * FROM platform_plans WHERE id=? AND is_active=true FOR UPDATE",request.planId());
        if (!request.termsAccepted() || !request.termsHash().equals(plan.get("terms_hash")) || !request.selectionHash().equals(selectionHash(plan)))
            throw new ConflictException("Bạn phải đọc và chấp nhận phiên bản điều khoản hiện tại của gói. Vui lòng tải lại gói nếu điều khoản đã thay đổi.");
        scope.checkPlanCapacity(owner,(Integer)plan.get("max_venues"),(Integer)plan.get("max_staff"),start,end);
        if (count("""
            SELECT COUNT(*) FROM owner_platform_contracts WHERE owner_user_id=?
              AND status IN ('PENDING_APPROVAL','PENDING_PAYMENT','ACTIVE') AND term_start_at<? AND term_end_at>?
            """, owner, end, start) > 0) throw new ConflictException("Đã có hợp đồng nền tảng trùng kỳ.");
        if (jdbc.update("""
            INSERT INTO owner_platform_contracts(owner_user_id,plan_id,term_start_at,term_end_at,agreed_fee,currency,
                billing_cycle,status,owner_accepted_at,terms_snapshot,terms_version,terms_hash,terms_accepted_at,max_venues,max_staff)
            SELECT ?,id,?,?,fee_amount,currency,billing_cycle,'PENDING_APPROVAL',?,terms,terms_version,terms_hash,?,max_venues,max_staff
            FROM platform_plans WHERE id=? AND is_active=true
            """, owner, start, end, now(), now(),request.planId()) == 0) {
            throw new ResourceNotFoundException("Không tìm thấy gói dịch vụ đang mở.");
        }
    }

    @GetMapping("/owner/billing")
    @PreAuthorize("hasRole('OWNER')")
    public List<Map<String,Object>> billing() {
        return billingRows("WHERE c.owner_user_id=?", auth.getCurrentUserId());
    }

    @GetMapping("/owner/entitlement")
    @PreAuthorize("hasRole('OWNER')")
    public Map<String,Object> entitlement() {
        long owner = auth.getCurrentUserId();
        var now = now();
        var periods = jdbc.queryForList("""
            SELECT c.term_end_at,i.period_end_at FROM owner_platform_contracts c
            JOIN platform_invoices i ON i.contract_id=c.id JOIN platform_payments p ON p.invoice_id=i.id
            JOIN users u ON u.id=c.owner_user_id
            WHERE c.owner_user_id=? AND u.status='ACTIVE' AND c.status='ACTIVE' AND i.status='PAID'
              AND c.term_start_at<=? AND c.term_end_at>? AND i.period_start_at<=? AND i.period_end_at>?
            """, owner,now,now,now,now);
        var until = periods.stream().map(period -> {
            var termEnd = date(period.get("term_end_at"));
            var periodEnd = date(period.get("period_end_at"));
            return termEnd.isBefore(periodEnd) ? termEnd : periodEnd;
        }).max(LocalDateTime::compareTo);
        return until.<Map<String,Object>>map(end -> Map.of("allowed",true,"validUntil",end.toInstant(ZoneOffset.UTC).toString(),"reason",""))
            .orElseGet(() -> Map.of("allowed",false,"reason","Chưa có hợp đồng và kỳ phí đã đối soát còn hiệu lực. Bạn chỉ có thể xem dữ liệu; hãy kiểm tra mục Hợp đồng."));
    }

    @GetMapping("/admin/platform-contracts")
    @PreAuthorize("hasRole('ADMIN')")
    public List<Map<String,Object>> adminBilling() {
        return billingRows("");
    }

    private List<Map<String,Object>> billingRows(String filter, Object... args) {
        var rows = jdbc.queryForList("""
            SELECT c.*,u.username AS owner_username,p.name AS plan_name,i.id AS invoice_id,i.status AS invoice_status,
                i.period_start_at,i.period_end_at,i.amount_due,
                payment.provider_ref,payment.verified_at,verifier.username AS verified_by_username,approver.username AS approved_by_username,
                CASE WHEN payment.id IS NOT NULL THEN 1 ELSE 0 END AS verified_payment,
                CASE WHEN c.status IN ('PENDING_APPROVAL','PENDING_PAYMENT','REJECTED')
                  AND NOT EXISTS (SELECT 1 FROM platform_invoices pi WHERE pi.contract_id=c.id AND pi.status<>'UNPAID')
                  AND NOT EXISTS (SELECT 1 FROM platform_payments pp JOIN platform_invoices pi ON pi.id=pp.invoice_id WHERE pi.contract_id=c.id)
                  THEN 1 ELSE 0 END AS can_delete
            FROM owner_platform_contracts c JOIN users u ON u.id=c.owner_user_id JOIN platform_plans p ON p.id=c.plan_id
            LEFT JOIN platform_invoices i ON i.contract_id=c.id
            LEFT JOIN platform_payments payment ON payment.invoice_id=i.id
            LEFT JOIN users verifier ON verifier.id=payment.verified_by
            LEFT JOIN users approver ON approver.id=c.approved_by_admin_id
            """ + filter + " ORDER BY c.id DESC,i.period_start_at DESC", args);
        var now = now();
        for (var contract : rows) {
            String stored = (String) contract.get("status");
            contract.put("stored_status",stored);
            if (!List.of("ACTIVE","PENDING_APPROVAL","PENDING_PAYMENT").contains(stored)) continue;
            if (!date(contract.get("term_end_at")).isAfter(now)) contract.put("status","EXPIRED");
            else if ("ACTIVE".equals(stored)) {
                if (date(contract.get("term_start_at")).isAfter(now)) contract.put("status","SCHEDULED");
                else if (rows.stream().noneMatch(invoice -> invoice.get("id").equals(contract.get("id"))
                    && "PAID".equals(invoice.get("invoice_status")) && ((Number)invoice.get("verified_payment")).intValue()==1
                    && !date(invoice.get("period_start_at")).isAfter(now) && date(invoice.get("period_end_at")).isAfter(now))) {
                    contract.put("status","PAST_DUE");
                }
            }
        }
        return rows;
    }

    @DeleteMapping("/admin/platform-contracts/{id}")
    @PreAuthorize("hasRole('ADMIN')")
    public org.springframework.http.ResponseEntity<Void> deletePlatformContract(@PathVariable long id) {
        var contract = row("SELECT * FROM owner_platform_contracts WHERE id=? FOR UPDATE", id);
        if (!List.of("PENDING_APPROVAL", "PENDING_PAYMENT", "REJECTED").contains(contract.get("status"))) {
            throw new ConflictException("Chỉ được xóa hợp đồng chưa hoạt động và chưa phát sinh giao dịch. Hãy dùng Kết thúc hợp đồng.");
        }
        var invoices = jdbc.queryForList("SELECT id,status FROM platform_invoices WHERE contract_id=? FOR UPDATE", id);
        if (invoices.stream().anyMatch(invoice -> !"UNPAID".equals(invoice.get("status")))
            || count("""
                SELECT COUNT(*) FROM platform_payments p JOIN platform_invoices i ON i.id=p.invoice_id WHERE i.contract_id=?
                """, id) > 0) {
            throw new ConflictException("Hợp đồng đã phát sinh giao dịch, không thể xóa.");
        }
        jdbc.update("DELETE FROM platform_invoices WHERE contract_id=?", id);
        jdbc.update("DELETE FROM owner_platform_contracts WHERE id=?", id);
        return org.springframework.http.ResponseEntity.noContent().build();
    }

    @PostMapping("/admin/platform-contracts/{id}/approve")
    @PreAuthorize("hasRole('ADMIN')")
    public void approve(@PathVariable long id) {
        var contract=row("SELECT * FROM owner_platform_contracts WHERE id=? FOR UPDATE",id);
        scope.checkPlanCapacity(((Number)contract.get("owner_user_id")).longValue(),(Integer)contract.get("max_venues"),
            (Integer)contract.get("max_staff"),date(contract.get("term_start_at")),date(contract.get("term_end_at")));
        if (jdbc.update("""
            UPDATE owner_platform_contracts SET status='PENDING_PAYMENT',approved_by_admin_id=?,admin_approved_at=?
            WHERE id=? AND status='PENDING_APPROVAL' AND term_end_at>?
            """, auth.getCurrentUserId(), now(), id, now()) != 1) throw new ConflictException("Hợp đồng không còn chờ duyệt.");
        invoice(id);
    }

    @PostMapping("/admin/platform-contracts/{id}/reject")
    @PreAuthorize("hasRole('ADMIN')")
    public void reject(@PathVariable long id) {
        if (jdbc.update("UPDATE owner_platform_contracts SET status='REJECTED' WHERE id=? AND status='PENDING_APPROVAL'", id) != 1) {
            throw new ConflictException("Hợp đồng không còn chờ duyệt.");
        }
    }

    @PostMapping("/admin/platform-contracts/{id}/terminate")
    @PreAuthorize("hasRole('ADMIN')")
    public void terminatePlatform(@PathVariable long id) {
        if (jdbc.update("""
            UPDATE owner_platform_contracts SET status='TERMINATED' WHERE id=? AND status IN ('PENDING_PAYMENT','ACTIVE')
            """, id) != 1) throw new ConflictException("Hợp đồng không ở trạng thái có thể chấm dứt.");
    }

    @PostMapping("/admin/platform-contracts/{id}/invoices")
    @PreAuthorize("hasRole('ADMIN')")
    public void nextInvoice(@PathVariable long id) { invoice(id); }

    private void invoice(long id) {
        Map<String,Object> contract = row("""
            SELECT * FROM owner_platform_contracts WHERE id=? AND status IN ('PENDING_PAYMENT','ACTIVE') FOR UPDATE
            """, id);
        var termEnd = date(contract.get("term_end_at"));
        var existing = jdbc.queryForList("SELECT period_end_at FROM platform_invoices WHERE contract_id=? ORDER BY period_end_at DESC LIMIT 1",
            LocalDateTime.class, id);
        var start = existing.isEmpty() ? date(contract.get("term_start_at")) : existing.getFirst();
        if (!start.isBefore(termEnd)) throw new ConflictException("Hợp đồng đã có đủ kỳ phí.");
        var end = "YEARLY".equals(contract.get("billing_cycle")) ? start.plusYears(1) : start.plusMonths(1);
        jdbc.update("INSERT INTO platform_invoices(contract_id,period_start_at,period_end_at,amount_due,status) VALUES (?,?,?,?,'UNPAID')",
            id, start, end.isAfter(termEnd) ? termEnd : end, contract.get("agreed_fee"));
    }

    @PostMapping("/admin/platform-invoices/{id}/verify")
    @PreAuthorize("hasRole('ADMIN')")
    public void verify(@PathVariable long id, @Valid @RequestBody Verify request) {
        Map<String,Object> invoice = row("""
            SELECT i.status,i.amount_due,c.id AS contract_id,c.currency,c.status AS contract_status FROM platform_invoices i
            JOIN owner_platform_contracts c ON c.id=i.contract_id WHERE i.id=? FOR UPDATE
            """, id);
        if (((BigDecimal) invoice.get("amount_due")).compareTo(request.amount()) != 0
            || !request.currency().equals(invoice.get("currency"))) throw new ConflictException("Số tiền hoặc loại tiền không khớp hóa đơn.");
        if ("PAID".equals(invoice.get("status"))) {
            if (count("SELECT COUNT(*) FROM platform_payments WHERE invoice_id=? AND provider_ref=?", id, request.reference()) == 1) return;
            throw new ConflictException("Hóa đơn đã đối soát.");
        }
        if (!List.of("PENDING_PAYMENT","ACTIVE").contains(invoice.get("contract_status"))) {
            throw new ConflictException("Hợp đồng không còn nhận đối soát.");
        }
        jdbc.update("INSERT INTO platform_payments(invoice_id,amount,currency,provider_ref,verified_by,verified_at) VALUES (?,?,?,?,?,?)",
            id, request.amount(), request.currency(), request.reference(), auth.getCurrentUserId(), now());
        jdbc.update("UPDATE platform_invoices SET status='PAID' WHERE id=?", id);
        jdbc.update("UPDATE owner_platform_contracts SET status='ACTIVE' WHERE id=? AND status='PENDING_PAYMENT'", invoice.get("contract_id"));
    }

    @GetMapping("/owner/staff-contracts")
    @PreAuthorize("hasRole('OWNER')")
    public List<Map<String,Object>> ownerStaff() { return staffContracts("c.owner_user_id", auth.getCurrentUserId()); }

    @GetMapping("/staff/contracts")
    @PreAuthorize("hasRole('STAFF')")
    public List<Map<String,Object>> staffMine() { return staffContracts("c.staff_user_id", auth.getCurrentUserId()); }

    @GetMapping("/operations/venues/{id}/booking-details")
    @PreAuthorize("hasAnyAuthority('VIEW_OWNER_BOOKINGS','MANAGE_BOOKINGS')")
    public List<Map<String,Object>> bookings(@PathVariable long id, Authentication actor,
            @RequestParam(defaultValue="1") int page) {
        if (page < 1) throw new IllegalArgumentException("Trang không hợp lệ.");
        if (!scope.venueAllowed(actor, id) && actor.getAuthorities().stream().noneMatch(a -> "ROLE_ADMIN".equals(a.getAuthority()))) {
            throw new ForbiddenException("Cơ sở ngoài phạm vi được phép.");
        }
        return jdbc.queryForList("""
            SELECT d.id,d.booking_date,c.name AS court_name,ts.start_time,ts.end_time,b.status,
                   b.user_id AS customer_id,COALESCE(NULLIF(p.full_name,''),u.username) AS customer_name
            FROM booking_details d JOIN bookings b ON b.id=d.booking_id JOIN courts c ON c.id=d.court_id
            JOIN time_slots ts ON ts.id=d.time_slot_id JOIN users u ON u.id=b.user_id
            LEFT JOIN user_profiles p ON p.user_id=u.id
            WHERE c.venue_id=? ORDER BY d.booking_date DESC,d.id DESC LIMIT 50 OFFSET ?
            """, id, (long) (page - 1) * 50);
    }

    private List<Map<String,Object>> staffContracts(String column, long actor) {
        var rows = jdbc.queryForList("""
            SELECT c.id,c.owner_user_id,c.staff_user_id,c.start_at,c.end_at,c.agreed_rate,c.currency,c.terms,c.status,
                c.owner_signed_at,c.staff_signed_at,c.terminated_at,
                o.username AS owner_username,s.username AS staff_username
            FROM owner_staff_contracts c JOIN users o ON o.id=c.owner_user_id JOIN users s ON s.id=c.staff_user_id
            WHERE
            """ + " " + column + "=? ORDER BY c.id DESC", actor);
        var now = now();
        rows.forEach(contract -> {
            String stored = (String) contract.get("status");
            contract.put("stored_status",stored);
            if (List.of("ACTIVE","SCHEDULED","OFFERED").contains(stored) && !date(contract.get("end_at")).isAfter(now)) {
                contract.put("status","OFFERED".equals(stored) ? "EXPIRED" : "ENDED");
            }
        });
        return rows;
    }

    @GetMapping("/owner/payroll")
    @PreAuthorize("hasRole('OWNER')")
    public List<Map<String,Object>> payroll() { return payrollRows("c.owner_user_id",auth.getCurrentUserId()); }

    @GetMapping("/staff/payslips")
    @PreAuthorize("hasRole('STAFF')")
    public List<Map<String,Object>> payslips() { return payrollRows("c.staff_user_id",auth.getCurrentUserId()); }

    private List<Map<String,Object>> payrollRows(String column, long actor) {
        return jdbc.queryForList("""
            SELECT p.*,c.owner_user_id,c.staff_user_id,c.currency,o.username AS owner_username,s.username AS staff_username,
                COALESCE((SELECT SUM(y.amount) FROM staff_salary_payments y WHERE y.payroll_period_id=p.id),0) AS paid_amount
            FROM staff_payroll_periods p JOIN owner_staff_contracts c ON c.id=p.staff_contract_id
            JOIN users o ON o.id=c.owner_user_id JOIN users s ON s.id=c.staff_user_id
            WHERE
            """ + " " + column + "=? ORDER BY p.period_start_at DESC,p.id DESC", actor);
    }

    @PostMapping("/owner/staff-contracts/{id}/payroll")
    @PreAuthorize("hasRole('OWNER')")
    public void finalizePayroll(@PathVariable long id,@Valid @RequestBody Payroll request) {
        long owner = auth.getCurrentUserId();
        var contract = row("SELECT * FROM owner_staff_contracts WHERE id=? AND owner_user_id=? FOR UPDATE",id,owner);
        var start = utc(request.startAt());
        var end = utc(request.endAt());
        var due = utc(request.dueAt());
        if (end.isAfter(now())) throw new ConflictException("Chỉ chốt lương cho thời gian đã làm việc. Ngày cuối kỳ không được ở tương lai.");
        if (contract.get("staff_signed_at") == null || !start.isBefore(end) || start.isBefore(date(contract.get("start_at")))
            || end.isAfter(date(contract.get("end_at"))) || due.isBefore(end)
            || (contract.get("terminated_at") != null && end.isAfter(date(contract.get("terminated_at"))))) {
            throw new ConflictException("Kỳ lương phải thuộc thời gian hợp đồng đã ký.");
        }
        if (count("SELECT COUNT(*) FROM staff_payroll_periods WHERE staff_contract_id=? AND period_start_at<? AND period_end_at>?",
            id,end,start)>0) throw new ConflictException("Kỳ lương đã chốt hoặc trùng với kỳ đã chốt.");
        var gross = request.gross();
        var net = gross.add(request.adjustment());
        if (net.signum()<0 || net.precision()-net.scale()>16) throw new IllegalArgumentException("Tiền lương thực nhận không hợp lệ.");
        jdbc.update("""
            INSERT INTO staff_payroll_periods(staff_contract_id,period_start_at,period_end_at,gross_amount,adjustment_amount,
                net_amount,due_at,finalized_by,finalized_at) VALUES (?,?,?,?,?,?,?,?,?)
            """, id,start,end,gross,request.adjustment(),net,due,owner,now());
    }

    @PostMapping("/owner/payroll/{id}/payments")
    @PreAuthorize("hasRole('OWNER')")
    public void recordSalary(@PathVariable long id,@Valid @RequestBody Verify request) {
        long owner = auth.getCurrentUserId();
        var payroll = row("""
            SELECT p.net_amount,c.currency FROM staff_payroll_periods p JOIN owner_staff_contracts c ON c.id=p.staff_contract_id
            WHERE p.id=? AND c.owner_user_id=? FOR UPDATE
            """,id,owner);
        if (!request.currency().equals(payroll.get("currency")) || request.amount().signum()<=0)
            throw new IllegalArgumentException("Số tiền hoặc loại tiền không hợp lệ.");
        var reference = request.reference().strip();
        var prior = jdbc.queryForList("SELECT payroll_period_id,amount FROM staff_salary_payments WHERE external_ref=?",reference);
        if (!prior.isEmpty()) {
            var payment = prior.getFirst();
            if (((Number)payment.get("payroll_period_id")).longValue()==id
                && ((BigDecimal)payment.get("amount")).compareTo(request.amount())==0) return;
            throw new ConflictException("Mã đối soát đã được sử dụng.");
        }
        var paid = jdbc.queryForObject("SELECT COALESCE(SUM(amount),0) FROM staff_salary_payments WHERE payroll_period_id=?",BigDecimal.class,id);
        if (paid.add(request.amount()).compareTo((BigDecimal)payroll.get("net_amount"))>0)
            throw new ConflictException("Số tiền vượt phần lương còn lại.");
        jdbc.update("INSERT INTO staff_salary_payments(payroll_period_id,amount,external_ref,verified_by,verified_at) VALUES (?,?,?,?,?)",
            id,request.amount(),reference,owner,now());
    }

    @PostMapping("/owner/staff-contracts")
    @PreAuthorize("hasRole('OWNER')")
    public void offer(@Valid @RequestBody StaffOffer request) {
        long owner = auth.getCurrentUserId();
        scope.requireOwner(owner);
        var start = utc(request.startAt());
        var end = termEnd(request.startAt(), request.durationMonths());
        dates(start,end);
        if (owner == request.staffId() || count("""
            SELECT COUNT(*) FROM users u JOIN user_roles ur ON ur.user_id=u.id JOIN roles r ON r.id=ur.role_id
            WHERE u.id=? AND u.status='ACTIVE' AND r.name='STAFF'
            """, request.staffId()) == 0) throw new ConflictException("Tài khoản nhân viên không hợp lệ.");
        jdbc.update("""
            INSERT INTO owner_staff_contracts(owner_user_id,staff_user_id,start_at,end_at,agreed_rate,currency,terms,status,owner_signed_at)
            VALUES (?,?,?,?,?,?,?,'OFFERED',?)
            """, owner, request.staffId(), start, end, request.rate(), request.currency(), request.terms(), now());
    }

    @PostMapping("/staff/contracts/{id}/accept")
    @PreAuthorize("hasRole('STAFF')")
    public void accept(@PathVariable long id) { transition(id, "ACCEPT"); }

    @PostMapping("/staff/contracts/{id}/decline")
    @PreAuthorize("hasRole('STAFF')")
    public void decline(@PathVariable long id) { transition(id, "DECLINE"); }

    @PostMapping("/owner/staff-contracts/{id}/activate")
    @PreAuthorize("hasRole('OWNER')")
    public void activate(@PathVariable long id) { transition(id, "ACTIVATE"); }

    @PostMapping("/owner/staff-contracts/{id}/terminate")
    @PreAuthorize("hasRole('OWNER')")
    public void terminate(@PathVariable long id) { transition(id, "TERMINATE"); }

    @PostMapping("/owner/staff-contracts/{id}/withdraw")
    @PreAuthorize("hasRole('OWNER')")
    public void withdraw(@PathVariable long id) { transition(id, "WITHDRAW"); }

    private void transition(long id, String action) {
        long actor = auth.getCurrentUserId();
        var identity=row("SELECT staff_user_id,owner_user_id FROM owner_staff_contracts WHERE id=?",id);
        long staff = ((Number) identity.get("staff_user_id")).longValue();
        scope.lockOwner(((Number)identity.get("owner_user_id")).longValue());
        if (List.of("TERMINATE","WITHDRAW").contains(action)) row("SELECT id FROM users WHERE id=? FOR UPDATE", staff);
        else lockUser(staff);
        var contract = row("SELECT * FROM owner_staff_contracts WHERE id=? FOR UPDATE",id);
        long owner = ((Number) contract.get("owner_user_id")).longValue();
        var state = (String) contract.get("status");
        if (actor != (List.of("ACCEPT","DECLINE").contains(action) ? staff : owner)) {
            throw new ForbiddenException("Hợp đồng nằm ngoài phạm vi của bạn.");
        }
        if ("DECLINE".equals(action)) {
            if (!"OFFERED".equals(state)) throw new ConflictException("Lời mời không còn chờ trả lời.");
            jdbc.update("UPDATE owner_staff_contracts SET status='DECLINED' WHERE id=?", id);
            return;
        }
        if ("WITHDRAW".equals(action)) {
            if (!"OFFERED".equals(state) || contract.get("staff_signed_at") != null
                || !date(contract.get("end_at")).isAfter(now())) {
                throw new ConflictException("Chỉ có thể thu hồi lời mời đang chờ nhân viên ký.");
            }
            jdbc.update("UPDATE owner_staff_contracts SET status='WITHDRAWN',terminated_at=? WHERE id=?", now(), id);
            return;
        }
        if ("TERMINATE".equals(action)) {
            if (!List.of("ACTIVE","SCHEDULED").contains(state)) throw new ConflictException("Chỉ có thể kết thúc hợp đồng đã ký.");
            jdbc.update("UPDATE owner_staff_contracts SET status='TERMINATED',terminated_at=? WHERE id=?", now(), id);
            jdbc.update("UPDATE venue_staff_assignments SET is_active=false,revoked_at=? WHERE staff_contract_id=? AND is_active=true", now(),id);
            return;
        }
        scope.requireOwner(owner);
        var start = date(contract.get("start_at"));
        var end = date(contract.get("end_at"));
        var now = now();
        if (!end.isAfter(now)) throw new ConflictException("Hợp đồng đã hết hạn.");
        if ("ACCEPT".equals(action) && !"OFFERED".equals(state)
            || "ACTIVATE".equals(action) && (!"SCHEDULED".equals(state) || start.isAfter(now))) {
            throw new ConflictException("Hợp đồng chưa ở trạng thái phù hợp.");
        }
        jdbc.update("UPDATE owner_staff_contracts SET status='ENDED' WHERE staff_user_id=? AND status='ACTIVE' AND end_at<=?", staff,now);
        jdbc.update("""
            UPDATE venue_staff_assignments SET is_active=false,revoked_at=? WHERE is_active=true
              AND staff_contract_id IN (SELECT id FROM owner_staff_contracts WHERE staff_user_id=? AND status='ENDED' AND end_at<=?)
            """,now,staff,now);
        if (count("""
            SELECT COUNT(*) FROM owner_staff_contracts WHERE staff_user_id=? AND id<>?
              AND status IN ('SCHEDULED','ACTIVE') AND start_at<? AND end_at>?
            """, staff,id,end,start)>0) throw new ConflictException("Nhân viên đã có hợp đồng trùng thời gian.");
        scope.requireStaffCapacity(owner,id,start,end);
        if ("ACCEPT".equals(action)) {
            jdbc.update("UPDATE owner_staff_contracts SET status=?,staff_signed_at=? WHERE id=?",
                start.isAfter(now) ? "SCHEDULED" : "ACTIVE",now,id);
        } else {
            jdbc.update("UPDATE owner_staff_contracts SET status='ACTIVE' WHERE id=?",id);
        }
    }

    private void lockUser(long id) { row("SELECT id FROM users WHERE id=? AND status='ACTIVE' FOR UPDATE",id); }
    private Map<String,Object> row(String sql, Object... args) {
        return jdbc.queryForList(sql,args).stream().findFirst().orElseThrow(() -> new ResourceNotFoundException("Không tìm thấy bản ghi hợp đồng."));
    }
    private long count(String sql, Object... args) { return jdbc.queryForObject(sql,Long.class,args); }
    private LocalDateTime now() { return LocalDateTime.now(ZoneOffset.UTC); }
    private LocalDateTime utc(Instant value) { return LocalDateTime.ofInstant(value,ZoneOffset.UTC); }
    private LocalDateTime termEnd(Instant start, int durationMonths) {
        return utc(start.atZone(CONTRACT_ZONE).plusMonths(durationMonths).toInstant());
    }
    private LocalDateTime date(Object value) {
        return value instanceof java.sql.Timestamp timestamp ? timestamp.toLocalDateTime() : (LocalDateTime)value;
    }
    private void dates(LocalDateTime start, LocalDateTime end) {
        if (!start.isBefore(end) || !end.isAfter(now())) throw new IllegalArgumentException("Thời hạn hợp đồng không hợp lệ.");
    }

    private String hash(String text) {
        try { return java.util.HexFormat.of().formatHex(java.security.MessageDigest.getInstance("SHA-256").digest(text.getBytes(java.nio.charset.StandardCharsets.UTF_8))); }
        catch (java.security.NoSuchAlgorithmException failure) { throw new IllegalStateException(failure); }
    }
    private String selectionHash(Map<String,Object> plan) {
        return hash(java.util.stream.Stream.of("id","code","name","fee_amount","billing_cycle","currency","terms_hash","terms_version","max_venues","max_staff")
            .map(key -> String.valueOf(plan.get(key))).collect(java.util.stream.Collectors.joining("\n")));
    }

    public record Plan(@NotBlank @Size(max=150) String name,
        @NotNull @PositiveOrZero @Digits(integer=16,fraction=2) BigDecimal amount,
        @NotNull @Pattern(regexp="MONTHLY|YEARLY") String cycle,@NotNull @Pattern(regexp="[A-Z]{3}") String currency,
        @NotBlank @Size(max=12000) String terms,@NotBlank @Size(max=40) String termsVersion,@PositiveOrZero Integer maxVenues,@PositiveOrZero Integer maxStaff) {}
    public record PlatformRequest(@Positive long planId,@NotNull Instant startAt,@Min(1) @Max(120) int durationMonths,
        boolean termsAccepted,@NotBlank @Size(max=64) String termsHash,@NotBlank @Size(max=64) String selectionHash) {}
    public record Verify(@NotNull @PositiveOrZero @Digits(integer=16,fraction=2) BigDecimal amount,
        @NotNull @Pattern(regexp="[A-Z]{3}") String currency,@NotBlank @Size(max=100) String reference) {}
    public record StaffOffer(@Positive long staffId,@NotNull Instant startAt,@Min(1) @Max(120) int durationMonths,
        @NotNull @PositiveOrZero @Digits(integer=16,fraction=2) BigDecimal rate,
        @NotNull @Pattern(regexp="[A-Z]{3}") String currency,@NotBlank @Size(max=2000) String terms) {}
    public record Payroll(@NotNull Instant startAt,@NotNull Instant endAt,@NotNull Instant dueAt,
        @NotNull @PositiveOrZero @Digits(integer=16,fraction=2) BigDecimal gross,
        @NotNull @Digits(integer=16,fraction=2) BigDecimal adjustment) {}
}
