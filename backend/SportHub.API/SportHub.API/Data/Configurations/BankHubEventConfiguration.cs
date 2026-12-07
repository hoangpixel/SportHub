using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class BankHubEventConfiguration : IEntityTypeConfiguration<BankHubEvent>
{
    public void Configure(EntityTypeBuilder<BankHubEvent> builder)
    {
        builder.Property(x => x.Amount).HasPrecision(18, 2);
        builder.HasIndex(x => new
        {
            x.OwnerId,
            x.ReceivedAtUtc
        });
    }
}
