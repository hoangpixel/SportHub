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
            if(ChangeTracker.Entries<RankSeasonFinalizationAudit>().Any(e=>e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Finalization decisions are append-only.");
            if(ChangeTracker.Entries<RankSeasonLifecycleAudit>().Any(e=>e.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Lifecycle decisions are append-only.");
            if (ChangeTracker.Entries<RankSeasonVoidAudit>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("VOID decisions are immutable; no update or delete/reinsert.");
            if (ChangeTracker.Entries<MatchSportsmanshipConfirmation>().Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
                throw new InvalidOperationException("Confirmed match sportsmanship scores are immutable.");
            if (ChangeTracker.Entries<UserSeasonRankResult>().Any(entry => entry.State == EntityState.Modified))
                throw new InvalidOperationException("Season snapshots are immutable; insert once and never overwrite.");
            if (ChangeTracker.Entries<UserSeasonEnrollment>().Any(entry => entry.State == EntityState.Modified))
                throw new InvalidOperationException("Season enrollment baselines are immutable.");
        }

        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            ProtectSeasonSnapshots();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            ProtectSeasonSnapshots();
            return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        protected override void OnModelCreating(
            ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<PaymentAllocation>().HasKey(x => new { x.PaymentId, x.BookingDetailId });
            modelBuilder.Entity<PaymentAllocation>().HasOne(x => x.Payment).WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PaymentAllocation>().HasOne<BookingDetail>().WithMany().HasForeignKey(x => x.BookingDetailId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PaymentAllocation>().HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PaymentAllocation>().Property(x => x.Amount).HasPrecision(18,2);
            modelBuilder.Entity<PaymentAllocation>().HasIndex(x => new { x.OwnerId, x.VenueId, x.CourtId });
            modelBuilder.Entity<BookingGroup>().HasIndex(x => new { x.UserId, x.RequestId }).IsUnique();
            modelBuilder.Entity<BookingGroup>().HasIndex(x => new { x.Status, x.ExpiresAt });
            modelBuilder.Entity<BookingGroup>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<BookingGroup>().HasOne(x => x.Court).WithMany().HasForeignKey(x => x.CourtId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Booking>().HasOne(x => x.BookingGroup).WithMany(x => x.Bookings).HasForeignKey(x => x.BookingGroupId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<RecurringBookingRequest>().HasIndex(x => x.BookingGroupId).IsUnique();
            modelBuilder.Entity<RecurringBookingRequest>().HasOne(x => x.BookingGroup).WithOne().HasForeignKey<RecurringBookingRequest>(x => x.BookingGroupId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<RecurringBookingRequest>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<RecurringBookingRequest>().HasOne(x => x.Court).WithMany().HasForeignKey(x => x.CourtId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<VoucherReservation>().HasIndex(x => x.BookingId).IsUnique();
            modelBuilder.Entity<VoucherReservation>().HasIndex(x => new { x.VoucherId, x.ExpiresAtUtc });
            modelBuilder.Entity<VoucherReservation>().HasIndex(x => new { x.VoucherId, x.UserId, x.ExpiresAtUtc });
            modelBuilder.Entity<VoucherReservation>().HasOne(x => x.Voucher).WithMany().HasForeignKey(x => x.VoucherId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<VoucherReservation>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<VoucherReservation>().HasOne(x => x.Booking).WithMany().HasForeignKey(x => x.BookingId).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<PaymentReviewNote>().HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<PaymentReviewNote>().HasOne<User>().WithMany().HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<SePayReceiverAccount>().HasIndex(x => new { x.OwnerId, x.TestMode, x.Status });
            modelBuilder.Entity<SePayReceiverAccount>().HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<SePayReceiverRoute>().HasKey(x => new { x.OwnerId, x.TestMode });
            modelBuilder.Entity<SePayReceiverRoute>().HasIndex(x => new { x.Bank, x.AccountNumber, x.TestMode }).IsUnique();
            modelBuilder.Entity<SePayReceiverRoute>().HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<SePayAttempt>().HasIndex(x => x.Code).IsUnique();
            modelBuilder.Entity<SePayAttempt>().HasOne(x => x.Payment).WithOne().HasForeignKey<SePayAttempt>(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<SePayEvent>().Property(x => x.Amount).HasPrecision(18, 2);
            modelBuilder.Entity<BankHubConnection>().HasIndex(x => x.CompanyXid).IsUnique();
            modelBuilder.Entity<BankHubConnection>().HasIndex(x => x.LinkTokenXid).IsUnique();
            modelBuilder.Entity<BankHubConnection>().HasIndex(x => x.AccountXid).IsUnique();
            modelBuilder.Entity<BankHubConnection>().HasIndex(x => new { x.BankBin, x.AccountNumber }).IsUnique();
            modelBuilder.Entity<BankHubConnection>().HasOne<User>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<BankHubAttempt>().HasIndex(x => x.Code).IsUnique();
            modelBuilder.Entity<BankHubAttempt>().HasOne(x => x.Payment).WithOne().HasForeignKey<BankHubAttempt>(x => x.PaymentId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<BankHubEvent>().Property(x => x.Amount).HasPrecision(18, 2);
            modelBuilder.Entity<BankHubEvent>().HasIndex(x => new { x.OwnerId, x.ReceivedAtUtc });
            modelBuilder.ApplyConfiguration(new Configurations.TeamConfiguration());
            modelBuilder.ApplyConfiguration(new Configurations.TeamMemberConfiguration());
            modelBuilder.ApplyConfiguration(new Configurations.TeamInvitationConfiguration());

            // DBML already specifies a unique role name; enforce races at the database boundary.
            modelBuilder.Entity<Role>().Property(r => r.Name).HasMaxLength(50);
            modelBuilder.Entity<Role>().HasIndex(r => r.Name).IsUnique();

            // Keep the established physical table/status representation for integrated
            // modules; enforce DBML string limits without renaming shared tables.
            modelBuilder.Entity<User>().Property(u => u.Username).HasMaxLength(100).IsRequired();
            modelBuilder.Entity<User>().Property(u => u.Email).HasMaxLength(150).IsRequired();
            modelBuilder.Entity<User>().Property(u => u.PasswordHash).HasMaxLength(255).IsRequired(false);
            modelBuilder.Entity<User>().Property(u => u.Status).HasColumnType("int");

            modelBuilder.Entity<UserProfile>().Property(p => p.FullName).HasMaxLength(150);
            modelBuilder.Entity<UserProfile>().Property(p => p.Phone).HasMaxLength(20);
            modelBuilder.Entity<UserProfile>().Property(p => p.Gender).HasMaxLength(20);
            modelBuilder.Entity<UserProfile>().Property(p => p.AvatarUrl).HasMaxLength(500);
            modelBuilder.Entity<UserProfile>().Property(p => p.Address).HasMaxLength(255);
            modelBuilder.Entity<UserProfile>().Property(p => p.City).HasMaxLength(100);

            modelBuilder.Entity<Role>().Property(r => r.Description).HasMaxLength(255);
            modelBuilder.Entity<Permission>().Property(p => p.Name).HasMaxLength(100).IsRequired();
            modelBuilder.Entity<Permission>().Property(p => p.Description).HasMaxLength(255);
            modelBuilder.Entity<Sport>().Property(s => s.Name).HasMaxLength(100).IsRequired();
            modelBuilder.Entity<Sport>().Property(s => s.IconUrl).HasMaxLength(500);
            modelBuilder.Entity<Sport>().Property(s => s.Status).HasMaxLength(30).IsRequired();
            Configurations.SupportNotificationConfiguration.Configure(modelBuilder);
            Configurations.SupportDomainConfiguration.Configure(modelBuilder);
            modelBuilder.ApplyConfiguration(new Configurations.SupportTournamentOwnershipConfiguration());
            modelBuilder.ApplyConfiguration(new Configurations.UserAuthProviderConfiguration());
            modelBuilder.ApplyConfiguration<PasswordResetChallenge>(new Configurations.PasswordResetConfiguration());
            modelBuilder.ApplyConfiguration<PasswordResetRateBucket>(new Configurations.PasswordResetConfiguration());
            modelBuilder.Entity<CourtUseSession>().HasIndex(session => session.ActiveCourtId).IsUnique();
            modelBuilder.Entity<CourtUseSession>().HasIndex(session => session.BookingDetailId).IsUnique();
            modelBuilder.Entity<CourtUseSession>().HasOne(session => session.Court).WithMany()
                .HasForeignKey(session => session.CourtId).OnDelete(DeleteBehavior.Restrict);
            var attendance = modelBuilder.Entity<BookingAttendance>();
            attendance.HasOne<BookingDetail>().WithOne()
                .HasForeignKey<BookingAttendance>(row => row.BookingDetailId).OnDelete(DeleteBehavior.Restrict);
            attendance.HasOne<User>().WithMany().HasForeignKey(row => row.CheckedInBy).OnDelete(DeleteBehavior.Restrict);
            attendance.HasOne<User>().WithMany().HasForeignKey(row => row.CheckedOutBy).OnDelete(DeleteBehavior.Restrict);
            attendance.HasOne<User>().WithMany().HasForeignKey(row => row.NoShowBy).OnDelete(DeleteBehavior.Restrict);
            var sportsmanship = modelBuilder.Entity<MatchSportsmanshipConfirmation>();
            sportsmanship.HasOne<User>().WithMany().HasForeignKey(row => row.ConfirmedBy).OnDelete(DeleteBehavior.Restrict);
            sportsmanship.ToTable("match_sportsmanship", table =>
                table.HasCheckConstraint("CK_match_sportsmanship_penalties", "`team1_penalty` >= 0 AND `team2_penalty` >= 0"));
            modelBuilder.Entity<VenueStaffAssignment>().HasKey(assignment => new { assignment.VenueId, assignment.UserId });
            modelBuilder.Entity<VenueStaffAssignment>().HasOne(assignment => assignment.Venue).WithMany()
                .HasForeignKey(assignment => assignment.VenueId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<VenueStaffAssignment>().HasOne(assignment => assignment.User).WithMany()
                .HasForeignKey(assignment => assignment.UserId).OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Sport>()
                .Property(sport => sport.Status)
                .HasDefaultValueSql("('ACTIVE')");

            modelBuilder.Entity<User>()
                .Property(user => user.Status)
                .HasDefaultValue(SportHub.API.Enums.UserStatus.Active);

            modelBuilder.Entity<Venue>()
                .HasOne(venue => venue.Owner)
                .WithMany()
                .HasForeignKey(venue => venue.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Court>()
                .HasOne(court => court.Sport)
                .WithMany()
                .HasForeignKey(court => court.SportId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CourtSchedule>()
                .HasIndex(schedule => new { schedule.CourtId, schedule.DayOfWeek })
                .IsUnique();

            modelBuilder.Entity<TimeSlot>()
                .HasIndex(slot => new { slot.StartTime, slot.EndTime })
                .IsUnique();

            modelBuilder.Entity<CourtSchedule>()
                .Property(schedule => schedule.IsActive)
                .HasDefaultValue(true);

            modelBuilder.Entity<Venue>()
                .Property(venue => venue.Status)
                .HasDefaultValue("ACTIVE");

            modelBuilder.Entity<Court>()
                .Property(court => court.Status)
                .HasDefaultValue("AVAILABLE");

            modelBuilder.Entity<TimeSlot>()
                .Property(slot => slot.Status)
                .HasDefaultValue("ACTIVE");

            modelBuilder.Entity<CourtPrice>()
                .Property(price => price.Status)
                .HasDefaultValue("ACTIVE");

            modelBuilder.ApplyConfiguration(new Configurations.RankSeasonConfiguration());
            modelBuilder.ApplyConfiguration(new Configurations.UserSeasonRankResultConfiguration());
            modelBuilder.ApplyConfiguration(new Configurations.UserSeasonEnrollmentConfiguration());
            modelBuilder.ApplyConfiguration(new Configurations.RankSeasonVoidAuditConfiguration());
            modelBuilder.ApplyConfiguration(new Configurations.RankSeasonLifecycleAuditConfiguration());
            modelBuilder.ApplyConfiguration(new Configurations.RankSeasonFinalizationAuditConfiguration());

            // USER_ROLE
            modelBuilder.Entity<UserRole>()
                .HasIndex(ur => new
                {
                    ur.UserId,
                    ur.RoleId
                })
                .IsUnique();

            // USER_SPORT_RANK
            modelBuilder.Entity<UserSportRank>()
                .HasIndex(r => new 
                { 
                    r.UserId,
                    r.SportId 
                })
                .IsUnique();

            modelBuilder.Entity<UserSportRank>()
                .Property(x => x.RankTier)
                .HasConversion<string>()
                .HasMaxLength(30);

            modelBuilder.Entity<UserRole>()
                .HasOne(ur => ur.User)
                .WithMany(u => u.UserRoles)
                .HasForeignKey(ur => ur.UserId)
                .OnDelete(DeleteBehavior.Cascade);


            modelBuilder.Entity<UserRole>()
                .HasOne(ur => ur.Role)
                .WithMany(r => r.UserRoles)
                .HasForeignKey(ur => ur.RoleId)
                .OnDelete(DeleteBehavior.Cascade);


            // USER_PROFILE 1 - 1 USER
            modelBuilder.Entity<UserProfile>()
                .HasIndex(p => p.UserId)
                .IsUnique();


            modelBuilder.Entity<UserProfile>()
                .HasOne(p => p.User)
                .WithOne(u => u.Profile)
                .HasForeignKey<UserProfile>(
                    p => p.UserId
                )
                .OnDelete(DeleteBehavior.Cascade);


            // UNIQUE USERNAME
            modelBuilder.Entity<User>()
                .HasIndex(u => u.Username)
                .IsUnique();


            // UNIQUE EMAIL
            modelBuilder.Entity<User>()
                .HasIndex(u => u.Email)
                .IsUnique();


            // UNIQUE SPORT NAME
            modelBuilder.Entity<Sport>()
                .HasIndex(s => s.Name)
                .IsUnique();

            modelBuilder.Entity<Permission>()
                .HasIndex(p => p.Name)
                .IsUnique();

            modelBuilder.Entity<RolePermission>()
                .HasIndex(rp => new
                {
                    rp.RoleId,
                    rp.PermissionId
                })
                .IsUnique();

            modelBuilder.Entity<RolePermission>()
                .HasOne(rp => rp.Role)
                .WithMany(r => r.RolePermissions)
                .HasForeignKey(rp => rp.RoleId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RolePermission>()
                .HasOne(rp => rp.Permission)
                .WithMany(p => p.RolePermissions)
                .HasForeignKey(rp => rp.PermissionId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Review>()
                .HasOne(r => r.Booking)
                .WithOne(b => b.Review)
                .HasForeignKey<Review>(r => r.BookingId);

            modelBuilder.Entity<VoucherUsage>()
                .HasOne(vu => vu.Booking)
                .WithMany(b => b.VoucherUsages)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Payment>()
                .HasOne(p => p.Booking)
                .WithMany(b => b.Payments)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<BookingRefund>().HasOne(refund => refund.Booking).WithMany()
                .HasForeignKey(refund => refund.BookingId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<BookingRefund>().HasOne(refund => refund.Payment).WithMany()
                .HasForeignKey(refund => refund.PaymentId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<BookingRefund>().HasIndex(refund => refund.BookingId).IsUnique();
            modelBuilder.Entity<BookingRefund>().HasIndex(refund => refund.PaymentId).IsUnique();
            modelBuilder.Entity<BookingRefund>().HasIndex(refund => refund.RequestId).IsUnique();
            modelBuilder.Entity<BookingRefund>().HasIndex(refund => refund.Reference).IsUnique();
            modelBuilder.Entity<BookingRefund>().Property(refund => refund.RequestId).HasMaxLength(36);
            modelBuilder.Entity<BookingRefund>().Property(refund => refund.Reference).HasMaxLength(50);
            modelBuilder.Entity<BookingRefund>().Property(refund => refund.PolicyVersion).HasMaxLength(30);
            modelBuilder.Entity<BookingRefund>().Property(refund => refund.PaidAmount).HasPrecision(18, 2);
            modelBuilder.Entity<BookingRefund>().Property(refund => refund.Amount).HasPrecision(18, 2);
            modelBuilder.Entity<Voucher>().Property(voucher => voucher.Code).HasMaxLength(50);
            modelBuilder.Entity<Voucher>().HasIndex(voucher => voucher.Code).IsUnique();
            modelBuilder.Entity<Voucher>().Property(voucher => voucher.IsActive).HasDefaultValue(true);
            modelBuilder.Entity<Review>().HasIndex(review => new { review.CourtId, review.IsHidden, review.CreatedAt });
            modelBuilder.Entity<Review>().HasOne<User>().WithMany().HasForeignKey(review => review.ModeratedByUserId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<VoucherUsage>().HasIndex(usage => usage.BookingId).IsUnique();
            modelBuilder.Entity<Payment>().HasIndex(p => p.OrderCode).IsUnique();
            modelBuilder.Entity<Payment>().HasIndex(p => p.PaymentLinkId).IsUnique();
            modelBuilder.Entity<Payment>().Property(p => p.PaymentLinkId).HasMaxLength(100);
            modelBuilder.Entity<Payment>().Property(p => p.CheckoutUrl).HasMaxLength(1000);
            modelBuilder.Entity<Payment>().Property(p => p.ReconciliationReason).HasMaxLength(60);
            modelBuilder.Entity<PayOSWebhookEvent>().HasIndex(e => e.EventKey).IsUnique();
            modelBuilder.Entity<PayOSWebhookEvent>().Property(e => e.EventKey).HasMaxLength(64);
            modelBuilder.Entity<PayOSWebhookEvent>().Property(e => e.PaymentLinkId).HasMaxLength(100);
            modelBuilder.Entity<PayOSWebhookEvent>().Property(e => e.Reference).HasMaxLength(200);
            modelBuilder.Entity<PayOSWebhookEvent>().Property(e => e.Code).HasMaxLength(30);
            modelBuilder.Entity<PayOSWebhookEvent>().Property(e => e.Currency).HasMaxLength(10);
            modelBuilder.Entity<PayOSWebhookEvent>().Property(e => e.ProviderTransactionTime).HasMaxLength(100);
            modelBuilder.Entity<PayOSWebhookEvent>().Property(e => e.Outcome).HasMaxLength(60);
            modelBuilder.Entity<PayOSWebhookEvent>().HasOne<Payment>().WithMany().HasForeignKey(e => e.PaymentId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Payment>().Property(payment => payment.RequestId).HasMaxLength(36);
            modelBuilder.Entity<Payment>().HasIndex(payment => new { payment.BookingId, payment.RequestId }).IsUnique();


            modelBuilder.Entity<Booking>().Property(booking => booking.BookingCode).HasMaxLength(34);
            modelBuilder.Entity<Booking>().Property(booking => booking.BookingType)
                .HasColumnName("booking_type").HasMaxLength(30).HasDefaultValue("PRIVATE");
            modelBuilder.Entity<Booking>().Property(booking => booking.MinPlayers).HasColumnName("min_players");
            modelBuilder.Entity<Booking>().Property(booking => booking.MaxPlayers).HasColumnName("max_players");
            modelBuilder.Entity<Booking>().Property(booking => booking.JoinDeadline).HasColumnName("join_deadline");
            modelBuilder.Entity<Booking>().Property(booking => booking.OpenPlayTitle)
                .HasColumnName("open_play_title").HasMaxLength(100);
            modelBuilder.Entity<Booking>().Property(booking => booking.OpenPlayLevel)
                .HasColumnName("open_play_level").HasMaxLength(30);
            modelBuilder.Entity<Booking>().HasIndex(booking => booking.BookingCode).IsUnique();
            modelBuilder.Entity<Booking>().HasOne(booking => booking.CreatedByUser).WithMany()
                .HasForeignKey(booking => booking.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<Booking>().Property(booking => booking.Note).HasMaxLength(500);
            modelBuilder.Entity<Booking>().Property(booking => booking.VoucherCode).HasMaxLength(50);
            modelBuilder.Entity<Booking>().Property(booking => booking.RequestVoucherCode).HasMaxLength(50);
            modelBuilder.Entity<Booking>().Property(booking => booking.RequestTotalAmount).HasPrecision(18, 2);
            modelBuilder.Entity<Booking>().Property(booking => booking.DeadlineSource).HasMaxLength(30);
            modelBuilder.Entity<Booking>().Property(booking => booking.CancellationReason).HasMaxLength(30);
            modelBuilder.Entity<Booking>().HasIndex(booking => new { booking.Status, booking.HoldExpiresAtUtc });
            modelBuilder.Entity<Payment>().Property(payment => payment.InvalidationReason).HasMaxLength(30);
            modelBuilder.Entity<Booking>().HasOne(booking => booking.Voucher).WithMany()
                .HasForeignKey(booking => booking.VoucherId).OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<BookingDetail>()
                .HasOne(bd => bd.Booking)
                .WithMany(b => b.BookingDetails)
                .OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<BookingParticipant>().ToTable("booking_participants", table =>
                table.HasCheckConstraint("ck_booking_participants_identity",
                    "((user_id IS NOT NULL AND guest_name IS NULL AND guest_phone IS NULL) OR " +
                    "(user_id IS NULL AND guest_name IS NOT NULL AND guest_phone IS NOT NULL AND added_by_user_id IS NOT NULL))"));
            modelBuilder.Entity<BookingParticipant>().Property(participant => participant.Status)
                .HasDefaultValue("JOINED");
            modelBuilder.Entity<BookingParticipant>().HasIndex(participant => new { participant.BookingId, participant.UserId })
                .IsUnique().HasDatabaseName("uq_booking_participants_1");
            modelBuilder.Entity<BookingParticipant>().HasIndex(participant => participant.BookingId)
                .HasDatabaseName("ix_booking_participants_2");
            modelBuilder.Entity<BookingParticipant>().HasIndex(participant => participant.UserId)
                .HasDatabaseName("ix_booking_participants_3");
            modelBuilder.Entity<BookingParticipant>().HasIndex(participant => participant.Status)
                .HasDatabaseName("ix_booking_participants_4");
            modelBuilder.Entity<BookingParticipant>().HasIndex(participant => participant.AddedByUserId)
                .HasDatabaseName("ix_booking_participants_added_by_user_id");
            modelBuilder.Entity<BookingParticipant>().HasOne(participant => participant.Booking)
                .WithMany(booking => booking.Participants).HasForeignKey(participant => participant.BookingId)
                .OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<BookingParticipant>().HasOne(participant => participant.User)
                .WithMany().HasForeignKey(participant => participant.UserId).OnDelete(DeleteBehavior.Restrict);
            modelBuilder.Entity<BookingParticipant>().HasOne(participant => participant.AddedByUser)
                .WithMany().HasForeignKey(participant => participant.AddedByUserId).OnDelete(DeleteBehavior.Restrict);
            // USER - USER SPORT RANK
            modelBuilder.Entity<UserSportRank>()
                .HasOne(r => r.User)
                .WithMany(u => u.SportRanks)
                .HasForeignKey(r => r.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            // SPORT - USER SPORT RANK
            modelBuilder.Entity<UserSportRank>()
                .HasOne(r => r.Sport)
                .WithMany(s => s.SportRanks)
                .HasForeignKey(r => r.SportId)
                .OnDelete(DeleteBehavior.Restrict);


            // CONVERSATION - CUSTOMER
            modelBuilder.Entity<Conversation>()
                .HasOne(c => c.Customer)
                .WithMany()
                .HasForeignKey(c => c.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);

            // CONVERSATION - ASSIGNED STAFF
            modelBuilder.Entity<Conversation>()
                .HasOne(c => c.AssignedStaff)
                .WithMany()
                .HasForeignKey(c => c.AssignedStaffId)
                .OnDelete(DeleteBehavior.SetNull);

            // CONVERSATION - MESSAGES
            modelBuilder.Entity<Message>()
                .HasOne(m => m.Conversation)
                .WithMany(c => c.Messages)
                .HasForeignKey(m => m.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);
        }
    }
}
