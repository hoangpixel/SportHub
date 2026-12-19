using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> builder)
    {
        builder
            .HasOne(r => r.Booking)
            .WithOne(b => b.Review)
            .HasForeignKey<Review>(r => r.BookingId);
        builder.HasIndex(review => new
        {
            review.CourtId,
            review.IsHidden,
            review.CreatedAt
        });
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(review => review.ModeratedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
