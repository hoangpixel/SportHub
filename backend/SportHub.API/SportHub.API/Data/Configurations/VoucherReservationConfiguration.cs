using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class VoucherReservationConfiguration : IEntityTypeConfiguration<VoucherReservation>
{
    public void Configure(EntityTypeBuilder<VoucherReservation> builder)
    {
        builder.Property(x => x.GuestPhone).HasMaxLength(20);
        builder.HasIndex(x => x.BookingId).IsUnique();
        builder.HasIndex(x => new
        {
            x.VoucherId,
            x.ExpiresAtUtc
        });
        builder.HasIndex(x => new
        {
            x.VoucherId,
            x.UserId,
            x.ExpiresAtUtc
        });
        builder.HasIndex(x => new
        {
            x.VoucherId,
            x.GuestPhone,
            x.ExpiresAtUtc
        });
        builder
            .HasOne(x => x.Voucher)
            .WithMany()
            .HasForeignKey(x => x.VoucherId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.Booking)
            .WithMany()
            .HasForeignKey(x => x.BookingId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
