using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class NotificationOutboxConfiguration : IEntityTypeConfiguration<NotificationOutbox>
{
    public void Configure(EntityTypeBuilder<NotificationOutbox> builder)
    {
        builder.ToTable("notification_outbox", table =>
        {
            table.HasCheckConstraint(
                "CK_NotificationOutbox_Status",
                "`Status` IN ('PENDING','LEASED','SENT','FAILED','AMBIGUOUS')");
        });
        builder.HasKey(x => x.Id);
        builder
            .Property(x => x.Type)
            .HasMaxLength(50)
            .IsRequired();
        builder
            .Property(x => x.RecipientEmail)
            .HasMaxLength(255)
            .IsRequired();
        builder.Property(x => x.PayloadJson).IsRequired();
        builder
            .Property(x => x.Status)
            .HasMaxLength(20)
            .HasDefaultValue("PENDING");
        builder.Property(x => x.LastError).HasMaxLength(500);
        builder.HasIndex(x => new
        {
            x.Type,
            x.BookingId,
            x.RecipientUserId
        }).IsUnique();
        builder.HasIndex(x => new
        {
            x.Status,
            x.NextAttemptAtUtc,
            x.Id
        });
        builder.HasIndex(x => new
        {
            x.Status,
            x.LeaseExpiresAtUtc
        });
        builder
            .HasOne(x => x.Booking)
            .WithMany()
            .HasForeignKey(x => x.BookingId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne(x => x.RecipientUser)
            .WithMany()
            .HasForeignKey(x => x.RecipientUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
