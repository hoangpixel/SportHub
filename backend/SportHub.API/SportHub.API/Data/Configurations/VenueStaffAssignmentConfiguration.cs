using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class VenueStaffAssignmentConfiguration : IEntityTypeConfiguration<VenueStaffAssignment>
{
    public void Configure(EntityTypeBuilder<VenueStaffAssignment> builder)
    {
        builder.HasKey(assignment => new
        {
            assignment.VenueId,
            assignment.UserId
        });
        builder
            .HasOne(assignment => assignment.Venue)
            .WithMany()
            .HasForeignKey(assignment => assignment.VenueId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(assignment => assignment.User)
            .WithMany()
            .HasForeignKey(assignment => assignment.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
