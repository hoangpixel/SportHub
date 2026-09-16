using Microsoft.AspNetCore.Mvc;
using SportHub.API.Services;

namespace SportHub.API.Controllers
{
    [ApiController]
    [Route("api/courts")]
    public class CourtAvailabilityController : ControllerBase
    {
        private readonly IBookingService _bookingService;

        public CourtAvailabilityController(
            IBookingService bookingService)
        {
            _bookingService = bookingService;
        }

        [HttpGet("{courtId}/availability")]
        public async Task<IActionResult> GetAvailability(
            int courtId,
            [FromQuery] DateTime date)
        {
            var result =
                await _bookingService.GetAvailabilityAsync(
                    courtId,
                    date
                );

            return Ok(result);
        }
    }
}