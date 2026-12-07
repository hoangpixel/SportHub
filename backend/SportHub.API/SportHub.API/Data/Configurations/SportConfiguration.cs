using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class SportConfiguration : IEntityTypeConfiguration<Sport>
{
    public void Configure(EntityTypeBuilder<Sport> builder)
    {
        builder
            .Property(s => s.Name)
            .HasMaxLength(100)
            .IsRequired();
        builder.Property(s => s.IconUrl).HasMaxLength(500);
        builder
            .Property(s => s.Status)
            .HasMaxLength(30)
            .IsRequired();
        builder
            .Property(sport => sport.Status)
            .HasDefaultValueSql("('ACTIVE')");
        builder
            .HasIndex(s => s.Name)
            .IsUnique();
    }
}
