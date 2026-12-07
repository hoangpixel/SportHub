using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class CourtScheduleConfiguration : IEntityTypeConfiguration<CourtSchedule>
{
    public void Configure(EntityTypeBuilder<CourtSchedule> builder)
    {
        builder
            .HasIndex(schedule => new
            {
                schedule.CourtId,
                schedule.DayOfWeek
            })
            .IsUnique();
        builder
            .Property(schedule => schedule.IsActive)
            .HasDefaultValue(true);
    }
}
