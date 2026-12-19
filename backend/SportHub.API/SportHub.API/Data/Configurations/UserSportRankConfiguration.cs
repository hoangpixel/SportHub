using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class UserSportRankConfiguration : IEntityTypeConfiguration<UserSportRank>
{
    public void Configure(EntityTypeBuilder<UserSportRank> builder)
    {
        builder
            .HasIndex(r => new
            {
                r.UserId,
                r.SportId
            })
            .IsUnique();
        builder
            .Property(x => x.RankTier)
            .HasConversion<string>()
            .HasMaxLength(30);
        builder
            .HasOne(r => r.User)
            .WithMany(u => u.SportRanks)
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder
            .HasOne(r => r.Sport)
            .WithMany(s => s.SportRanks)
            .HasForeignKey(r => r.SportId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
