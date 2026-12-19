using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public sealed class TeamInvitationConfiguration : IEntityTypeConfiguration<TeamInvitation>
{
    public void Configure(EntityTypeBuilder<TeamInvitation> entity)
    {
        entity.ToTable("TeamInvitations");
        entity.HasKey(i => i.Id);
        entity.Property(i => i.Id).ValueGeneratedOnAdd();
        entity
            .Property(i => i.Status)
            .HasColumnType("varchar(30)")
            .HasMaxLength(30)
            .IsRequired()
            .HasDefaultValue("PENDING");
        entity
            .Property(i => i.CreatedAt)
            .HasColumnType("datetime")
            .IsRequired();
        entity.Property(i => i.RespondedAt).HasColumnType("datetime");
        entity.HasIndex(i => new
        {
            i.TeamId,
            i.InviteeUserId
        }).IsUnique();
        entity.HasIndex(i => new
        {
            i.InviteeUserId,
            i.Status
        });
        entity
            .HasOne(i => i.Team)
            .WithMany()
            .HasForeignKey(i => i.TeamId)
            .OnDelete(DeleteBehavior.Restrict);
        entity
            .HasOne(i => i.Inviter)
            .WithMany()
            .HasForeignKey(i => i.InviterUserId)
            .OnDelete(DeleteBehavior.Restrict);
        entity
            .HasOne(i => i.Invitee)
            .WithMany()
            .HasForeignKey(i => i.InviteeUserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
