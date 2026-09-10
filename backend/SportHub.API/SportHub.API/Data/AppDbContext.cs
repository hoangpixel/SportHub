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

        // Module Người 2: Venue, Court, Schedule, TimeSlot, Price
        public DbSet<Venue> Venues { get; set; }
        public DbSet<Court> Courts { get; set; }
        public DbSet<CourtSchedule> CourtSchedules { get; set; }
        public DbSet<TimeSlot> TimeSlots { get; set; }
        public DbSet<CourtPrice> CourtPrices { get; set; }
    }
}