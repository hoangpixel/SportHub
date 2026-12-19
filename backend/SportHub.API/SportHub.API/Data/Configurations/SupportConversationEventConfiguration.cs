using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class SupportConversationEventConfiguration : IEntityTypeConfiguration<SupportConversationEvent>
{
    public void Configure(EntityTypeBuilder<SupportConversationEvent> builder)
    {
        builder.ToTable("SupportConversationEvents");
        builder.HasKey(x => x.Id);
        builder
            .HasOne(x => x.Conversation)
            .WithMany()
            .HasForeignKey(x => x.ConversationId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(x => x.EventType).HasMaxLength(30).UseCollation("utf8mb4_bin").IsRequired();
        builder.Property(x => x.OldStatus).HasMaxLength(30).UseCollation("utf8mb4_bin");
        builder.Property(x => x.NewStatus).HasMaxLength(30).UseCollation("utf8mb4_bin").IsRequired();
        builder.Property(x => x.Note).HasMaxLength(500);
        builder.Property(x => x.CreatedAt).HasColumnType("datetime(6)");
        builder.HasIndex(x => new
        {
            x.ConversationId,
            x.Id
        });
        // Deliberately no FKs for OldAssigneeId/NewAssigneeId.
    }
}
