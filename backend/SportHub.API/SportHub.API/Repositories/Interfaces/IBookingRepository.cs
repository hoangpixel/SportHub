using SportHub.API.Entities;

namespace SportHub.API.Repositories
{
    public interface IBookingRepository
    {
        Task<bool> HasBookingConflictAsync(
            int courtId,
            DateTime date,
            int timeSlotId
        );

        Task<List<int>> GetBookedTimeSlotIdsAsync(
            int courtId,
            DateTime date
        );

        Task AddBookingAsync(Booking booking);

        Task SaveChangesAsync();
    }
}