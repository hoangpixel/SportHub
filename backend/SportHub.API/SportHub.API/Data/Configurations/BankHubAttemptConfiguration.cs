using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class BankHubAttemptConfiguration : IEntityTypeConfiguration<BankHubAttempt>
{
    public void Configure(EntityTypeBuilder<BankHubAttempt> builder)
    {
        builder.HasIndex(x => x.Code).IsUnique();
        builder
            .HasOne(x => x.Payment)
            .WithOne()
            .HasForeignKey<BankHubAttempt>(x => x.PaymentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
