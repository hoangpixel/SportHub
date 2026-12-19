using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class VoucherConfiguration : IEntityTypeConfiguration<Voucher>
{
    public void Configure(EntityTypeBuilder<Voucher> builder)
    {
        builder.Property(voucher => voucher.Code).HasMaxLength(50);
        builder.HasIndex(voucher => voucher.Code).IsUnique();
        builder.Property(voucher => voucher.IsActive).HasDefaultValue(true);
    }
}
