using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> builder)
    {
        builder.Property(x => x.Version).IsConcurrencyToken();
        // Preserve nullable legacy timestamps/subject. Backfill/NOT NULL needs data review.
        builder
            .HasOne<Venue>()
            .WithMany()
            .HasForeignKey(x => x.VenueId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.InitiatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        // Retain legacy indexes explicitly: EF otherwise removes shorter FK indexes when
        // the new composite indexes cover their prefixes, creating an unintended DROP.
        builder.HasIndex(x => x.CustomerId);
        builder.HasIndex(x => x.AssignedStaffId);
        builder.HasIndex(x => new
        {
            x.CustomerId,
            x.LastMessageAt,
            x.Id
        });
        builder.HasIndex(x => new
        {
            x.AssignedStaffId,
            x.LastMessageAt,
            x.Id
        });
        builder.HasIndex(x => new
        {
            x.Status,
            x.LastMessageAt,
            x.Id
        });
        builder.HasIndex(x => x.TournamentId);
        builder.ToTable("Conversations", t => t.HasCheckConstraint("CK_Conversations_SupportScope", "`VenueId` IS NULL OR `TournamentId` IS NULL"));

        builder
            .HasOne(c => c.Customer)
            .WithMany()
            .HasForeignKey(c => c.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(c => c.AssignedStaff)
            .WithMany()
            .HasForeignKey(c => c.AssignedStaffId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
