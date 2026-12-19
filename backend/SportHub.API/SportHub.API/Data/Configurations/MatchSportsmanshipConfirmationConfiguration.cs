using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class MatchSportsmanshipConfirmationConfiguration : IEntityTypeConfiguration<MatchSportsmanshipConfirmation>
{
    public void Configure(EntityTypeBuilder<MatchSportsmanshipConfirmation> builder)
    {
        builder
            .HasOne<User>()
            .WithMany()
            .HasForeignKey(row => row.ConfirmedBy)
            .OnDelete(DeleteBehavior.Restrict);
        builder.ToTable("match_sportsmanship", table =>
            table.HasCheckConstraint("CK_match_sportsmanship_penalties", "`team1_penalty` >= 0 AND `team2_penalty` >= 0"));
    }
}
