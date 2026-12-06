using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class CourtConfiguration : IEntityTypeConfiguration<Court>
{
    public void Configure(EntityTypeBuilder<Court> builder)
    {
        builder
            .HasOne(court => court.Sport)
            .WithMany()
            .HasForeignKey(court => court.SportId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .Property(court => court.Status)
            .HasDefaultValue("AVAILABLE");
        builder.Property(court => court.OpenPlayEnabled).HasDefaultValue(true).HasSentinel(true);
        builder.Property(court => court.OpenPlayMaxCapacity).HasDefaultValue(100);
        builder.Property(court => court.OpenPlayCloseBeforeMinutes).HasDefaultValue(0);
    }
}
