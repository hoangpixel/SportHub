using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class CourtPriceConfiguration : IEntityTypeConfiguration<CourtPrice>
{
    public void Configure(EntityTypeBuilder<CourtPrice> builder)
    {
        builder
            .Property(price => price.Status)
            .HasDefaultValue("ACTIVE");
    }
}
