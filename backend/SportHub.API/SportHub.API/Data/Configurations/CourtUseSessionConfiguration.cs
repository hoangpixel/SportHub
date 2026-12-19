using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class CourtUseSessionConfiguration : IEntityTypeConfiguration<CourtUseSession>
{
    public void Configure(EntityTypeBuilder<CourtUseSession> builder)
    {
        builder.HasIndex(session => session.ActiveCourtId).IsUnique();
        builder.HasIndex(session => session.BookingDetailId).IsUnique();
        builder
            .HasOne(session => session.Court)
            .WithMany()
            .HasForeignKey(session => session.CourtId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
