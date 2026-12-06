package com.sporthub.service;

import lombok.RequiredArgsConstructor;
import lombok.extern.slf4j.Slf4j;
import org.springframework.boot.autoconfigure.condition.ConditionalOnProperty;
import org.springframework.context.annotation.Configuration;
import org.springframework.jdbc.core.JdbcTemplate;
import org.springframework.scheduling.annotation.EnableScheduling;
import org.springframework.scheduling.annotation.Scheduled;

@Configuration(proxyBeanMethods=false)
@EnableScheduling
@ConditionalOnProperty(name="sporthub.contracts.scheduler.enabled",havingValue="true",matchIfMissing=true)
@RequiredArgsConstructor
@Slf4j
public class StaffContractScheduler {
    private final JdbcTemplate jdbc;
    private final StaffContractActivationService lifecycle;
    private long afterId;
    @Scheduled(initialDelayString="${sporthub.contracts.scheduler.delay-ms:30000}",fixedDelayString="${sporthub.contracts.scheduler.delay-ms:30000}")
    public void tick() {
        try {
            var now=java.time.LocalDateTime.now(java.time.ZoneOffset.UTC);
            var ids=jdbc.queryForList("""
                SELECT id FROM owner_staff_contracts WHERE id>? AND ((status='SCHEDULED' AND start_at<=?)
                  OR (status IN ('ACTIVE','OFFERED') AND end_at<=?)) ORDER BY id LIMIT 200
                """,Long.class,afterId,now,now);
            if (ids.isEmpty()) afterId=0;
            for (long id:ids) {
                afterId=id;
                try { lifecycle.advance(id); }
                catch (RuntimeException failure) { log.warn("Cannot advance staff contract {}: {}",id,failure.getClass().getSimpleName()); }
            }
        } catch (RuntimeException failure) { log.warn("Staff contract scheduler unavailable: {}",failure.getClass().getSimpleName()); }
    }
}
