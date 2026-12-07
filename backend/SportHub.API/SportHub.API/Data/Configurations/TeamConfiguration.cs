using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class TeamConfiguration : IEntityTypeConfiguration<Team>
{
    public void Configure(EntityTypeBuilder<Team> entity)
    {
        // Follow the existing physical schema (Users/Sports/PascalCase columns).
        entity.ToTable("Teams");
        entity.HasKey(t => t.Id);
        entity.Property(t => t.Id).ValueGeneratedOnAdd();
        entity
            .Property(t => t.Name)
            .HasColumnType("varchar(150)")
            .HasMaxLength(150)
            .IsRequired();
        entity.Property(t => t.Description).HasColumnType("text");
        entity
            .Property(t => t.LogoUrl)
            .HasColumnType("varchar(500)")
            .HasMaxLength(500);
        entity
            .Property(t => t.Status)
            .HasColumnType("varchar(30)")
            .HasMaxLength(30)
            .HasDefaultValue("ACTIVE")
            .IsRequired();
        entity
            .Property(t => t.CreatedAt)
            .HasColumnType("datetime")
            .IsRequired();
        entity.Property(t => t.UpdatedAt).HasColumnType("datetime");
        entity.HasIndex(t => t.OwnerUserId);
        entity.HasIndex(t => t.SportId);
        entity
            .HasOne(t => t.Owner)
            .WithMany()
            .HasForeignKey(t => t.OwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);
        entity
            .HasOne(t => t.Sport)
            .WithMany()
            .HasForeignKey(t => t.SportId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
