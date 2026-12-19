using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class TeamMemberConfiguration : IEntityTypeConfiguration<TeamMember>
{
    public void Configure(EntityTypeBuilder<TeamMember> entity)
    {
        entity.ToTable("TeamMembers");
        entity.HasKey(m => m.Id);
        entity.Property(m => m.Id).ValueGeneratedOnAdd();
        entity
            .Property(m => m.TeamRole)
            .HasColumnType("varchar(50)")
            .HasMaxLength(50)
            .HasDefaultValue("MEMBER")
            .IsRequired();
        entity
            .Property(m => m.Status)
            .HasColumnType("varchar(30)")
            .HasMaxLength(30)
            .HasDefaultValue("ACTIVE")
            .IsRequired();
        entity
            .Property(m => m.JoinedAt)
            .HasColumnType("datetime")
            .IsRequired();
        entity.HasIndex(m => new
        {
            m.TeamId,
            m.UserId
        }).IsUnique();
        entity
            .HasOne(m => m.Team)
            .WithMany(t => t.Members)
            .HasForeignKey(m => m.TeamId)
            .OnDelete(DeleteBehavior.Restrict);
        entity
            .HasOne(m => m.User)
            .WithMany()
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
