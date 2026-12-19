using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class BankHubConnectionConfiguration : IEntityTypeConfiguration<BankHubConnection>
{
    public void Configure(EntityTypeBuilder<BankHubConnection> builder)
    {
        builder.HasIndex(x => x.CompanyXid).IsUnique();
        builder.HasIndex(x => x.LinkTokenXid).IsUnique();
        builder.HasIndex(x => x.AccountXid).IsUnique();
        builder.HasIndex(x => new
        {
            x.BankBin,
            x.AccountNumber
        }).IsUnique();
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
