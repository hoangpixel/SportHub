using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class BookingRefundConfiguration : IEntityTypeConfiguration<BookingRefund>
{
    public void Configure(EntityTypeBuilder<BookingRefund> builder)
    {
        builder
            .HasOne(refund => refund.Booking)
            .WithMany()
            .HasForeignKey(refund => refund.BookingId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(refund => refund.Payment)
            .WithMany()
            .HasForeignKey(refund => refund.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(refund => refund.BookingId).IsUnique();
        builder.HasIndex(refund => refund.PaymentId).IsUnique();
        builder.HasIndex(refund => refund.RequestId).IsUnique();
        builder.HasIndex(refund => refund.Reference).IsUnique();
        builder.Property(refund => refund.RequestId).HasMaxLength(36);
        builder.Property(refund => refund.Reference).HasMaxLength(50);
        builder.Property(refund => refund.PolicyVersion).HasMaxLength(30);
        builder.Property(refund => refund.PaidAmount).HasPrecision(18, 2);
        builder.Property(refund => refund.Amount).HasPrecision(18, 2);
    }
}
