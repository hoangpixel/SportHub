using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SportHub.API.Data;

namespace SportHub.API.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261124120000_AllowVoidExpiredUpcomingRankSeason")]
public sealed class AllowVoidExpiredUpcomingRankSeason : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE RankSeasonVoidAudits DROP CHECK CK_VoidAudit_Decision,
                ADD CONSTRAINT CK_VoidAudit_Decision CHECK (BINARY `PolicyId`='EMPTY_SEASON_VOID_V1' AND ((BINARY `PreviousStatus`='CLOSING' AND `PreviousVersion`>0 AND BINARY `EmptyClassification` IN ('A','B','C')) OR (BINARY `PreviousStatus`='UPCOMING' AND `PreviousVersion`=1 AND BINARY `EmptyClassification`='B')))
            """);
        migrationBuilder.Sql("""
            ALTER TABLE RankSeasons DROP CHECK CK_RankSeasons_VoidedAt,
                ADD CONSTRAINT CK_RankSeasons_VoidedAt CHECK ((`Status` = 'VOIDED' AND `VoidedAt` IS NOT NULL AND `VoidedAt` >= `EndAt`) OR (`Status` <> 'VOIDED' AND `VoidedAt` IS NULL))
            """);
        migrationBuilder.Sql("DROP TRIGGER IF EXISTS TR_VoidAudit_Insert");
        migrationBuilder.Sql("""
            CREATE TRIGGER TR_VoidAudit_Insert BEFORE INSERT ON RankSeasonVoidAudits FOR EACH ROW
            BEGIN
              IF NOT EXISTS(SELECT 1 FROM RankSeasons s WHERE s.Id=NEW.SeasonId AND s.SportId=NEW.SportId
                AND s.Status=NEW.PreviousStatus AND s.Version=NEW.PreviousVersion
                AND NEW.VoidedAt>=s.EndAt AND s.ResultSequence=0 AND s.ClosedAt IS NULL AND s.VoidedAt IS NULL
                AND ((s.Status='CLOSING' AND s.EnrollmentActivatedAt IS NOT NULL)
                  OR (s.Status='UPCOMING' AND s.Version=1 AND s.EnrollmentActivatedAt IS NULL
                    AND NOT EXISTS(SELECT 1 FROM UserSeasonEnrollments e WHERE e.SeasonId=s.Id))))
                OR EXISTS(SELECT 1 FROM UserSeasonRankResults r WHERE r.SeasonId=NEW.SeasonId)
                OR EXISTS(SELECT 1 FROM matches m WHERE m.rank_season_id=NEW.SeasonId) THEN
                SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='VOID audit requires an ended empty season';
              END IF;
            END
            """);
        migrationBuilder.Sql("DROP TRIGGER IF EXISTS TR_RankSeasons_VoidDecision");
        migrationBuilder.Sql("""
            CREATE TRIGGER TR_RankSeasons_VoidDecision BEFORE UPDATE ON RankSeasons FOR EACH ROW
            BEGIN
              IF OLD.Status='VOIDED' THEN
                SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='VOIDED Season is terminal and immutable';
              END IF;
              IF NEW.Status='VOIDED' AND (OLD.Status NOT IN ('CLOSING','UPCOMING') OR NEW.Version<>OLD.Version+1
                OR NOT(OLD.Id <=> NEW.Id) OR NOT(OLD.SportId <=> NEW.SportId)
                OR NOT(OLD.SeasonNumber <=> NEW.SeasonNumber) OR NOT(OLD.StartAt <=> NEW.StartAt) OR NOT(OLD.EndAt <=> NEW.EndAt)
                OR NOT(OLD.EnrollmentActivatedAt <=> NEW.EnrollmentActivatedAt)
                OR NEW.ResultSequence<>0 OR NEW.ClosedAt IS NOT NULL
                OR NOT EXISTS(SELECT 1 FROM RankSeasonVoidAudits a WHERE a.SeasonId=OLD.Id AND a.SportId=OLD.SportId
                  AND a.PreviousStatus=OLD.Status AND a.PreviousVersion=OLD.Version
                  AND a.VoidedAt=NEW.VoidedAt AND a.PolicyId='EMPTY_SEASON_VOID_V1')) THEN
                SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='VOID transition requires its matching immutable audit';
              END IF;
            END
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Previously cancelled seasons may not have activation evidence.");
}
