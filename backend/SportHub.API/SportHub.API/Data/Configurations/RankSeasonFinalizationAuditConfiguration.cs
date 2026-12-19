using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class RankSeasonFinalizationAuditConfiguration : IEntityTypeConfiguration<RankSeasonFinalizationAudit>
{
    public void Configure(EntityTypeBuilder<RankSeasonFinalizationAudit> e)
    {
        e.ToTable("RankSeasonFinalizationAudits", t =>
        {
            t.HasCheckConstraint("CK_FinalizeAudit_Decision", "BINARY `PolicyId`='RANK_SEASON_FINALIZATION_V1' AND BINARY `Outcome`='FINALIZED' AND `PreviousVersion`>0 AND `NewVersion`=CAST(`PreviousVersion` AS SIGNED)+1 AND `SnapshotCount`>0");
            t.HasCheckConstraint("CK_FinalizeAudit_Fingerprints", "REGEXP_LIKE(`EvidenceFingerprint`,'^[0-9A-F]{64}$','c') AND REGEXP_LIKE(`SnapshotFingerprint`,'^[0-9A-F]{64}$','c')");
            t.HasCheckConstraint("CK_FinalizeAudit_SourceActor", "(BINARY `Source`='MANUAL' AND `ActorUserId` IS NOT NULL AND `ActorUserId`>0) OR (BINARY `Source`='SCHEDULER' AND `ActorUserId` IS NULL)");
        });
        e.HasKey(x => x.Id);
        e.HasIndex(x => x.SeasonId).IsUnique();
        e
            .Property(x => x.PolicyId)
            .HasMaxLength(50)
            .IsRequired();
        e
            .Property(x => x.Outcome)
            .HasMaxLength(20)
            .IsRequired();
        e
            .Property(x => x.Source)
            .HasMaxLength(12)
            .HasDefaultValue("MANUAL")
            .IsRequired();
        e
            .Property(x => x.EvidenceFingerprint)
            .HasMaxLength(64)
            .IsRequired();
        e
            .Property(x => x.SnapshotFingerprint)
            .HasMaxLength(64)
            .IsRequired();
        e
            .Property(x => x.FinalizedAt)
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
