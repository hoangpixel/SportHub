using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class VenueConfiguration : IEntityTypeConfiguration<Venue>
{
    public void Configure(EntityTypeBuilder<Venue> builder)
    {
        builder
            .HasOne(venue => venue.Owner)
            .WithMany()
            .HasForeignKey(venue => venue.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .Property(venue => venue.Status)
            .HasDefaultValue("ACTIVE");
    }
}
