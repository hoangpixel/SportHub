using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class BookingDetailConfiguration : IEntityTypeConfiguration<BookingDetail>
{
    public void Configure(EntityTypeBuilder<BookingDetail> builder)
    {
        builder.ToTable("BookingDetails");
        builder.HasIndex(detail => detail.LegacyDetailId).IsUnique();
        builder.HasIndex(detail => new
        {
            detail.CourtId,
            detail.Date
        });
        builder
            .HasOne(bd => bd.Booking)
            .WithMany(b => b.BookingDetails)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
