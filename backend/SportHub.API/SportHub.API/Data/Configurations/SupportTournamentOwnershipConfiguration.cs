using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Data.ReadModels;

namespace SportHub.API.Data.Configurations;

public sealed class SupportTournamentOwnershipConfiguration : IEntityTypeConfiguration<SupportTournamentOwnershipRow>
{
    public void Configure(EntityTypeBuilder<SupportTournamentOwnershipRow> row)
    {
        // ToView can target a physical table: query-only, with no EF-managed table mapping.
        // Names/types are evidenced by V003 supplemental SQL and existing Tournament stores.
        row.HasNoKey();
        row.ToView("tournaments");
        row
            .Property(x => x.Id)
            .HasColumnName("id")
            .HasColumnType("int");
        row
            .Property(x => x.CreatedByUserId)
            .HasColumnName("created_by")
            .HasColumnType("int");
        row
            .Property(x => x.VenueId)
            .HasColumnName("venue_id")
            .HasColumnType("int");
    }
}
