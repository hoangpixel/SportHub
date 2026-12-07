using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class SePayReceiverAccountConfiguration : IEntityTypeConfiguration<SePayReceiverAccount>
{
    public void Configure(EntityTypeBuilder<SePayReceiverAccount> builder)
    {
        builder.HasIndex(x => new
        {
            x.OwnerId,
            x.TestMode,
            x.Status
        });
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(x => x.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
