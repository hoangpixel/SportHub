ALTER TABLE platform_plans
    ADD COLUMN terms TEXT NULL,
    ADD COLUMN terms_version VARCHAR(40) NULL,
    ADD COLUMN terms_hash CHAR(64) NULL,
    ADD COLUMN max_venues INT NULL,
    ADD COLUMN max_staff INT NULL;

UPDATE platform_plans SET terms='Owner chỉ được vận hành cơ sở trong phạm vi được cấp khi hợp đồng và kỳ phí đã đối soát còn hiệu lực. Owner chịu trách nhiệm về thông tin cơ sở, phân công nhân viên và bảo mật dữ liệu khách hàng. Hạn mức cơ sở, nhân viên và mức phí áp dụng theo gói đã đăng ký. Lịch sử hợp đồng và nghĩa vụ đã phát sinh được giữ lại khi hợp đồng kết thúc.', terms_version='1';
UPDATE platform_plans SET terms_hash=SHA2(terms,256);

ALTER TABLE owner_platform_contracts
    ADD COLUMN terms_snapshot TEXT NULL,
    ADD COLUMN terms_version VARCHAR(40) NULL,
    ADD COLUMN terms_hash CHAR(64) NULL,
    ADD COLUMN terms_accepted_at DATETIME(6) NULL,
    ADD COLUMN max_venues INT NULL,
    ADD COLUMN max_staff INT NULL;

-- Existing contracts retain their actual acceptance history. Do not fabricate consent.
-- NULL limits mean unlimited, preserving the previously agreed legacy entitlements.
ALTER TABLE platform_plans
    ADD CONSTRAINT ck_plan_limits CHECK ((max_venues IS NULL OR max_venues>=0) AND (max_staff IS NULL OR max_staff>=0));
ALTER TABLE owner_platform_contracts
    ADD CONSTRAINT ck_contract_limits CHECK ((max_venues IS NULL OR max_venues>=0) AND (max_staff IS NULL OR max_staff>=0));
