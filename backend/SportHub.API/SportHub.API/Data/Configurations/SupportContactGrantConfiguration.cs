using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class SupportContactGrantConfiguration : IEntityTypeConfiguration<SupportContactGrant>
{
    public void Configure(EntityTypeBuilder<SupportContactGrant> builder)
    {
        builder.ToTable("SupportContactGrants", t => t.HasCheckConstraint("CK_SupportContactGrants_Scope", "`VenueId` IS NULL OR `TournamentId` IS NULL"));
        builder.HasKey(x => x.Id);
        builder
            .Property(x => x.Reason)
            .HasMaxLength(500)
            .IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnType("datetime(6)");
        builder.HasIndex(x => new
        {
            x.OperatorId,
            x.CustomerId
        }).IsUnique();
        builder.HasIndex(x => x.CustomerId);
        builder.HasIndex(x => x.TournamentId);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.OperatorId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.GrantedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<Venue>()
            .WithMany()
            .HasForeignKey(x => x.VenueId)
            .OnDelete(DeleteBehavior.Restrict);
        // TournamentId is scalar. Existing tournaments is supplemental SQL, not EF-managed.
        // Future migration must add its FK to tournaments(id) explicitly without adopting that table.
    }
}
