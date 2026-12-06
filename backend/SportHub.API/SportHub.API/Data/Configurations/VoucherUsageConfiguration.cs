using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class VoucherUsageConfiguration : IEntityTypeConfiguration<VoucherUsage>
{
    public void Configure(EntityTypeBuilder<VoucherUsage> builder)
    {
        builder
            .HasOne(vu => vu.Booking)
            .WithMany(b => b.VoucherUsages)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(usage => usage.BookingId).IsUnique();
    }
}
