using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class UserAuthProviderConfiguration : IEntityTypeConfiguration<UserAuthProvider>
{
    public void Configure(EntityTypeBuilder<UserAuthProvider> entity)
    {
        entity.ToTable("UserAuthProviders");
        entity.HasKey(p => p.Id);
        entity.Property(p => p.Provider).HasMaxLength(20).UseCollation("utf8mb4_bin").IsRequired();
        entity
            .Property(p => p.ProviderSubject)
            .HasMaxLength(255).UseCollation("utf8mb4_bin").IsRequired();
        entity.Property(p => p.CreatedAt).HasColumnType("datetime(6)");
        entity.HasIndex(p => new
        {
            p.Provider,
            p.ProviderSubject
        }).IsUnique();
        entity.HasIndex(p => new
        {
            p.UserId,
            p.Provider
        }).IsUnique();
        entity
            .HasOne(p => p.User)
            .WithMany(u => u.AuthProviders)
            .HasForeignKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
