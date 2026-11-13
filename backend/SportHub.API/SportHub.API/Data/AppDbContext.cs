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

        public DbSet<Role> Roles { get; set; }

        public DbSet<UserRole> UserRoles { get; set; }

        public DbSet<UserProfile> UserProfiles { get; set; }

        public DbSet<Sport> Sports { get; set; }

        public DbSet<UserSportRank> UserSportRanks { get; set; }

        public DbSet<Permission> Permissions { get; set; }

        public DbSet<RolePermission> RolePermissions { get; set; }
        
        public DbSet<Booking> Bookings { get; set; }

        public DbSet<BookingDetail> BookingDetails { get; set; }

        public DbSet<Payment> Payments { get; set; }

        public DbSet<Voucher> Vouchers { get; set; }

        public DbSet<VoucherUsage> VoucherUsages { get; set; }

        public DbSet<Review> Reviews { get; set; }

        public DbSet<Conversation> Conversations { get; set; }
        
        public DbSet<Message> Messages { get; set; }

        protected override void OnModelCreating(
            ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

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
                .HasForeignKey(ur => ur.UserId);


            modelBuilder.Entity<UserRole>()
                .HasOne(ur => ur.Role)
                .WithMany(r => r.UserRoles)
                .HasForeignKey(ur => ur.RoleId);


            // USER_PROFILE 1 - 1 USER
            modelBuilder.Entity<UserProfile>()
                .HasIndex(p => p.UserId)
                .IsUnique();


            modelBuilder.Entity<UserProfile>()
                .HasOne(p => p.User)
                .WithOne(u => u.Profile)
                .HasForeignKey<UserProfile>(
                    p => p.UserId
                );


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
                .HasForeignKey(rp => rp.RoleId);

            modelBuilder.Entity<RolePermission>()
                .HasOne(rp => rp.Permission)
                .WithMany(p => p.RolePermissions)
                .HasForeignKey(rp => rp.PermissionId);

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

            modelBuilder.Entity<BookingDetail>()
                .HasOne(bd => bd.Booking)
                .WithMany(b => b.BookingDetails)
                .OnDelete(DeleteBehavior.Cascade);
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