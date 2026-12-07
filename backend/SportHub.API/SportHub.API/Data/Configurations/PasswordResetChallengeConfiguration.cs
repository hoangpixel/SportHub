using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class PasswordResetChallengeConfiguration : IEntityTypeConfiguration<PasswordResetChallenge>
{
    public void Configure(EntityTypeBuilder<PasswordResetChallenge> builder)
    {
        builder.ToTable("PasswordResetChallenges", t => t.HasCheckConstraint("CK_PasswordResetChallenges_Values",
            "`Attempts` BETWEEN 0 AND 5 AND `ExpiresAt` > `CreatedAt` AND `State` IN ('PENDING','SENT','VERIFIED','CONSUMED','REVOKED') " +
            "AND (`State` NOT IN ('PENDING','SENT') OR (`OtpMac` IS NOT NULL AND `GrantHash` IS NULL)) " +
            "AND (`State` <> 'VERIFIED' OR (`OtpMac` IS NULL AND `GrantHash` IS NOT NULL AND `GrantExpiresAt` IS NOT NULL)) " +
            "AND (`State` NOT IN ('CONSUMED','REVOKED') OR (`OtpMac` IS NULL AND `GrantHash` IS NULL))"));
        builder.HasKey(x => x.Id);
        builder
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.UserId).IsUnique();
        builder.HasIndex(x => x.ExpiresAt);
        builder.Property(x => x.Nonce).HasMaxLength(36).UseCollation("utf8mb4_bin");
        builder.Property(x => x.EmailMac).HasMaxLength(64).UseCollation("utf8mb4_bin");
        builder.Property(x => x.CredentialVersion).HasMaxLength(128).UseCollation("utf8mb4_bin");
        builder.Property(x => x.OtpMac).HasMaxLength(64).UseCollation("utf8mb4_bin");
        builder.Property(x => x.GrantHash).HasMaxLength(64).UseCollation("utf8mb4_bin");
        builder.Property(x => x.State).HasMaxLength(12).UseCollation("utf8mb4_bin");
    }
}
