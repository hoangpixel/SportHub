using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class BookingAttendanceConfiguration : IEntityTypeConfiguration<BookingAttendance>
{
    public void Configure(EntityTypeBuilder<BookingAttendance> builder)
    {
        builder
            .HasOne<BookingDetail>()
            .WithOne()
            .HasForeignKey<BookingAttendance>(row => row.BookingDetailId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(row => row.CheckedInBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(row => row.CheckedOutBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(row => row.NoShowBy)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
