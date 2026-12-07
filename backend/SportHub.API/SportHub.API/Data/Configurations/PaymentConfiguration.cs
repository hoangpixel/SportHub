using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder
            .HasOne(p => p.Booking)
            .WithMany(b => b.Payments)
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(p => p.OrderCode).IsUnique();
        builder.HasIndex(p => p.PaymentLinkId).IsUnique();
        builder.Property(p => p.PaymentLinkId).HasMaxLength(100);
        builder.Property(p => p.CheckoutUrl).HasMaxLength(1000);
        builder.Property(p => p.ReconciliationReason).HasMaxLength(60);
        builder.Property(payment => payment.RequestId).HasMaxLength(36);
        builder.HasIndex(payment => new
        {
            payment.BookingId,
            payment.RequestId
        }).IsUnique();
        builder.Property(payment => payment.InvalidationReason).HasMaxLength(30);
    }
}
