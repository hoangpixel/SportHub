package com.sporthub.controller;

import com.sporthub.security.AuthHelper;
import com.sporthub.service.ContractScope;
import com.sporthub.exception.ForbiddenException;
import lombok.RequiredArgsConstructor;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.security.access.prepost.PreAuthorize;
import org.springframework.web.bind.annotation.*;
import java.util.List;
import java.util.Map;

@RestController
@RequestMapping("/api/owner/contracts")
@PreAuthorize("hasRole('OWNER')")
@RequiredArgsConstructor
public class ContractChoiceController {
    private final JdbcTemplate jdbc;
    private final AuthHelper auth;
    private final ContractScope scope;

    @GetMapping("/staff-options")
    public List<Map<String,Object>> staff(@RequestParam(defaultValue="") String keyword) {
        scope.requireOwner(auth.getCurrentUserId());
        return jdbc.queryForList("""
            SELECT u.id,u.username,COALESCE(p.full_name,u.username) AS name FROM users u
            LEFT JOIN user_profiles p ON p.user_id=u.id WHERE u.status='ACTIVE'
              AND EXISTS(SELECT 1 FROM user_roles ur JOIN roles r ON r.id=ur.role_id WHERE ur.user_id=u.id AND r.name='STAFF')
              AND (LOWER(u.username) LIKE LOWER(?) OR LOWER(p.full_name) LIKE LOWER(?)) ORDER BY u.username LIMIT 50
            ""","%"+keyword.strip()+"%","%"+keyword.strip()+"%");
    }

    @GetMapping("/{contractId}/venues")
    public List<Map<String,Object>> venues(@PathVariable long contractId) {
        long owner=auth.getCurrentUserId();
        scope.requireOwner(owner);
        var now=java.time.LocalDateTime.now(java.time.ZoneOffset.UTC);
        return jdbc.queryForList("""
            SELECT v.id,v.name FROM venues v JOIN venue_staff_assignments a ON a.venue_id=v.id
            JOIN owner_staff_contracts c ON c.id=a.staff_contract_id AND c.staff_user_id=a.user_id
            WHERE c.id=? AND c.owner_user_id=? AND v.owner_id=? AND c.status='ACTIVE'
              AND c.staff_signed_at IS NOT NULL AND c.start_at<=? AND c.end_at>?
              AND a.is_active=true AND a.revoked_at IS NULL AND v.status='ACTIVE' ORDER BY v.name
            """,contractId,owner,owner,now,now);
    }

    @GetMapping("/venues/{venueId}/customers")
    public List<Map<String,Object>> customers(@PathVariable long venueId,@RequestParam(defaultValue="") String keyword) {
        long owner=auth.getCurrentUserId();
        scope.requireOwner(owner);
        if (jdbc.queryForObject("SELECT COUNT(*) FROM venues WHERE id=? AND owner_id=?",Long.class,venueId,owner)==0)
            throw new ForbiddenException("Cơ sở không thuộc Owner hiện tại.");
        return jdbc.queryForList("""
            SELECT u.id,u.username,COALESCE(p.full_name,u.username) AS name FROM users u
            LEFT JOIN user_profiles p ON p.user_id=u.id WHERE u.status='ACTIVE'
              AND EXISTS(SELECT 1 FROM user_roles ur JOIN roles r ON r.id=ur.role_id WHERE ur.user_id=u.id AND r.name='USER')
              AND EXISTS(SELECT 1 FROM bookings b JOIN booking_details d ON d.booking_id=b.id
                  JOIN courts c ON c.id=d.court_id WHERE b.user_id=u.id AND c.venue_id=?)
              AND (LOWER(u.username) LIKE LOWER(?) OR LOWER(p.full_name) LIKE LOWER(?)) ORDER BY u.username LIMIT 50
            """,venueId,"%"+keyword.strip()+"%","%"+keyword.strip()+"%");
    }
}
