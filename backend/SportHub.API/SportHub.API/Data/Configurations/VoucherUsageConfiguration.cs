using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class VoucherUsageConfiguration : IEntityTypeConfiguration<VoucherUsage>
{
    public void Configure(EntityTypeBuilder<VoucherUsage> builder)
    {
        builder.Property(vu => vu.GuestPhone).HasMaxLength(20);
        builder
            .HasOne(vu => vu.User)
            .WithMany()
            .HasForeignKey(vu => vu.UserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(vu => vu.Booking)
            .WithMany(b => b.VoucherUsages)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(usage => usage.BookingId).IsUnique();
        builder.HasIndex(usage => new
        {
            usage.VoucherId,
            usage.GuestPhone
        });
    }
}
