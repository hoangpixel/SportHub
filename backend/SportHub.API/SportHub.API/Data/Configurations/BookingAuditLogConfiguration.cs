using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class BookingAuditLogConfiguration : IEntityTypeConfiguration<BookingAuditLog>
{
    public void Configure(EntityTypeBuilder<BookingAuditLog> builder)
    {
        builder.ToTable("booking_audit_logs");
        builder.HasKey(x => x.Id);
        builder
            .Property(x => x.Action)
            .HasMaxLength(50)
            .IsRequired();
        builder.Property(x => x.ActorRole).HasMaxLength(30);
        builder.Property(x => x.ReasonText).HasMaxLength(500);
        builder.HasIndex(x => new
        {
            x.BookingId,
            x.CreatedAtUtc
        });
        builder
            .HasOne(x => x.Booking)
            .WithMany()
            .HasForeignKey(x => x.BookingId)
            .OnDelete(DeleteBehavior.Cascade);
        builder
            .HasOne(x => x.ActorUser)
            .WithMany()
            .HasForeignKey(x => x.ActorUserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
