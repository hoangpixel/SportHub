package com.sporthub.controller;

import com.sporthub.exception.ConflictException;
import com.sporthub.exception.ResourceNotFoundException;
import com.sporthub.security.AuthHelper;
import com.sporthub.service.ContractScope;
import org.junit.jupiter.api.AfterEach;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.beans.factory.annotation.Autowired;
import org.springframework.boot.test.autoconfigure.jdbc.JdbcTest;
import org.springframework.boot.test.context.TestConfiguration;
import org.springframework.boot.test.mock.mockito.MockBean;
import org.springframework.context.annotation.Import;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.security.access.AccessDeniedException;
import org.springframework.security.authentication.TestingAuthenticationToken;
import org.springframework.security.config.annotation.method.configuration.EnableMethodSecurity;
import org.springframework.security.core.context.SecurityContextHolder;

import static org.junit.jupiter.api.Assertions.*;

@JdbcTest(properties = {"spring.flyway.enabled=false", "spring.sql.init.mode=never"})
@Import({OwnerContractController.class, PlatformContractDeleteTest.Security.class})
class PlatformContractDeleteTest {
    @TestConfiguration
    @EnableMethodSecurity
    static class Security {}

    @Autowired JdbcTemplate jdbc;
    @Autowired OwnerContractController controller;
    @MockBean AuthHelper auth;
    @MockBean ContractScope scope;

    @BeforeEach
    void setup() {
        jdbc.execute("CREATE TABLE IF NOT EXISTS owner_platform_contracts(id BIGINT PRIMARY KEY,status VARCHAR(24))");
        jdbc.execute("CREATE TABLE IF NOT EXISTS platform_invoices(id BIGINT PRIMARY KEY,contract_id BIGINT REFERENCES owner_platform_contracts(id),status VARCHAR(20))");
        jdbc.execute("CREATE TABLE IF NOT EXISTS platform_payments(id BIGINT PRIMARY KEY,invoice_id BIGINT REFERENCES platform_invoices(id))");
        SecurityContextHolder.getContext().setAuthentication(new TestingAuthenticationToken("admin", "unused", "ROLE_ADMIN"));
        jdbc.update("INSERT INTO owner_platform_contracts VALUES (1,'PENDING_APPROVAL')");
        jdbc.update("INSERT INTO owner_platform_contracts VALUES (2,'ACTIVE')");
    }

    @AfterEach void cleanup() { SecurityContextHolder.clearContext(); }

    @Test void deletesPendingContractAndPreservesOtherContracts() {
        assertEquals(204, controller.deletePlatformContract(1).getStatusCode().value());
        assertEquals(0L, jdbc.queryForObject("SELECT COUNT(*) FROM owner_platform_contracts WHERE id=1", Long.class));
        assertEquals(1L, jdbc.queryForObject("SELECT COUNT(*) FROM owner_platform_contracts WHERE id=2", Long.class));
    }

    @Test void deletesUnpaidInvoicesWithUnusedContract() {
        jdbc.update("UPDATE owner_platform_contracts SET status='PENDING_PAYMENT' WHERE id=1");
        jdbc.update("INSERT INTO platform_invoices VALUES (10,1,'UNPAID')");
        controller.deletePlatformContract(1);
        assertEquals(0L, jdbc.queryForObject("SELECT COUNT(*) FROM platform_invoices", Long.class));
    }

    @Test void allowsRejectedContractWithoutTransactions() {
        jdbc.update("UPDATE owner_platform_contracts SET status='REJECTED' WHERE id=1");
        assertEquals(204, controller.deletePlatformContract(1).getStatusCode().value());
    }

    @Test void neverDeletesActiveOrEndedContractsEvenWithoutInvoices() {
        assertThrows(ConflictException.class, () -> controller.deletePlatformContract(2));
        jdbc.update("UPDATE owner_platform_contracts SET status='TERMINATED' WHERE id=1");
        assertThrows(ConflictException.class, () -> controller.deletePlatformContract(1));
    }

    @Test void rejectsPaidInvoiceAndRetainsHistory() {
        jdbc.update("INSERT INTO platform_invoices VALUES (10,1,'PAID')");
        assertThrows(ConflictException.class, () -> controller.deletePlatformContract(1));
        assertEquals(1L, jdbc.queryForObject("SELECT COUNT(*) FROM platform_invoices", Long.class));
    }

    @Test void rejectsPaymentEvenWhenInvoiceIsMarkedUnpaid() {
        jdbc.update("INSERT INTO platform_invoices VALUES (10,1,'UNPAID')");
        jdbc.update("INSERT INTO platform_payments VALUES (20,10)");
        assertThrows(ConflictException.class, () -> controller.deletePlatformContract(1));
        assertEquals(1L, jdbc.queryForObject("SELECT COUNT(*) FROM platform_payments", Long.class));
    }

    @Test void ownerCannotDeleteAndMissingContractIsNotFound() {
        assertThrows(ResourceNotFoundException.class, () -> controller.deletePlatformContract(999));
        SecurityContextHolder.getContext().setAuthentication(new TestingAuthenticationToken("owner", "unused", "ROLE_OWNER"));
        assertThrows(AccessDeniedException.class, () -> controller.deletePlatformContract(1));
    }
}
