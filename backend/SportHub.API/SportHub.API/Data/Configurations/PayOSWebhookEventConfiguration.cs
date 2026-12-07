using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class PayOSWebhookEventConfiguration : IEntityTypeConfiguration<PayOSWebhookEvent>
{
    public void Configure(EntityTypeBuilder<PayOSWebhookEvent> builder)
    {
        builder.HasIndex(e => e.EventKey).IsUnique();
        builder.Property(e => e.EventKey).HasMaxLength(64);
        builder.Property(e => e.PaymentLinkId).HasMaxLength(100);
        builder.Property(e => e.Reference).HasMaxLength(200);
        builder.Property(e => e.Code).HasMaxLength(30);
        builder.Property(e => e.Currency).HasMaxLength(10);
        builder.Property(e => e.ProviderTransactionTime).HasMaxLength(100);
        builder.Property(e => e.Outcome).HasMaxLength(60);
        builder
            .HasOne<Payment>()
            .WithMany()
            .HasForeignKey(e => e.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
