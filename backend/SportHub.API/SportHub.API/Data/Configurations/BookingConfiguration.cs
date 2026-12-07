using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class BookingConfiguration : IEntityTypeConfiguration<Booking>
{
    public void Configure(EntityTypeBuilder<Booking> builder)
    {
        builder.ToTable("Bookings", table =>
        {
            table.HasCheckConstraint(
                "CK_Bookings_CustomerIdentity",
                "((`UserId` IS NOT NULL AND `GuestName` IS NULL) OR (`UserId` IS NULL AND `GuestName` IS NOT NULL AND `GuestPhone` IS NOT NULL AND `CreatedByUserId` IS NOT NULL))");
            table.HasCheckConstraint(
                "CK_Bookings_RefundStatus",
                "`RefundStatus` IN ('NONE','REFUND_PENDING','REFUNDED','NOT_REQUIRED')");
        });
        builder
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.BookingGroup)
            .WithMany(x => x.Bookings)
            .HasForeignKey(x => x.BookingGroupId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(booking => booking.GuestName).HasMaxLength(150);
        builder.Property(booking => booking.GuestPhone).HasMaxLength(20);
        builder.Property(booking => booking.BookingCode).HasMaxLength(34);
        builder
            .Property(booking => booking.BookingType)
            .HasColumnName("booking_type")
            .HasMaxLength(30)
            .HasDefaultValue("PRIVATE");
        builder.Property(booking => booking.MinPlayers).HasColumnName("min_players");
        builder.Property(booking => booking.MaxPlayers).HasColumnName("max_players");
        builder.Property(booking => booking.JoinDeadline).HasColumnName("join_deadline");
        builder
            .Property(booking => booking.OpenPlayTitle)
            .HasColumnName("open_play_title")
            .HasMaxLength(100);
        builder
            .Property(booking => booking.OpenPlayLevel)
            .HasColumnName("open_play_level")
            .HasMaxLength(30);
        builder.Property(booking => booking.OpenPlayDescription).HasMaxLength(500);
        builder.Property(booking => booking.OpenPlayClosedReason).HasMaxLength(500);
        builder.HasIndex(booking => booking.BookingCode).IsUnique();
        builder
            .HasOne(booking => booking.CreatedByUser)
            .WithMany()
            .HasForeignKey(booking => booking.CreatedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(booking => booking.CancelledByUser)
            .WithMany()
            .HasForeignKey(booking => booking.CancelledByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(booking => booking.RefundMarkedByUser)
            .WithMany()
            .HasForeignKey(booking => booking.RefundMarkedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Property(booking => booking.Note).HasMaxLength(500);
        builder.Property(booking => booking.VoucherCode).HasMaxLength(50);
        builder.Property(booking => booking.RequestVoucherCode).HasMaxLength(50);
        builder.Property(booking => booking.RequestTotalAmount).HasPrecision(18, 2);
        builder.Property(booking => booking.DeadlineSource).HasMaxLength(30);
        builder.Property(booking => booking.CancellationReason).HasMaxLength(30);
        builder.Property(booking => booking.CancelReasonText).HasMaxLength(500);
        builder.Property(booking => booking.CancelledByRole).HasMaxLength(30);
        builder
            .Property(booking => booking.RefundStatus)
            .HasMaxLength(30)
            .HasDefaultValue("NONE");
        builder.Property(booking => booking.RefundAmount).HasPrecision(18, 2);
        builder.Property(booking => booking.RefundNote).HasMaxLength(500);
        builder.HasIndex(booking => new
        {
            booking.Status,
            booking.HoldExpiresAtUtc
        });
        builder.HasIndex(booking => new
        {
            booking.BookingDate,
            booking.Id
        });
        builder.HasIndex(booking => new
        {
            booking.BookingType,
            booking.Status,
            booking.BookingDate
        });
        builder.HasIndex(booking => new
        {
            booking.Status,
            booking.JoinDeadline
        });
        builder.HasIndex(booking => booking.GuestPhone);
        builder.HasIndex(booking => booking.ContactPhone);
        builder
            .HasOne(booking => booking.Voucher)
            .WithMany()
            .HasForeignKey(booking => booking.VoucherId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
