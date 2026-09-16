using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Booking;
using SportHub.API.Exceptions;
using SportHub.API.Services;

namespace SportHub.API.Controllers
{
    [ApiController]
    [Route("api/bookings")]
    public class BookingController : ControllerBase
    {
        private readonly IBookingService _bookingService;

        public BookingController(
            IBookingService bookingService)
        {
            _bookingService = bookingService;
        }

        [HttpPost]
        public async Task<IActionResult> CreateBooking(
            [FromBody] CreateBookingRequest request)
        {
            try
            {
                // Tạm thời hard-code để test.
                // Sau này lấy UserId từ JWT.
                int userId = 1;

                var result =
                    await _bookingService.CreateBookingAsync(
                        userId,
                        request
                    );

                return StatusCode(201, result);
            }
            catch (ConflictException ex)
            {
                return Conflict(new
                {
                    message = ex.Message
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new
                {
                    message = ex.Message
                });
            }
        }
    }
}