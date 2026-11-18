using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class TournamentConfiguration : IEntityTypeConfiguration<Tournament>
{
    public void Configure(EntityTypeBuilder<Tournament> entity)
    {
        entity.ToTable("tournaments");
        entity.HasKey(t => t.Id);
        foreach (var property in entity.Metadata.GetProperties())
            property.SetColumnName(System.Text.RegularExpressions.Regex.Replace(property.Name, "([a-z0-9])([A-Z])", "$1_$2").ToLowerInvariant());
        entity.Property(t => t.Name).HasMaxLength(200).IsRequired();
        entity.Property(t => t.Description).HasColumnType("text");
        entity.Property(t => t.StartDate).HasColumnType("date");
        entity.Property(t => t.EndDate).HasColumnType("date");
        entity.Property(t => t.RegistrationStart).HasColumnType("date");
        entity.Property(t => t.RegistrationEnd).HasColumnType("date");
        entity.Property(t => t.EntryFee).HasPrecision(12, 2);
        entity.Property(t => t.BracketType).HasMaxLength(30);
        entity.Property(t => t.RankEligibilityRule).HasMaxLength(30);
        entity.Property(t => t.Status).HasMaxLength(30);
        entity.Property(t => t.CreatedAt).HasColumnType("datetime");
        entity.Property(t => t.UpdatedAt).HasColumnType("datetime");
        entity.HasOne(t => t.Creator).WithMany().HasForeignKey(t => t.CreatedBy).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(t => t.Sport).WithMany().HasForeignKey(t => t.SportId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(t => t.Venue).WithMany().HasForeignKey(t => t.VenueId).OnDelete(DeleteBehavior.Restrict);
        entity.HasIndex(t => t.SportId);
        entity.HasIndex(t => t.VenueId);
        entity.HasIndex(t => t.Status);
    }
}

public sealed class TournamentTeamConfiguration : IEntityTypeConfiguration<TournamentTeam>
{
    public void Configure(EntityTypeBuilder<TournamentTeam> entity)
    {
        entity.ToTable("tournament_teams");
        entity.HasKey(t => t.Id);
        entity.Property(t => t.Id).HasColumnName("id");
        entity.Property(t => t.TournamentId).HasColumnName("tournament_id");
        entity.Property(t => t.TeamId).HasColumnName("team_id");
        entity.Property(t => t.RegistrationStatus).HasColumnName("registration_status").HasMaxLength(30);
        entity.Property(t => t.SeedNumber).HasColumnName("seed_number");
        entity.Property(t => t.RegisteredAt).HasColumnName("registered_at").HasColumnType("datetime");
        entity.HasIndex(t => new { t.TournamentId, t.TeamId }).IsUnique();
        entity.HasOne(t => t.Tournament).WithMany(t => t.Teams).HasForeignKey(t => t.TournamentId).OnDelete(DeleteBehavior.Restrict);
        entity.HasOne(t => t.Team).WithMany().HasForeignKey(t => t.TeamId).OnDelete(DeleteBehavior.Restrict);
    }
}
