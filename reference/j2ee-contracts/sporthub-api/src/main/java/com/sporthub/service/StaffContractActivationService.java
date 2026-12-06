package com.sporthub.service;

import lombok.RequiredArgsConstructor;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;
import java.time.LocalDateTime;
import java.time.ZoneOffset;

@Service
@RequiredArgsConstructor
public class StaffContractActivationService {
    private final JdbcTemplate jdbc;
    private final ContractScope scope;

    @Transactional
    public void advance(long id) {
        var rows=jdbc.queryForList("SELECT owner_user_id,staff_user_id FROM owner_staff_contracts WHERE id=?",id);
        if (rows.isEmpty()) return;
        long owner=((Number)rows.getFirst().get("owner_user_id")).longValue();
        long staff=((Number)rows.getFirst().get("staff_user_id")).longValue();
        scope.lockOwner(owner);
        var accounts=jdbc.queryForList("SELECT status FROM users WHERE id=? FOR UPDATE",String.class,staff);
        var contract=jdbc.queryForMap("SELECT * FROM owner_staff_contracts WHERE id=? FOR UPDATE",id);
        var now=LocalDateTime.now(ZoneOffset.UTC);
        var end=ContractScope.contractDate(contract.get("end_at"));
        String status=(String)contract.get("status");
        if (java.util.List.of("ACTIVE","SCHEDULED","OFFERED").contains(status) && !end.isAfter(now)) {
            jdbc.update("UPDATE owner_staff_contracts SET status=? WHERE id=?", "OFFERED".equals(status)?"EXPIRED":"ENDED",id);
            jdbc.update("UPDATE venue_staff_assignments SET is_active=false,revoked_at=? WHERE staff_contract_id=? AND is_active=true",now,id);
            return;
        }
        if (!"SCHEDULED".equals(status) || contract.get("staff_signed_at")==null || accounts.isEmpty() || !"ACTIVE".equals(accounts.getFirst())) return;
        var start=ContractScope.contractDate(contract.get("start_at"));
        if (start.isAfter(now) || !scope.entitled(owner)) return;
        jdbc.update("UPDATE owner_staff_contracts SET status='ENDED' WHERE staff_user_id=? AND status='ACTIVE' AND end_at<=?",staff,now);
        jdbc.update("""
            UPDATE venue_staff_assignments SET is_active=false,revoked_at=? WHERE is_active=true
              AND staff_contract_id IN (SELECT id FROM owner_staff_contracts WHERE staff_user_id=? AND status='ENDED' AND end_at<=?)
            """,now,staff,now);
        if (jdbc.queryForObject("""
            SELECT COUNT(*) FROM owner_staff_contracts WHERE staff_user_id=? AND id<>? AND status IN ('SCHEDULED','ACTIVE')
              AND start_at<? AND end_at>?
            """,Long.class,staff,id,end,start)>0) return;
        scope.requireStaffCapacity(owner,id,start,end);
        jdbc.update("UPDATE owner_staff_contracts SET status='ACTIVE' WHERE id=? AND status='SCHEDULED'",id);
    }
}
