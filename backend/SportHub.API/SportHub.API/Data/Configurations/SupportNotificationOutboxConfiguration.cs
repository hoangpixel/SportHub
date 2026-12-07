using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class SupportNotificationOutboxConfiguration : IEntityTypeConfiguration<SupportNotificationOutbox>
{
    public void Configure(EntityTypeBuilder<SupportNotificationOutbox> builder)
    {
        builder.ToTable("SupportNotificationOutbox", t => t.HasCheckConstraint("CK_SupportOutbox_State", "`State` IN ('PENDING','EXPANDED')"));
        builder.HasKey(x => x.Id);
        builder.Property(x => x.EventId).HasMaxLength(32).UseCollation("utf8mb4_bin");
        builder.Property(x => x.EventType).HasMaxLength(40).UseCollation("utf8mb4_bin");
        builder.Property(x => x.State).HasMaxLength(16).UseCollation("utf8mb4_bin");
        builder.HasIndex(x => x.EventId).IsUnique();
        builder.HasIndex(x => x.MessageId).IsUnique();
        builder.HasIndex(x => new
        {
            x.State,
            x.Id
        });
        builder
            .HasOne(x => x.Message)
            .WithMany()
            .HasForeignKey(x => x.MessageId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.Conversation)
            .WithMany()
            .HasForeignKey(x => x.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);

        // Composite FK prevents a ledger row from associating a different message with an outbox.
        builder.HasAlternateKey(x => new
        {
            x.Id,
            x.MessageId
        });
    }
}
