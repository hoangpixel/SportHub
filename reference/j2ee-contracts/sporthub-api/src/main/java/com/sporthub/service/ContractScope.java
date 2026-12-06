package com.sporthub.service;

import com.sporthub.exception.ForbiddenException;
import lombok.RequiredArgsConstructor;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Service;

import java.time.LocalDateTime;
import java.time.ZoneOffset;
import java.util.List;
import com.sporthub.exception.ConflictException;

@Service
@RequiredArgsConstructor
public class ContractScope {
    private final JdbcTemplate jdbc;
    private static final String ENTITLEMENT = """
        EXISTS (SELECT 1 FROM owner_platform_contracts pc JOIN platform_invoices i ON i.contract_id=pc.id
            JOIN platform_payments p ON p.invoice_id=i.id
            WHERE pc.owner_user_id=v.owner_id AND pc.status='ACTIVE'
              AND pc.term_start_at<=? AND pc.term_end_at>?
              AND i.status='PAID' AND i.period_start_at<=? AND i.period_end_at>?)
        """;

    public boolean entitled(long owner) {
        var now = now();
        return !jdbc.queryForList("""
            SELECT v.id FROM users v WHERE v.id=? AND v.status='ACTIVE' AND
            """ + ENTITLEMENT.replace("v.owner_id", "v.id"), Long.class, owner, now, now, now, now).isEmpty();
    }

    public void requireOwner(long owner) {
        if (!entitled(owner)) throw new ForbiddenException("Owner chưa có kỳ phí nền tảng đã đối soát còn hiệu lực.");
    }

    public void lockOwner(long owner) {
        if (jdbc.queryForList("SELECT id FROM users WHERE id=? FOR UPDATE",Long.class,owner).isEmpty())
            throw new com.sporthub.exception.ResourceNotFoundException("Không tìm thấy Owner.");
    }

    public void requireVenueCapacity(long owner, Long excludedVenue) {
        lockOwner(owner);
        var now = now();
        var limits = jdbc.queryForList("""
            SELECT max_venues FROM owner_platform_contracts WHERE owner_user_id=?
              AND status IN ('PENDING_APPROVAL','PENDING_PAYMENT','ACTIVE') AND term_end_at>?
              AND max_venues IS NOT NULL
            """,Integer.class,owner,now);
        long used = jdbc.queryForObject("SELECT COUNT(*) FROM venues WHERE owner_id=? AND (? IS NULL OR id<>?)",
                Long.class,owner,excludedVenue,excludedVenue);
        if (limits.stream().anyMatch(limit -> used >= limit))
            throw new ConflictException("Đã đạt hạn mức cơ sở của gói hợp đồng.");
    }

    public void checkPlanCapacity(long owner, Integer maxVenues, Integer maxStaff, LocalDateTime start, LocalDateTime end) {
        lockOwner(owner);
        if (maxVenues != null && jdbc.queryForObject("SELECT COUNT(*) FROM venues WHERE owner_id=?",Long.class,owner)>maxVenues)
            throw new ConflictException("Số cơ sở hiện có vượt hạn mức gói đã chọn.");
        if (maxStaff != null && staffPeak(owner,start,end,null,false)>maxStaff)
            throw new ConflictException("Số nhân viên đã ký vượt hạn mức gói đã chọn.");
    }

    public void requireStaffCapacity(long owner, long contractId, LocalDateTime start, LocalDateTime end) {
        lockOwner(owner);
        var limits=jdbc.queryForList("""
            SELECT max_staff FROM owner_platform_contracts WHERE owner_user_id=?
              AND status IN ('PENDING_APPROVAL','PENDING_PAYMENT','ACTIVE') AND term_start_at<? AND term_end_at>?
              AND max_staff IS NOT NULL
            """,Integer.class,owner,end,start);
        int peak=staffPeak(owner,start,end,contractId,true);
        if (limits.stream().anyMatch(limit -> peak>limit)) throw new ConflictException("Đã đạt hạn mức nhân viên của gói hợp đồng.");
    }

    private int staffPeak(long owner,LocalDateTime start,LocalDateTime end,Long excluded,boolean includeCandidate) {
        var events=new java.util.TreeMap<LocalDateTime,Integer>();
        if (includeCandidate) { events.merge(start,1,Integer::sum); events.merge(end,-1,Integer::sum); }
        jdbc.queryForList("""
            SELECT start_at,end_at FROM owner_staff_contracts WHERE owner_user_id=?
              AND status IN ('SCHEDULED','ACTIVE') AND staff_signed_at IS NOT NULL
              AND start_at<? AND end_at>? AND (? IS NULL OR id<>?)
            """,owner,end,start,excluded,excluded).forEach(row -> {
                var a=contractDate(row.get("start_at"));
                var b=contractDate(row.get("end_at"));
                events.merge(a.isBefore(start)?start:a,1,Integer::sum);
                events.merge(b.isAfter(end)?end:b,-1,Integer::sum);
            });
        int current=0,peak=0;
        for (int delta:events.values()) { current+=delta; peak=Math.max(peak,current); }
        return peak;
    }

    public List<Long> staffVenues(long staff) {
        return staffAccess(staff, "v.id");
    }

    public List<Long> activeEmployees(long owner) {
        var now = now();
        return jdbc.queryForList("""
            SELECT DISTINCT staff_user_id FROM owner_staff_contracts
            WHERE owner_user_id=? AND status='ACTIVE' AND staff_signed_at IS NOT NULL
              AND start_at<=? AND end_at>?
            """, Long.class, owner, now, now);
    }

    public List<Long> staffContractIds(long staff) {
        return staffAccess(staff, "DISTINCT c.id");
    }

    public boolean hasEmploymentHistory(long staff) {
        return jdbc.queryForObject("""
            SELECT COUNT(*) FROM owner_staff_contracts WHERE staff_user_id=? AND staff_signed_at IS NOT NULL
            """, Long.class, staff) > 0;
    }

    private List<Long> staffAccess(long staff, String column) {
        var now = now();
        return jdbc.queryForList("SELECT " + column + """
             FROM venue_staff_assignments a JOIN venues v ON a.venue_id=v.id
            JOIN owner_staff_contracts c ON c.id=a.staff_contract_id AND c.staff_user_id=a.user_id AND c.owner_user_id=v.owner_id
            JOIN users staff ON staff.id=a.user_id JOIN users owner_account ON owner_account.id=v.owner_id
            WHERE a.user_id=? AND a.is_active=true AND a.revoked_at IS NULL AND v.status='ACTIVE'
              AND staff.status='ACTIVE' AND owner_account.status='ACTIVE'
              AND c.status='ACTIVE' AND c.staff_signed_at IS NOT NULL AND c.start_at<=? AND c.end_at>? AND
            """ + ENTITLEMENT, Long.class, staff, now, now, now, now, now, now);
    }

    public long activeStaffContract(long owner, long staff) {
        requireOwner(owner);
        var now = now();
        return jdbc.queryForList("""
            SELECT id FROM owner_staff_contracts WHERE owner_user_id=? AND staff_user_id=? AND status='ACTIVE'
              AND staff_signed_at IS NOT NULL AND start_at<=? AND end_at>?
            """, Long.class, owner, staff, now, now).stream().findFirst()
            .orElseThrow(() -> new ForbiddenException("Nhân viên chưa có hợp đồng hiệu lực với chủ cơ sở này."));
    }

    public boolean customerAtVenue(long customer, long venue) {
        return jdbc.queryForObject("""
            SELECT COUNT(*) FROM bookings b JOIN booking_details d ON d.booking_id=b.id
            JOIN courts c ON c.id=d.court_id WHERE b.user_id=? AND c.venue_id=?
            """, Long.class, customer, venue) > 0;
    }

    public boolean matchAllowed(org.springframework.security.core.Authentication actor, long match) {
        if (actor.getAuthorities().stream().anyMatch(a -> "ROLE_ADMIN".equals(a.getAuthority()))) return true;
        var venue = jdbc.queryForList("""
            SELECT COALESCE(c.venue_id,t.venue_id) FROM matches m
            JOIN tournaments t ON t.id=m.tournament_id LEFT JOIN courts c ON c.id=m.court_id WHERE m.id=?
            """, Long.class, match).stream().filter(java.util.Objects::nonNull).findFirst();
        if (venue.isEmpty()) return false;
        return venueAllowed(actor, venue.get());
    }

    public boolean courtAllowed(org.springframework.security.core.Authentication actor, Long court) {
        if (actor.getAuthorities().stream().anyMatch(a -> "ROLE_ADMIN".equals(a.getAuthority()))) return true;
        return jdbc.queryForList("SELECT venue_id FROM courts WHERE id=?", Long.class, court)
            .stream().findFirst().filter(venue -> venueAllowed(actor, venue)).isPresent();
    }

    public boolean venueAllowed(org.springframework.security.core.Authentication actor, long venue) {
        var identity = jdbc.queryForList("SELECT id FROM users WHERE username=? AND status='ACTIVE'",
                Long.class, actor.getName()).stream().findFirst();
        if (identity.isEmpty()) return false;
        long id = identity.get();
        if (actor.getAuthorities().stream().anyMatch(a -> "ROLE_OWNER".equals(a.getAuthority()))) {
            return entitled(id) && jdbc.queryForObject("SELECT COUNT(*) FROM venues WHERE id=? AND owner_id=?",
                Long.class, venue, id) > 0;
        }
        return staffVenues(id).contains(venue);
    }

    static LocalDateTime now() { return LocalDateTime.now(ZoneOffset.UTC); }
    static LocalDateTime contractDate(Object value) {
        return value instanceof java.sql.Timestamp timestamp ? timestamp.toLocalDateTime() : (LocalDateTime)value;
    }
}
