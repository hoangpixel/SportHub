using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Data.Configurations;

public sealed class RankSeasonConfiguration : IEntityTypeConfiguration<RankSeason>
{
    internal static readonly ValueConverter<DateTime, DateTime> UtcTimestamp =
        new(value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public void Configure(EntityTypeBuilder<RankSeason> entity)
    {
        entity.ToTable("RankSeasons", table =>
        {
            table.HasCheckConstraint("CK_RankSeasons_Period", "`StartAt` < `EndAt`");
            table.HasCheckConstraint("CK_RankSeasons_Number", "`SeasonNumber` > 0");
            table.HasCheckConstraint("CK_RankSeasons_ResultSequence", "`ResultSequence` >= 0");
            table.HasCheckConstraint("CK_RankSeasons_EnrollmentActivation", "`EnrollmentActivatedAt` IS NULL OR (`EnrollmentActivatedAt` >= `StartAt` AND `EnrollmentActivatedAt` < `EndAt` AND `Status` <> 'UPCOMING')");
            table.HasCheckConstraint("CK_RankSeasons_ResetRatio", "`ResetRatio` = 0.50");
            table.HasCheckConstraint("CK_RankSeasons_Status", "BINARY `Status` IN ('UPCOMING','ACTIVE','CLOSING','CLOSED','VOIDED')");
            table.HasCheckConstraint("CK_RankSeasons_VoidedAt", "(`Status` = 'VOIDED' AND `VoidedAt` IS NOT NULL AND `VoidedAt` >= `EndAt`) OR (`Status` <> 'VOIDED' AND `VoidedAt` IS NULL)");
            table.HasCheckConstraint("CK_RankSeasons_ClosedAt", "(`Status` = 'CLOSED' AND `ClosedAt` IS NOT NULL) OR (`Status` <> 'CLOSED' AND `ClosedAt` IS NULL)");
        });
        entity.HasKey(s => s.Id);
        entity.Property(s => s.Id).ValueGeneratedOnAdd();
        entity
            .Property(s => s.Name)
            .HasColumnType("varchar(150)")
            .HasMaxLength(150)
            .IsRequired();
        entity
            .Property(s => s.Status)
            .HasConversion<string>()
            .HasColumnType("varchar(30)")
            .HasMaxLength(30)
            .HasDefaultValue(RankSeasonStatus.UPCOMING)
            .IsRequired();
        entity
            .Property(s => s.ResetRatio)
            .HasPrecision(3, 2)
            .HasDefaultValue(0.50m);
        entity.Property(s => s.Version).IsConcurrencyToken().HasDefaultValue(1);
        entity.Property(s => s.ResultSequence).HasDefaultValue(0L);
        entity
            .Property(s => s.StartAt)
            .HasColumnType("datetime(6)")
            .HasConversion(UtcTimestamp);
        entity
            .Property(s => s.EndAt)
            .HasColumnType("datetime(6)")
            .HasConversion(UtcTimestamp);
        entity
            .Property(s => s.CreatedAt)
            .HasColumnType("datetime(6)")
            .HasConversion(UtcTimestamp);
        entity
            .Property(s => s.EnrollmentActivatedAt)
            .HasColumnType("datetime(6)")
            .HasConversion(UtcTimestamp);
        entity
            .Property(s => s.UpdatedAt)
            .HasColumnType("datetime(6)")
            .HasConversion(UtcTimestamp);
        entity
            .Property(s => s.ClosedAt)
            .HasColumnType("datetime(6)")
            .HasConversion(UtcTimestamp);
        entity
            .Property(s => s.VoidedAt)
            .HasColumnType("datetime(6)")
            .HasConversion(UtcTimestamp);
        entity.Property<int?>("OccupiedSportId").HasComputedColumnSql(
            "CASE WHEN `Status` IN ('ACTIVE','CLOSING') THEN `SportId` ELSE NULL END", stored: false);
        entity.HasIndex("OccupiedSportId").IsUnique();
        entity.HasIndex(s => new
        {
            s.SportId,
            s.SeasonNumber
        }).IsUnique();
        entity.HasIndex(s => new
        {
            s.SportId,
            s.StartAt,
            s.EndAt
        });
        entity
            .HasOne(s => s.Sport)
            .WithMany()
            .HasForeignKey(s => s.SportId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
