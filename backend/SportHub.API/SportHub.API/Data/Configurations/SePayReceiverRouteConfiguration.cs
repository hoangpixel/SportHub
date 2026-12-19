using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class SePayReceiverRouteConfiguration : IEntityTypeConfiguration<SePayReceiverRoute>
{
    public void Configure(EntityTypeBuilder<SePayReceiverRoute> builder)
    {
        builder.HasKey(x => new
        {
            x.OwnerId,
            x.TestMode
        });
        builder.HasIndex(x => new
        {
            x.Bank,
            x.AccountNumber,
            x.TestMode
        }).IsUnique();
        builder
            .HasOne(x => x.Account)
            .WithMany()
            .HasForeignKey(x => x.AccountId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
