using SportHub.API.DTOs.Booking;

namespace SportHub.API.Services
{
    public interface IBookingService
    {
        Task<AvailabilityResponse> GetAvailabilityAsync(
            int courtId,
            DateTime date
        );

        Task<BookingResponse> CreateBookingAsync(
            int userId,
            CreateBookingRequest request
        );
    }
}