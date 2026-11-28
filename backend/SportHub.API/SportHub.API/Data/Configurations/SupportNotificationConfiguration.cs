using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public static class SupportNotificationConfiguration
{
    public static void Configure(ModelBuilder model)
    {
        var o = model.Entity<SupportNotificationOutbox>();
        o.ToTable("SupportNotificationOutbox", t => t.HasCheckConstraint("CK_SupportOutbox_State", "`State` IN ('PENDING','EXPANDED')"));
        o.HasKey(x => x.Id);
        o.Property(x => x.EventId).HasMaxLength(32).UseCollation("utf8mb4_bin");
        o.Property(x => x.EventType).HasMaxLength(40).UseCollation("utf8mb4_bin");
        o.Property(x => x.State).HasMaxLength(16).UseCollation("utf8mb4_bin");
        o.HasIndex(x => x.EventId).IsUnique(); o.HasIndex(x => x.MessageId).IsUnique();
        o.HasIndex(x => new { x.State, x.Id });
        o.HasOne(x => x.Message).WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Restrict);
        o.HasOne(x => x.Conversation).WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
        var d = model.Entity<SupportNotificationDelivery>();
        d.ToTable("SupportNotificationDeliveries", t => {
            t.HasCheckConstraint("CK_SupportDelivery_Channel", "`Channel` IN ('REALTIME','EMAIL')");
            t.HasCheckConstraint("CK_SupportDelivery_State", "`Attempts` >= 0 AND `Status` IN ('PENDING','LEASED','SENDING','AWAITING_ACK','SENT','SUPPRESSED','FAILED','AMBIGUOUS')");
        });
        d.HasKey(x => x.Id);
        d.Property(x => x.Channel).HasMaxLength(8).UseCollation("utf8mb4_bin");
        d.Property(x => x.Status).HasMaxLength(16).UseCollation("utf8mb4_bin");
        d.Property(x => x.LeaseOwner).HasMaxLength(32).UseCollation("utf8mb4_bin");
        d.Property(x => x.LastError).HasMaxLength(40);
        d.HasIndex(x => new { x.MessageId, x.RecipientUserId, x.Channel }).IsUnique();
        d.HasIndex(x => new { x.Status, x.NextAttemptAt, x.Id });
        d.HasIndex(x => new { x.Status, x.LeaseExpiresAt });
        // Composite FK prevents a ledger row from associating a different message with an outbox.
        o.HasAlternateKey(x => new { x.Id, x.MessageId });
        d.HasOne(x => x.Outbox).WithMany().HasForeignKey(x => new { x.OutboxId, x.MessageId })
            .HasPrincipalKey(x => new { x.Id, x.MessageId }).OnDelete(DeleteBehavior.Restrict);
        d.HasOne<User>().WithMany().HasForeignKey(x => x.RecipientUserId).OnDelete(DeleteBehavior.Restrict);
    }
}
