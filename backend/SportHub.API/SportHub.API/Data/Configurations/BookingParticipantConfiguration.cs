using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class BookingParticipantConfiguration : IEntityTypeConfiguration<BookingParticipant>
{
    public void Configure(EntityTypeBuilder<BookingParticipant> builder)
    {
        builder.ToTable("booking_participants", table =>
            table.HasCheckConstraint("ck_booking_participants_identity",
                "((user_id IS NOT NULL AND guest_name IS NULL AND guest_phone IS NULL) OR " +
                "(user_id IS NULL AND guest_name IS NOT NULL AND guest_phone IS NOT NULL AND added_by_user_id IS NOT NULL))"));
        builder.Property(participant => participant.Status)
            .HasDefaultValue("JOINED");
        builder.Property(participant => participant.RemovalReason).HasMaxLength(500);
        builder
            .HasIndex(participant => new
            {
                participant.BookingId,
                participant.UserId
            })
            .IsUnique()
            .HasDatabaseName("uq_booking_participants_1");
        builder.HasIndex(participant => participant.BookingId)
            .HasDatabaseName("ix_booking_participants_2");
        builder.HasIndex(participant => participant.UserId)
            .HasDatabaseName("ix_booking_participants_3");
        builder.HasIndex(participant => participant.Status)
            .HasDatabaseName("ix_booking_participants_4");
        builder.HasIndex(participant => participant.AddedByUserId)
            .HasDatabaseName("ix_booking_participants_added_by_user_id");
        builder
            .HasOne(participant => participant.Booking)
            .WithMany(booking => booking.Participants)
            .HasForeignKey(participant => participant.BookingId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(participant => participant.User)
            .WithMany()
            .HasForeignKey(participant => participant.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(participant => participant.AddedByUser)
            .WithMany()
            .HasForeignKey(participant => participant.AddedByUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
