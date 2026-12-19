using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class RankSeasonVoidAuditConfiguration : IEntityTypeConfiguration<RankSeasonVoidAudit>
{
    public void Configure(EntityTypeBuilder<RankSeasonVoidAudit> e)
    {
        e.ToTable("RankSeasonVoidAudits", t =>
        {
            t.HasCheckConstraint("CK_VoidAudit_Decision", "BINARY `PolicyId`='EMPTY_SEASON_VOID_V1' AND ((BINARY `PreviousStatus`='CLOSING' AND `PreviousVersion`>0 AND BINARY `EmptyClassification` IN ('A','B','C')) OR (BINARY `PreviousStatus`='UPCOMING' AND `PreviousVersion`=1 AND BINARY `EmptyClassification`='B'))");
            t.HasCheckConstraint("CK_VoidAudit_Reason", "CHAR_LENGTH(TRIM(`Reason`)) BETWEEN 1 AND 500");
            t.HasCheckConstraint("CK_VoidAudit_Time", "`CreatedAt`=`VoidedAt`");
            t.HasCheckConstraint("CK_VoidAudit_Fingerprint", "CHAR_LENGTH(`EvidenceFingerprint`)=64 AND `EvidenceFingerprint` REGEXP '^[0-9A-Fa-f]{64}$'");
        });
        e.HasKey(x => x.Id);
        e.HasIndex(x => x.SeasonId).IsUnique();
        e
            .Property(x => x.PreviousStatus)
            .HasMaxLength(30)
            .IsRequired();
        e
            .Property(x => x.PolicyId)
            .HasMaxLength(50)
            .IsRequired();
        e
            .Property(x => x.EmptyClassification)
            .HasMaxLength(1)
            .IsRequired();
        e
            .Property(x => x.Reason)
            .HasMaxLength(500)
            .IsRequired();
        e
            .Property(x => x.EvidenceFingerprint)
            .HasMaxLength(64)
            .IsRequired();
        e
            .Property(x => x.VoidedAt)
            .HasColumnType("datetime(6)")
            .HasConversion(RankSeasonConfiguration.UtcTimestamp);
        e
            .Property(x => x.CreatedAt)
            .HasColumnType("datetime(6)")
            .HasConversion(RankSeasonConfiguration.UtcTimestamp);
        e
            .HasOne<RankSeason>()
            .WithMany()
            .HasForeignKey(x => new
            {
                x.SeasonId,
                x.SportId
            })
            .HasPrincipalKey(x => new
            {
                x.Id,
                x.SportId
            })
            .OnDelete(DeleteBehavior.Restrict);
        e
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
