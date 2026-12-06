using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class UserProfileConfiguration : IEntityTypeConfiguration<UserProfile>
{
    public void Configure(EntityTypeBuilder<UserProfile> builder)
    {
        builder.Property(p => p.FullName).HasMaxLength(150);
        builder.Property(p => p.Phone).HasMaxLength(20);
        builder.HasIndex(p => p.Phone);
        builder.Property(p => p.Gender).HasMaxLength(20);
        builder.Property(p => p.AvatarUrl).HasMaxLength(500);
        builder.Property(p => p.Address).HasMaxLength(255);
        builder.Property(p => p.City).HasMaxLength(100);
        builder
            .HasIndex(p => p.UserId)
            .IsUnique();
        builder
            .HasOne(p => p.User)
            .WithOne(u => u.Profile)
            .HasForeignKey<UserProfile>(
                p => p.UserId
            )
            .OnDelete(DeleteBehavior.Cascade);
    }
}
