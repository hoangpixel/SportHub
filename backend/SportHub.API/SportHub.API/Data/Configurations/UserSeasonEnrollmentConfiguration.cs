using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class UserSeasonEnrollmentConfiguration : IEntityTypeConfiguration<UserSeasonEnrollment>
{
    public void Configure(EntityTypeBuilder<UserSeasonEnrollment> e)
    {
        e.ToTable("UserSeasonEnrollments", t =>
        {
            t.HasCheckConstraint("CK_Enrollments_Counters", "`BaselineRankedMatches` >= 0 AND `BaselineWins` >= 0 AND `BaselineLosses` >= 0 AND `BaselineDraws` >= 0 AND CAST(`BaselineRankedMatches` AS SIGNED) = CAST(`BaselineWins` AS SIGNED) + CAST(`BaselineLosses` AS SIGNED) + CAST(`BaselineDraws` AS SIGNED)");
            t.HasCheckConstraint("CK_Enrollments_Source", "(BINARY `EnrollmentSource` IN ('FRESH_START','NEW_RANK') AND `BaselineRankedMatches`=0) OR (BINARY `EnrollmentSource`='LEGACY_CARRY_FORWARD' AND `BaselineRankedMatches`>0)");
            t.HasCheckConstraint("CK_Enrollments_Version", "`ActivationVersion` > 0");
            t.HasCheckConstraint("CK_Enrollments_Time", "`CreatedAt` = `EnrolledAt`");
            t.HasCheckConstraint("CK_Enrollments_Tier", "BINARY `InitialRankTier` = CASE WHEN `InitialRating`<100 THEN 'IRON' WHEN `InitialRating`<200 THEN 'BRONZE' WHEN `InitialRating`<300 THEN 'SILVER' WHEN `InitialRating`<400 THEN 'GOLD' WHEN `InitialRating`<500 THEN 'PLATINUM' WHEN `InitialRating`<600 THEN 'EMERALD' WHEN `InitialRating`<700 THEN 'DIAMOND' WHEN `InitialRating`<800 THEN 'MASTER' WHEN `InitialRating`<900 THEN 'GRANDMASTER' ELSE 'CHALLENGER' END");
        });
        e.HasKey(x => x.Id);
        e
            .Property(x => x.InitialRankTier)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();
        e
            .Property(x => x.EnrollmentSource)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();
        e
            .Property(x => x.EnrolledAt)
            .HasColumnType("datetime(6)")
            .HasConversion(RankSeasonConfiguration.UtcTimestamp);
        e
            .Property(x => x.CreatedAt)
            .HasColumnType("datetime(6)")
            .HasConversion(RankSeasonConfiguration.UtcTimestamp);
        e.HasIndex(x => new
        {
            x.SeasonId,
            x.UserId
        }).IsUnique();
        e
            .HasOne(x => x.Season)
            .WithMany()
            .HasForeignKey(x => new
            {
                x.SeasonId,
                x.SportId
            })
            .HasPrincipalKey(x => new
            {
                x.Id,
                x.SportId
            })
            .OnDelete(DeleteBehavior.Restrict);
        e
            .HasOne(x => x.Rank)
            .WithMany()
            .HasForeignKey(x => new
            {
                x.UserSportRankId,
                x.UserId,
                x.SportId
            })
            .HasPrincipalKey(x => new
            {
                x.Id,
                x.UserId,
                x.SportId
            })
            .OnDelete(DeleteBehavior.Restrict);
        e
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
