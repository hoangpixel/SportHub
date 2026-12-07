using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class TimeSlotConfiguration : IEntityTypeConfiguration<TimeSlot>
{
    public void Configure(EntityTypeBuilder<TimeSlot> builder)
    {
        builder
            .HasIndex(slot => new
            {
                slot.StartTime,
                slot.EndTime
            })
            .IsUnique();
        builder
            .Property(slot => slot.Status)
            .HasDefaultValue("ACTIVE");
    }
}
