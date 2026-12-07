using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class RecurringBookingRequestConfiguration : IEntityTypeConfiguration<RecurringBookingRequest>
{
    public void Configure(EntityTypeBuilder<RecurringBookingRequest> builder)
    {
        builder.HasIndex(x => x.BookingGroupId).IsUnique();
        builder
            .HasOne(x => x.BookingGroup)
            .WithOne()
            .HasForeignKey<RecurringBookingRequest>(x => x.BookingGroupId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(x => x.Court)
            .WithMany()
            .HasForeignKey(x => x.CourtId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
