using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class SePayAttemptConfiguration : IEntityTypeConfiguration<SePayAttempt>
{
    public void Configure(EntityTypeBuilder<SePayAttempt> builder)
    {
        builder.HasIndex(x => x.Code).IsUnique();
        builder
            .HasOne(x => x.Payment)
            .WithOne()
            .HasForeignKey<SePayAttempt>(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
