using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;

namespace SportHub.API.Data.Configurations;

public static class SupportDomainConfiguration
{
    // Model design only: migration/snapshot changes require a later approved task.
    public static void Configure(ModelBuilder model)
    {
        var c = model.Entity<Conversation>();
        c.Property(x => x.Version).IsConcurrencyToken();
        // Preserve nullable legacy timestamps/subject. Backfill/NOT NULL needs data review.
        c.HasOne<Venue>().WithMany().HasForeignKey(x => x.VenueId).OnDelete(DeleteBehavior.Restrict);
        c.HasOne<User>().WithMany().HasForeignKey(x => x.InitiatedByUserId).OnDelete(DeleteBehavior.Restrict);
        // Retain legacy indexes explicitly: EF otherwise removes shorter FK indexes when
        // the new composite indexes cover their prefixes, creating an unintended DROP.
        c.HasIndex(x => x.CustomerId);
        c.HasIndex(x => x.AssignedStaffId);
        c.HasIndex(x => new { x.CustomerId, x.LastMessageAt, x.Id });
        c.HasIndex(x => new { x.AssignedStaffId, x.LastMessageAt, x.Id });
        c.HasIndex(x => new { x.Status, x.LastMessageAt, x.Id });
        c.HasIndex(x => x.TournamentId);
        c.ToTable("Conversations", t => t.HasCheckConstraint("CK_Conversations_SupportScope", "`VenueId` IS NULL OR `TournamentId` IS NULL"));
        model.Entity<Message>().HasIndex(x => new { x.ConversationId, x.IsDeleted, x.SentAt, x.Id });
        model.Entity<Message>().HasIndex(x => x.ConversationId);

        var g = model.Entity<SupportContactGrant>();
        g.ToTable("SupportContactGrants", t => t.HasCheckConstraint("CK_SupportContactGrants_Scope", "`VenueId` IS NULL OR `TournamentId` IS NULL"));
        g.HasKey(x => x.Id);
        g.Property(x => x.Reason).HasMaxLength(500).IsRequired();
        g.Property(x => x.CreatedAt).HasColumnType("datetime(6)");
        g.HasIndex(x => new { x.OperatorId, x.CustomerId }).IsUnique();
        g.HasIndex(x => x.CustomerId); g.HasIndex(x => x.TournamentId);
        g.HasOne<User>().WithMany().HasForeignKey(x => x.OperatorId).OnDelete(DeleteBehavior.Restrict);
        g.HasOne<User>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        g.HasOne<User>().WithMany().HasForeignKey(x => x.GrantedByUserId).OnDelete(DeleteBehavior.Restrict);
        g.HasOne<Venue>().WithMany().HasForeignKey(x => x.VenueId).OnDelete(DeleteBehavior.Restrict);
        // TournamentId is scalar. Existing tournaments is supplemental SQL, not EF-managed.
        // Future migration must add its FK to tournaments(id) explicitly without adopting that table.

        var e = model.Entity<SupportConversationEvent>();
        e.ToTable("SupportConversationEvents"); e.HasKey(x => x.Id);
        e.HasOne(x => x.Conversation).WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Restrict);
        e.HasOne<User>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        e.Property(x => x.EventType).HasMaxLength(30).UseCollation("utf8mb4_bin").IsRequired();
        e.Property(x => x.OldStatus).HasMaxLength(30).UseCollation("utf8mb4_bin");
        e.Property(x => x.NewStatus).HasMaxLength(30).UseCollation("utf8mb4_bin").IsRequired();
        e.Property(x => x.Note).HasMaxLength(500);
        e.Property(x => x.CreatedAt).HasColumnType("datetime(6)");
        e.HasIndex(x => new { x.ConversationId, x.Id });
        // Deliberately no FKs for OldAssigneeId/NewAssigneeId.
    }
}
