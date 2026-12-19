package com.sporthub.controller;

import com.sporthub.exception.ConflictException;
import com.sporthub.security.AuthHelper;
import com.sporthub.service.ContractScope;
import org.junit.jupiter.api.*;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.jdbc.JdbcTest;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.security.authentication.TestingAuthenticationToken;
import org.springframework.security.config.annotation.method.configuration.EnableMethodSecurity;
import org.springframework.security.core.context.SecurityContextHolder;
import java.time.*;
import java.math.BigDecimal;
import static org.junit.jupiter.api.Assertions.*;
import static org.mockito.Mockito.when;

@JdbcTest(properties={"spring.flyway.enabled=false","spring.sql.init.mode=never"})
@Import({OwnerContractController.class,ContractLifecycleFixTest.Security.class})
class ContractLifecycleFixTest {
    @TestConfiguration @EnableMethodSecurity static class Security {}
    @Autowired JdbcTemplate jdbc;
    @Autowired OwnerContractController controller;
    @MockBean AuthHelper auth;
    @MockBean ContractScope scope;
    private final LocalDateTime now = LocalDateTime.now(ZoneOffset.UTC).truncatedTo(java.time.temporal.ChronoUnit.MICROS);

    @BeforeEach void setup() {
        jdbc.execute("CREATE TABLE IF NOT EXISTS users(id BIGINT PRIMARY KEY,username VARCHAR(40),status VARCHAR(20))");
        jdbc.execute("CREATE TABLE IF NOT EXISTS platform_plans(id BIGINT PRIMARY KEY,name VARCHAR(40))");
        jdbc.execute("CREATE TABLE IF NOT EXISTS owner_platform_contracts(id BIGINT PRIMARY KEY,owner_user_id BIGINT,plan_id BIGINT,status VARCHAR(24),term_start_at TIMESTAMP,term_end_at TIMESTAMP)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS platform_invoices(id BIGINT PRIMARY KEY,contract_id BIGINT,status VARCHAR(20),period_start_at TIMESTAMP,period_end_at TIMESTAMP,amount_due DECIMAL(18,2))");
        jdbc.execute("CREATE TABLE IF NOT EXISTS platform_payments(invoice_id BIGINT PRIMARY KEY)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS owner_staff_contracts(id BIGINT PRIMARY KEY,owner_user_id BIGINT,staff_user_id BIGINT,start_at TIMESTAMP,end_at TIMESTAMP,agreed_rate DECIMAL(18,2),currency VARCHAR(3),terms VARCHAR(100),status VARCHAR(20),staff_signed_at TIMESTAMP,terminated_at TIMESTAMP)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS venue_staff_assignments(id BIGINT PRIMARY KEY,staff_contract_id BIGINT,is_active BOOLEAN,revoked_at TIMESTAMP)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS staff_payroll_periods(id BIGINT AUTO_INCREMENT PRIMARY KEY,staff_contract_id BIGINT,period_start_at TIMESTAMP,period_end_at TIMESTAMP,gross_amount DECIMAL(18,2),adjustment_amount DECIMAL(18,2),net_amount DECIMAL(18,2),due_at TIMESTAMP,finalized_by BIGINT,finalized_at TIMESTAMP)");
        jdbc.execute("ALTER TABLE owner_platform_contracts ADD COLUMN IF NOT EXISTS approved_by_admin_id BIGINT");
        jdbc.execute("ALTER TABLE platform_payments ADD COLUMN IF NOT EXISTS id BIGINT DEFAULT 1");
        jdbc.execute("ALTER TABLE platform_payments ADD COLUMN IF NOT EXISTS provider_ref VARCHAR(100)");
        jdbc.execute("ALTER TABLE platform_payments ADD COLUMN IF NOT EXISTS verified_at TIMESTAMP");
        jdbc.execute("ALTER TABLE platform_payments ADD COLUMN IF NOT EXISTS verified_by BIGINT");
        jdbc.execute("ALTER TABLE owner_staff_contracts ADD COLUMN IF NOT EXISTS owner_signed_at TIMESTAMP");
        jdbc.update("INSERT INTO users VALUES(1,'owner','ACTIVE'),(2,'staff','ACTIVE')");
        jdbc.update("INSERT INTO platform_plans VALUES(1,'Test')");
        jdbc.update("INSERT INTO owner_platform_contracts(id,owner_user_id,plan_id,status,term_start_at,term_end_at) VALUES(1,1,1,'ACTIVE',?,?)",now.minusDays(10),now.plusDays(10));
        jdbc.update("INSERT INTO platform_invoices VALUES(1,1,'PAID',?,?,100)",now.minusDays(10),now.plusDays(2));
        jdbc.update("INSERT INTO platform_payments(invoice_id) VALUES(1)");
        jdbc.update("INSERT INTO owner_staff_contracts(id,owner_user_id,staff_user_id,start_at,end_at,agreed_rate,currency,terms,status,staff_signed_at,terminated_at) VALUES(1,1,2,?,?,100,'VND','Test','ACTIVE',?,NULL)",now.minusDays(10),now.plusDays(10),now.minusDays(10));
        jdbc.update("INSERT INTO venue_staff_assignments VALUES(1,1,true,NULL)");
        when(auth.getCurrentUserId()).thenReturn(1L);
        SecurityContextHolder.getContext().setAuthentication(new TestingAuthenticationToken("owner","unused","ROLE_OWNER"));
    }
    @AfterEach void cleanup() { SecurityContextHolder.clearContext(); }

    @Test void onlyAnUnsignedPendingOfferCanBeWithdrawn() {
        assertThrows(ConflictException.class, () -> controller.withdraw(1));
        jdbc.update("UPDATE owner_staff_contracts SET status='OFFERED', staff_signed_at=NULL WHERE id=1");
        assertThrows(ConflictException.class, () -> controller.terminate(1));
        controller.withdraw(1);
        assertEquals("WITHDRAWN", jdbc.queryForObject("SELECT status FROM owner_staff_contracts WHERE id=1", String.class));
        assertThrows(ConflictException.class, () -> controller.withdraw(1));
    }

    @Test void blockedStaffCanBeTerminatedAndAssignmentsAreRevoked() {
        jdbc.update("UPDATE users SET status='INACTIVE' WHERE id=2");
        controller.terminate(1);
        assertEquals("TERMINATED",jdbc.queryForObject("SELECT status FROM owner_staff_contracts WHERE id=1",String.class));
        assertFalse(jdbc.queryForObject("SELECT is_active FROM venue_staff_assignments WHERE id=1",Boolean.class));
        assertEquals(1L,jdbc.queryForObject("SELECT COUNT(*) FROM owner_staff_contracts",Long.class));
    }
    @Test void futurePayrollIsRejectedAndCompletedPeriodCanBeFinalized() {
        var future = new OwnerContractController.Payroll(now.minusDays(1).toInstant(ZoneOffset.UTC),now.plusDays(1).toInstant(ZoneOffset.UTC),now.plusDays(2).toInstant(ZoneOffset.UTC),BigDecimal.TEN,BigDecimal.ZERO);
        assertThrows(ConflictException.class,() -> controller.finalizePayroll(1,future));
        assertEquals(0L,jdbc.queryForObject("SELECT COUNT(*) FROM staff_payroll_periods",Long.class));
        var completed = new OwnerContractController.Payroll(now.minusDays(2).toInstant(ZoneOffset.UTC),now.minusDays(1).toInstant(ZoneOffset.UTC),now.plusDays(1).toInstant(ZoneOffset.UTC),BigDecimal.TEN,BigDecimal.ZERO);
        controller.finalizePayroll(1,completed);
        assertEquals(1L,jdbc.queryForObject("SELECT COUNT(*) FROM staff_payroll_periods",Long.class));
    }
    @Test void expiredPlatformContractIsDisplayedExpiredAndCannotOperate() {
        jdbc.update("UPDATE owner_platform_contracts SET term_end_at=? WHERE id=1",now.minusSeconds(1));
        assertEquals("EXPIRED",controller.billing().getFirst().get("status"));
        assertEquals(false,controller.entitlement().get("allowed"));
    }
    @Test void unpaidCurrentPeriodIsNotDisplayedActive() {
        jdbc.update("UPDATE platform_invoices SET period_end_at=? WHERE id=1",now.minusSeconds(1));
        assertEquals("PAST_DUE",controller.billing().getFirst().get("status"));
        assertEquals(false,controller.entitlement().get("allowed"));
    }
    @Test void futurePaidContractIsDisplayedScheduled() {
        jdbc.update("UPDATE owner_platform_contracts SET term_start_at=? WHERE id=1",now.plusDays(1));
        assertEquals("SCHEDULED",controller.billing().getFirst().get("status"));
        assertEquals(false,controller.entitlement().get("allowed"));
    }
    @Test void staffHistoryShowsEndedWithoutDestroyingStoredState() {
        jdbc.update("UPDATE owner_staff_contracts SET end_at=? WHERE id=1",now.minusSeconds(1));
        var contract=controller.ownerStaff().getFirst();
        assertEquals("ENDED",contract.get("status"));
        assertEquals("ACTIVE",contract.get("stored_status"));
    }
    @Test void entitlementExpiresAtEarlierOfContractAndPaidPeriod() {
        var access=controller.entitlement();
        assertEquals(true,access.get("allowed"));
        assertEquals(now.plusDays(2).toInstant(ZoneOffset.UTC),Instant.parse((String)access.get("validUntil")));
        jdbc.update("DELETE FROM platform_payments");
        assertEquals(false,controller.entitlement().get("allowed"));
    }
}
