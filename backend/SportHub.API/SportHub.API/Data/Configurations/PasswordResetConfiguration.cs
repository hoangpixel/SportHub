using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class PasswordResetConfiguration : IEntityTypeConfiguration<PasswordResetChallenge>, IEntityTypeConfiguration<PasswordResetRateBucket>
{
    public void Configure(EntityTypeBuilder<PasswordResetChallenge> b)
    {
        b.ToTable("PasswordResetChallenges", t => t.HasCheckConstraint("CK_PasswordResetChallenges_Values",
            "`Attempts` BETWEEN 0 AND 5 AND `ExpiresAt` > `CreatedAt` AND `State` IN ('PENDING','SENT','VERIFIED','CONSUMED','REVOKED') " +
            "AND (`State` NOT IN ('PENDING','SENT') OR (`OtpMac` IS NOT NULL AND `GrantHash` IS NULL)) " +
            "AND (`State` <> 'VERIFIED' OR (`OtpMac` IS NULL AND `GrantHash` IS NOT NULL AND `GrantExpiresAt` IS NOT NULL)) " +
            "AND (`State` NOT IN ('CONSUMED','REVOKED') OR (`OtpMac` IS NULL AND `GrantHash` IS NULL))"));
        b.HasKey(x => x.Id);
        b.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.UserId).IsUnique();
        b.HasIndex(x => x.ExpiresAt);
        b.Property(x => x.Nonce).HasMaxLength(36).UseCollation("utf8mb4_bin");
        b.Property(x => x.EmailMac).HasMaxLength(64).UseCollation("utf8mb4_bin");
        b.Property(x => x.CredentialVersion).HasMaxLength(128).UseCollation("utf8mb4_bin");
        b.Property(x => x.OtpMac).HasMaxLength(64).UseCollation("utf8mb4_bin");
        b.Property(x => x.GrantHash).HasMaxLength(64).UseCollation("utf8mb4_bin");
        b.Property(x => x.State).HasMaxLength(12).UseCollation("utf8mb4_bin");
    }
    public void Configure(EntityTypeBuilder<PasswordResetRateBucket> b)
    {
        b.ToTable("PasswordResetRateBuckets", t => t.HasCheckConstraint("CK_PasswordResetRateBuckets_Values",
            "`RequestCount` >= 0 AND `VerifyCount` >= 0 AND `ResetCount` >= 0"));
        b.HasKey(x => x.BucketKey);
        b.Property(x => x.BucketKey).HasMaxLength(64).UseCollation("utf8mb4_bin");
        b.HasIndex(x => x.WindowStart);
    }
}
