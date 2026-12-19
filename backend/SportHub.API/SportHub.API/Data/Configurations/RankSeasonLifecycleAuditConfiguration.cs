using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class RankSeasonLifecycleAuditConfiguration : IEntityTypeConfiguration<RankSeasonLifecycleAudit>
{
    public void Configure(EntityTypeBuilder<RankSeasonLifecycleAudit> e)
    {
        e.ToTable("RankSeasonLifecycleAudits", t =>
        {
            t.HasCheckConstraint("CK_LifecycleAudit_Source", "(BINARY `Source`='MANUAL' AND `ActorUserId` IS NOT NULL) OR (BINARY `Source`='SCHEDULER' AND `ActorUserId` IS NULL AND `PreviousStatus` IS NOT NULL)");
            t.HasCheckConstraint("CK_LifecycleAudit_Transition", "(`PreviousStatus` IS NULL AND BINARY `NewStatus`='UPCOMING' AND `PreviousVersion`=0 AND `NewVersion`=1) OR (`PreviousStatus` IS NOT NULL AND `PreviousVersion`>0 AND `NewVersion`=CAST(`PreviousVersion` AS SIGNED)+1 AND ((BINARY `PreviousStatus`='UPCOMING' AND BINARY `NewStatus`='ACTIVE') OR (BINARY `PreviousStatus`='ACTIVE' AND BINARY `NewStatus`='CLOSING')))");
        });
        e.HasKey(x => x.Id);
        e.Property(x => x.PreviousStatus).HasMaxLength(30);
        e
            .Property(x => x.NewStatus)
            .HasMaxLength(30)
            .IsRequired();
        e
            .Property(x => x.Source)
            .HasMaxLength(20)
            .IsRequired();
        e
            .Property(x => x.OccurredAt)
            .HasColumnType("datetime(6)")
            .HasConversion(RankSeasonConfiguration.UtcTimestamp);
        e.HasIndex(x => new
        {
            x.SeasonId,
            x.NewStatus
        }).IsUnique();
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
