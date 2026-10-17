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

        public DbSet<Role> Roles { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<Sport> Sports { get; set; }

        // Module Người 2: Venue, Court, Schedule, TimeSlot, Price
        public DbSet<Venue> Venues { get; set; }
        public DbSet<Court> Courts { get; set; }
        public DbSet<CourtSchedule> CourtSchedules { get; set; }
        public DbSet<TimeSlot> TimeSlots { get; set; }
        public DbSet<CourtPrice> CourtPrices { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<User>().HasIndex(user => user.Username).IsUnique();
            modelBuilder.Entity<User>().HasIndex(user => user.Email).IsUnique();
            modelBuilder.Entity<Sport>().HasIndex(sport => sport.Name).IsUnique();
            modelBuilder.Entity<Sport>().Property(sport => sport.Status).HasDefaultValue("ACTIVE");
            modelBuilder.Entity<User>().Property(user => user.Status).HasDefaultValue("ACTIVE");

            modelBuilder.Entity<Venue>()
                .HasOne(venue => venue.Owner)
                .WithMany(user => user.Venues)
                .HasForeignKey(venue => venue.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Court>()
                .HasOne(court => court.Sport)
                .WithMany(sport => sport.Courts)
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
        }
    }
}