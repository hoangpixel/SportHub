using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class SupportNotificationDeliveryConfiguration : IEntityTypeConfiguration<SupportNotificationDelivery>
{
    public void Configure(EntityTypeBuilder<SupportNotificationDelivery> builder)
    {
        builder.ToTable("SupportNotificationDeliveries", t =>
        {
            t.HasCheckConstraint("CK_SupportDelivery_Channel", "`Channel` IN ('REALTIME','EMAIL')");
            t.HasCheckConstraint("CK_SupportDelivery_State", "`Attempts` >= 0 AND `Status` IN ('PENDING','LEASED','SENDING','AWAITING_ACK','SENT','SUPPRESSED','FAILED','AMBIGUOUS')");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Channel).HasMaxLength(8).UseCollation("utf8mb4_bin");
        builder.Property(x => x.Status).HasMaxLength(16).UseCollation("utf8mb4_bin");
        builder.Property(x => x.LeaseOwner).HasMaxLength(32).UseCollation("utf8mb4_bin");
        builder.Property(x => x.LastError).HasMaxLength(40);
        builder.HasIndex(x => new
        {
            x.MessageId,
            x.RecipientUserId,
            x.Channel
        }).IsUnique();
        builder.HasIndex(x => new
        {
            x.Status,
            x.NextAttemptAt,
            x.Id
        });
        builder.HasIndex(x => new
        {
            x.Status,
            x.LeaseExpiresAt
        });
        builder
            .HasOne(x => x.Outbox)
            .WithMany()
            .HasForeignKey(x => new
            {
                x.OutboxId,
                x.MessageId
            })
            .HasPrincipalKey(x => new
            {
                x.Id,
                x.MessageId
            })
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.RecipientUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
