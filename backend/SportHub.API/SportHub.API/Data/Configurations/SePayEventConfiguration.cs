using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class SePayEventConfiguration : IEntityTypeConfiguration<SePayEvent>
{
    public void Configure(EntityTypeBuilder<SePayEvent> builder)
    {
        builder.Property(x => x.Amount).HasPrecision(18, 2);
    }
}
