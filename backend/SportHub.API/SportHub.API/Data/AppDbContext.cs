using Microsoft.EntityFrameworkCore;
using SportHub.API.Entities;

namespace SportHub.API.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(
            DbContextOptions<AppDbContext> options
        ) : base(options)
        {
        }

        public DbSet<User> Users { get; set; }
        public DbSet<UserAuthProvider> UserAuthProviders { get; set; }
        public DbSet<PasswordResetChallenge> PasswordResetChallenges { get; set; }
        public DbSet<PasswordResetRateBucket> PasswordResetRateBuckets { get; set; }

        public DbSet<Role> Roles { get; set; }

        public DbSet<UserRole> UserRoles { get; set; }

        public DbSet<UserProfile> UserProfiles { get; set; }

        public DbSet<Sport> Sports { get; set; }

        public DbSet<UserSportRank> UserSportRanks { get; set; }
        public DbSet<RankSeason> RankSeasons { get; set; }
        public DbSet<UserSeasonRankResult> UserSeasonRankResults { get; set; }
        public DbSet<UserSeasonEnrollment> UserSeasonEnrollments { get; set; }
        public DbSet<RankSeasonVoidAudit> RankSeasonVoidAudits { get; set; }
        public DbSet<RankSeasonLifecycleAudit> RankSeasonLifecycleAudits { get; set; }
        public DbSet<RankSeasonFinalizationAudit> RankSeasonFinalizationAudits { get; set; }

        public DbSet<Permission> Permissions { get; set; }

        public DbSet<RolePermission> RolePermissions { get; set; }

        public DbSet<Booking> Bookings { get; set; }
        public DbSet<BookingGroup> BookingGroups { get; set; }
        public DbSet<RecurringBookingRequest> RecurringBookingRequests { get; set; }

        public DbSet<BookingDetail> BookingDetails { get; set; }
        public DbSet<BookingParticipant> BookingParticipants { get; set; }
        public DbSet<BookingAuditLog> BookingAuditLogs { get; set; }
        public DbSet<NotificationOutbox> NotificationOutboxes { get; set; }

        public DbSet<Payment> Payments { get; set; }
        public DbSet<PaymentAllocation> PaymentAllocations { get; set; }
        public DbSet<PaymentReviewNote> PaymentReviewNotes { get; set; }
        public DbSet<BankHubConnection> BankHubConnections { get; set; }
        public DbSet<BankHubAttempt> BankHubAttempts { get; set; }
        public DbSet<SePayReceiverAccount> SePayReceiverAccounts { get; set; }
        public DbSet<SePayReceiverRoute> SePayReceiverRoutes { get; set; }
        public DbSet<SePayAttempt> SePayAttempts { get; set; }
        public DbSet<SePayEvent> SePayEvents { get; set; }
        public DbSet<BankHubEvent> BankHubEvents { get; set; }
        public DbSet<PayOSWebhookEvent> PayOSWebhookEvents { get; set; }
        public DbSet<BookingRefund> BookingRefunds { get; set; }

        public DbSet<Voucher> Vouchers { get; set; }

        public DbSet<VoucherUsage> VoucherUsages { get; set; }
        public DbSet<VoucherReservation> VoucherReservations { get; set; }

        public DbSet<Review> Reviews { get; set; }

        public DbSet<Conversation> Conversations { get; set; }

        public DbSet<Message> Messages { get; set; }

        public DbSet<Team> Teams { get; set; }
        public DbSet<TeamMember> TeamMembers { get; set; }
        public DbSet<TeamInvitation> TeamInvitations { get; set; }
        public DbSet<Venue> Venues { get; set; }
        public DbSet<VenueStaffAssignment> VenueStaffAssignments { get; set; }
        public DbSet<CourtUseSession> CourtUseSessions { get; set; }
        public DbSet<BookingAttendance> BookingAttendances { get; set; }
        public DbSet<MatchSportsmanshipConfirmation> MatchSportsmanshipConfirmations { get; set; }
        public DbSet<Court> Courts { get; set; }
        public DbSet<CourtSchedule> CourtSchedules { get; set; }
        public DbSet<TimeSlot> TimeSlots { get; set; }
        public DbSet<CourtPrice> CourtPrices { get; set; }

        private void ProtectSeasonSnapshots()
        {
            if (ChangeTracker.Entries<RankSeasonFinalizationAudit>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            {
                throw new InvalidOperationException("Finalization decisions are append-only.");
            }
            if (ChangeTracker.Entries<RankSeasonLifecycleAudit>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            {
                throw new InvalidOperationException("Lifecycle decisions are append-only.");
            }
            if (ChangeTracker.Entries<RankSeasonVoidAudit>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            {
                throw new InvalidOperationException("VOID decisions are immutable; no update or delete/reinsert.");
            }
            if (ChangeTracker.Entries<MatchSportsmanshipConfirmation>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            {
                throw new InvalidOperationException("Confirmed match sportsmanship scores are immutable.");
            }
            if (ChangeTracker.Entries<UserSeasonRankResult>().Any(entry => entry.State == EntityState.Modified))
            {
                throw new InvalidOperationException("Season snapshots are immutable; insert once and never overwrite.");
            }
            if (ChangeTracker.Entries<UserSeasonEnrollment>().Any(entry => entry.State == EntityState.Modified))
            {
                throw new InvalidOperationException("Season enrollment baselines are immutable.");
            }
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            ProtectSeasonSnapshots();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(
            bool acceptAllChangesOnSuccess,
            CancellationToken cancellationToken = default)
        {
            ProtectSeasonSnapshots();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        }
    }
}
