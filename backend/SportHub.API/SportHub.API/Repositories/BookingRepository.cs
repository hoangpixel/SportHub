using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Repositories
{
    public class BookingRepository : IBookingRepository
    {
        private readonly AppDbContext _context;

        public BookingRepository(AppDbContext context)
        {
            _context = context;
        }

        public async Task<bool> HasBookingConflictAsync(
            int courtId,
            DateTime date,
            int timeSlotId)
        {
            var startDate = date.Date;
            var endDate = startDate.AddDays(1);

            return await _context.BookingDetails
                .AnyAsync(bd =>
                    bd.CourtId == courtId &&
                    bd.TimeSlotId == timeSlotId &&
                    bd.Date >= startDate &&
                    bd.Date < endDate &&
                    bd.Booking.Status != BookingStatus.Cancelled
                );
        }

        public async Task<List<int>> GetBookedTimeSlotIdsAsync(
            int courtId,
            DateTime date)
        {
            var startDate = date.Date;
            var endDate = startDate.AddDays(1);

            return await _context.BookingDetails
                .Where(bd =>
                    bd.CourtId == courtId &&
                    bd.Date >= startDate &&
                    bd.Date < endDate &&
                    bd.Booking.Status != BookingStatus.Cancelled
                )
                .Select(bd => bd.TimeSlotId)
                .ToListAsync();
        }

        public async Task AddBookingAsync(Booking booking)
        {
            await _context.Bookings.AddAsync(booking);
        }

        public async Task SaveChangesAsync()
        {
            await _context.SaveChangesAsync();
        }
    }
}