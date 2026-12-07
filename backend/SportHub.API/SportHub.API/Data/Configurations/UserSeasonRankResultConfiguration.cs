using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class UserSeasonRankResultConfiguration : IEntityTypeConfiguration<UserSeasonRankResult>
{
    public void Configure(EntityTypeBuilder<UserSeasonRankResult> entity)
    {
        entity.ToTable("UserSeasonRankResults", table =>
        {
            table.HasCheckConstraint("CK_UserSeasonRankResults_Position", "`FinalPosition` > 0");
            table.HasCheckConstraint("CK_UserSeasonRankResults_Counters", "`RankedMatches` >= 0 AND `Wins` >= 0 AND `Losses` >= 0 AND `Draws` >= 0");
            table.HasCheckConstraint("CK_UserSeasonRankResults_Reset", "`NextSeasonInitialRating` = FLOOR(`FinalRating` * 0.50)");
            table.HasCheckConstraint("CK_UserSeasonRankResults_Tier", "BINARY `FinalTier` IN ('IRON','BRONZE','SILVER','GOLD','PLATINUM','EMERALD','DIAMOND','MASTER','GRANDMASTER','CHALLENGER')");
        });
        entity.HasKey(r => r.Id);
        entity.Property(r => r.Id).ValueGeneratedOnAdd();
        entity
            .Property(r => r.FinalTier)
            .HasConversion<string>()
            .HasColumnType("varchar(30)")
            .HasMaxLength(30)
            .IsRequired();
        entity
            .Property(r => r.ArchivedAt)
            .HasColumnType("datetime(6)")
            .HasConversion(RankSeasonConfiguration.UtcTimestamp);
        entity.HasIndex(r => new
        {
            r.SeasonId,
            r.UserId
        }).IsUnique();
        entity.HasIndex(r => new
        {
            r.SeasonId,
            r.FinalPosition
        }).IsUnique();
        entity
            .HasOne(r => r.Season)
            .WithMany(s => s.Results)
            .HasForeignKey(r => r.SeasonId)
            .OnDelete(DeleteBehavior.Restrict);
        entity
            .HasOne(r => r.User)
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
