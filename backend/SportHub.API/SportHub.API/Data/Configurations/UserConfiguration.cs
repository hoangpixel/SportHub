using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        // Preserve the existing table and integer status representation.
        builder
            .Property(u => u.Username)
            .HasMaxLength(100)
            .IsRequired();
        builder
            .Property(u => u.Email)
            .HasMaxLength(150)
            .IsRequired();
        builder
            .Property(u => u.PasswordHash)
            .HasMaxLength(255)
            .IsRequired(false);
        builder.Property(u => u.Status).HasColumnType("int");
        builder
            .Property(user => user.Status)
            .HasDefaultValue(SportHub.API.Enums.UserStatus.Active);
        builder
            .HasIndex(u => u.Username)
            .IsUnique();
        builder
            .HasIndex(u => u.Email)
            .IsUnique();
    }
}
