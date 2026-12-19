package com.sporthub.controller;

import com.sporthub.service.*;
import com.sporthub.security.AuthHelper;
import com.sporthub.exception.ConflictException;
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
import org.springframework.test.context.transaction.BeforeTransaction;
import java.time.*;
import java.math.BigDecimal;
import java.util.Map;
import static org.junit.jupiter.api.Assertions.*;
import static org.mockito.Mockito.when;

@JdbcTest(properties={"spring.flyway.enabled=false","spring.sql.init.mode=never"})
@Import({OwnerContractController.class,ContractChoiceController.class,ContractScope.class,StaffContractActivationService.class,ContractBusinessRulesTest.Security.class})
class ContractBusinessRulesTest {
    @TestConfiguration @EnableMethodSecurity static class Security {}
    @Autowired JdbcTemplate jdbc;
    @Autowired OwnerContractController controller;
    @Autowired ContractChoiceController choices;
    @Autowired ContractScope scope;
    @Autowired StaffContractActivationService activation;
    @MockBean AuthHelper auth;
    private final LocalDateTime now=LocalDateTime.now(ZoneOffset.UTC).truncatedTo(java.time.temporal.ChronoUnit.MICROS);

    @BeforeTransaction void schema() {
        jdbc.execute("CREATE TABLE IF NOT EXISTS users(id BIGINT PRIMARY KEY,username VARCHAR(40),status VARCHAR(20))");
        jdbc.execute("CREATE TABLE IF NOT EXISTS platform_plans(id BIGINT AUTO_INCREMENT PRIMARY KEY,code VARCHAR(40),name VARCHAR(100),fee_amount DECIMAL(18,2),billing_cycle VARCHAR(10),currency VARCHAR(3),is_active BOOLEAN DEFAULT TRUE,terms VARCHAR(12000),terms_version VARCHAR(40),terms_hash VARCHAR(64),max_venues INT,max_staff INT)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS owner_platform_contracts(id BIGINT AUTO_INCREMENT PRIMARY KEY,owner_user_id BIGINT,plan_id BIGINT,term_start_at TIMESTAMP,term_end_at TIMESTAMP,agreed_fee DECIMAL(18,2),currency VARCHAR(3),billing_cycle VARCHAR(10),status VARCHAR(24),owner_accepted_at TIMESTAMP,approved_by_admin_id BIGINT,admin_approved_at TIMESTAMP,terms_snapshot VARCHAR(12000),terms_version VARCHAR(40),terms_hash VARCHAR(64),terms_accepted_at TIMESTAMP,max_venues INT,max_staff INT)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS platform_invoices(id BIGINT AUTO_INCREMENT PRIMARY KEY,contract_id BIGINT,period_start_at TIMESTAMP,period_end_at TIMESTAMP,amount_due DECIMAL(18,2),status VARCHAR(20))");
        jdbc.execute("CREATE TABLE IF NOT EXISTS platform_payments(id BIGINT PRIMARY KEY,invoice_id BIGINT,amount DECIMAL(18,2),currency VARCHAR(3),provider_ref VARCHAR(100),verified_by BIGINT,verified_at TIMESTAMP)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS user_profiles(user_id BIGINT PRIMARY KEY,full_name VARCHAR(100))");
        jdbc.execute("CREATE TABLE IF NOT EXISTS roles(id BIGINT PRIMARY KEY,name VARCHAR(30))");
        jdbc.execute("CREATE TABLE IF NOT EXISTS user_roles(user_id BIGINT,role_id BIGINT)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS bookings(id BIGINT PRIMARY KEY,user_id BIGINT)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS courts(id BIGINT PRIMARY KEY,venue_id BIGINT)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS booking_details(id BIGINT PRIMARY KEY,booking_id BIGINT,court_id BIGINT)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS venues(id BIGINT PRIMARY KEY,owner_id BIGINT,name VARCHAR(100),status VARCHAR(20))");
        jdbc.execute("CREATE TABLE IF NOT EXISTS owner_staff_contracts(id BIGINT PRIMARY KEY,owner_user_id BIGINT,staff_user_id BIGINT,start_at TIMESTAMP,end_at TIMESTAMP,status VARCHAR(20),staff_signed_at TIMESTAMP)");
        jdbc.execute("CREATE TABLE IF NOT EXISTS venue_staff_assignments(id BIGINT PRIMARY KEY,staff_contract_id BIGINT,is_active BOOLEAN,revoked_at TIMESTAMP,venue_id BIGINT,user_id BIGINT)");
    }
    @BeforeEach void setup() {
        jdbc.update("INSERT INTO users VALUES(1,'owner','ACTIVE'),(2,'staff','ACTIVE'),(3,'admin','ACTIVE')");
        when(auth.getCurrentUserId()).thenReturn(1L);
        role("ADMIN");
    }
    @AfterEach void cleanup() { SecurityContextHolder.clearContext(); }
    private void role(String role) { SecurityContextHolder.getContext().setAuthentication(new TestingAuthenticationToken("test","unused","ROLE_"+role)); }
    private OwnerContractController.Plan plan(String terms,String version,Integer venues,Integer staff) {
        return new OwnerContractController.Plan("Plan",new BigDecimal("100"),"MONTHLY","VND",terms,version,venues,staff);
    }
    private Map<String,Object> createPlan(Integer venues,Integer staff) {
        role("ADMIN");controller.plan(plan("Terms A","1",venues,staff));return controller.plans().getFirst();
    }
    private long subscribe(Map<String,Object> plan,boolean consent) {
        role("OWNER");controller.requestContract(new OwnerContractController.PlatformRequest(((Number)plan.get("id")).longValue(),now.minusDays(1).toInstant(ZoneOffset.UTC),1,consent,(String)plan.get("terms_hash"),(String)plan.get("selection_hash")));
        return jdbc.queryForObject("SELECT MAX(id) FROM owner_platform_contracts",Long.class);
    }
    private long entitled(Integer venues,Integer staff) {
        long id=subscribe(createPlan(venues,staff),true);
        jdbc.update("UPDATE owner_platform_contracts SET status='ACTIVE' WHERE id=?",id);
        jdbc.update("INSERT INTO platform_invoices(id,contract_id,status,period_start_at,period_end_at,amount_due) VALUES(1,?,'PAID',?,?,100)",id,now.minusDays(1),now.plusDays(10));
        jdbc.update("INSERT INTO platform_payments(id,invoice_id) VALUES(1,1)");return id;
    }
    private void employment(long id,long staff,String status,LocalDateTime start,LocalDateTime end) {
        jdbc.update("INSERT INTO owner_staff_contracts VALUES(?,1,?,?,?,?,?)",id,staff,start,end,status,now.minusDays(2));
    }
    @Test void planCodesAreGeneratedAndPreservedOnEdit() {
        controller.plan(plan("Terms A", "1", 1, 1));
        controller.plan(plan("Terms A", "1", 1, 1));
        var plans = controller.plans();
        var first = plans.get(0);
        String code = (String) first.get("code");
        assertTrue(code.matches("PLAN-[0-9a-f]{32}"));
        assertTrue(!code.equals(plans.get(1).get("code")));

        controller.editPlan(((Number) first.get("id")).longValue(), plan("Terms B", "2", 2, 2));
        assertEquals(code, controller.plans().get(0).get("code"));
    }
    @Test void termUsesCalendarMonthsInVietnamForAnEarlyMorningStart() {
        var plan = createPlan(1, 1);
        var start = LocalDateTime.parse("2027-01-30T19:00:00").toInstant(ZoneOffset.UTC);
        role("OWNER");
        controller.requestContract(new OwnerContractController.PlatformRequest(
            ((Number) plan.get("id")).longValue(), start, 1, true,
            (String) plan.get("terms_hash"), (String) plan.get("selection_hash")));
        var end = jdbc.queryForObject("SELECT term_end_at FROM owner_platform_contracts", LocalDateTime.class);
        assertEquals(LocalDateTime.parse("2027-02-27T19:00:00"), end);
    }
    @Test void consentAndCurrentQuoteAreRequiredAndSignedSnapshotSurvivesPlanEditing() {
        var p=createPlan(2,3);
        assertThrows(ConflictException.class,()->subscribe(p,false));
        long id=subscribe(p,true);
        role("ADMIN");controller.editPlan(((Number)p.get("id")).longValue(),plan("Terms B","2",9,9));
        var saved=jdbc.queryForMap("SELECT * FROM owner_platform_contracts WHERE id=?",id);
        assertEquals("Terms A",saved.get("terms_snapshot"));assertEquals("1",saved.get("terms_version"));
        assertEquals(2,((Number)saved.get("max_venues")).intValue());assertNotNull(saved.get("terms_accepted_at"));
        assertThrows(ConflictException.class,()->subscribe(p,true));
    }
    @Test void changedPriceRequiresNewConsentEvenIfTermsTextIsUnchanged() {
        var p=createPlan(1,1);
        jdbc.update("UPDATE platform_plans SET fee_amount=200");
        assertThrows(ConflictException.class,()->subscribe(p,true));
    }
    @Test void zeroVenueLimitAndExistingUsageAreEnforced() {
        entitled(0,2);
        assertThrows(ConflictException.class,()->scope.requireVenueCapacity(1,null));
        jdbc.update("UPDATE owner_platform_contracts SET max_venues=1");
        scope.requireVenueCapacity(1,null);
        jdbc.update("INSERT INTO venues(id,owner_id) VALUES(1,1)");
        assertThrows(ConflictException.class,()->scope.requireVenueCapacity(1,null));
        scope.requireVenueCapacity(1,1L);
    }
    @Test void smallerPlanCannotBeSignedWhenExistingVenuesExceedIt() {
        var p=createPlan(1,null);jdbc.update("INSERT INTO venues(id,owner_id) VALUES(1,1),(2,1)");
        assertThrows(ConflictException.class,()->subscribe(p,true));
    }
    @Test void staffQuotaCountsConcurrentIntervalsAndAllowsAdjacentContracts() {
        entitled(2,1);
        employment(1,2,"ACTIVE",now.minusDays(1),now.plusDays(1));
        assertThrows(ConflictException.class,()->scope.requireStaffCapacity(1,2,now,now.plusDays(2)));
        scope.requireStaffCapacity(1,2,now.plusDays(1),now.plusDays(2));
    }
    @Test void schedulerActivatesSignedDueContractAndEndsExpiredOneWithoutDeletingHistory() {
        entitled(2,2);
        employment(1,2,"SCHEDULED",now.minusHours(1),now.plusDays(1));
        activation.advance(1);assertEquals("ACTIVE",jdbc.queryForObject("SELECT status FROM owner_staff_contracts WHERE id=1",String.class));
        jdbc.update("INSERT INTO venue_staff_assignments(id,staff_contract_id,is_active,revoked_at) VALUES(1,1,true,NULL)");
        jdbc.update("UPDATE owner_staff_contracts SET end_at=? WHERE id=1",now.minusMinutes(1));
        activation.advance(1);assertEquals("ENDED",jdbc.queryForObject("SELECT status FROM owner_staff_contracts WHERE id=1",String.class));
        assertFalse(jdbc.queryForObject("SELECT is_active FROM venue_staff_assignments WHERE id=1",Boolean.class));
    }
    @Test void schedulerDoesNotActivateWithoutOwnerEntitlementOrWhenStaffIsInactive() {
        entitled(2,1);employment(1,2,"SCHEDULED",now.minusHours(1),now.plusDays(1));
        jdbc.update("DELETE FROM platform_payments");activation.advance(1);
        assertEquals("SCHEDULED",jdbc.queryForObject("SELECT status FROM owner_staff_contracts WHERE id=1",String.class));
        jdbc.update("INSERT INTO platform_payments(id,invoice_id) VALUES(1,1)");jdbc.update("UPDATE users SET status='INACTIVE' WHERE id=2");activation.advance(1);
        assertEquals("SCHEDULED",jdbc.queryForObject("SELECT status FROM owner_staff_contracts WHERE id=1",String.class));
    }
    @Test void selectionListsOnlyExposeAssignedVenuesAndCustomersWhoBookedAtThisOwner() {
        entitled(3,3);
        employment(1,2,"ACTIVE",now.minusDays(1),now.plusDays(1));
        jdbc.update("INSERT INTO venues(id,owner_id,name,status) VALUES(10,1,'Own venue','ACTIVE'),(20,3,'Other venue','ACTIVE')");
        jdbc.update("INSERT INTO venue_staff_assignments(id,staff_contract_id,is_active,venue_id,user_id) VALUES(1,1,true,10,2)");
        jdbc.update("INSERT INTO users VALUES(4,'customerA','ACTIVE'),(5,'customerB','ACTIVE')");
        jdbc.update("INSERT INTO user_profiles VALUES(2,'Staff name')");
        jdbc.update("INSERT INTO roles VALUES(1,'STAFF'),(2,'USER')");
        jdbc.update("INSERT INTO user_roles VALUES(2,1),(4,2),(5,2)");
        jdbc.update("INSERT INTO courts VALUES(10,10),(20,20)");
        jdbc.update("INSERT INTO bookings VALUES(1,4),(2,5)");
        jdbc.update("INSERT INTO booking_details VALUES(1,1,10),(2,2,20)");
        role("OWNER");
        assertEquals(2L,((Number)choices.staff("Staff name").getFirst().get("id")).longValue());
        assertEquals(10L,((Number)choices.venues(1).getFirst().get("id")).longValue());
        assertEquals(4L,((Number)choices.customers(10,"").getFirst().get("id")).longValue());
        assertEquals(1,choices.customers(10,"").size());
        assertThrows(com.sporthub.exception.ForbiddenException.class,()->choices.customers(20,""));
    }
}
