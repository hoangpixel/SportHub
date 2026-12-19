using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class PasswordResetRateBucketConfiguration : IEntityTypeConfiguration<PasswordResetRateBucket>
{
    public void Configure(EntityTypeBuilder<PasswordResetRateBucket> builder)
    {
        builder.ToTable("PasswordResetRateBuckets", t => t.HasCheckConstraint("CK_PasswordResetRateBuckets_Values",
            "`RequestCount` >= 0 AND `VerifyCount` >= 0 AND `ResetCount` >= 0"));
        builder.HasKey(x => x.BucketKey);
        builder.Property(x => x.BucketKey).HasMaxLength(64).UseCollation("utf8mb4_bin");
        builder.HasIndex(x => x.WindowStart);
    }
}
