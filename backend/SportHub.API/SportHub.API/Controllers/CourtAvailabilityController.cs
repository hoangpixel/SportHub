using Microsoft.AspNetCore.Mvc;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api/courts")]
public class CourtAvailabilityController(IBookingService bookingService) : ControllerBase
{
    [HttpGet("{courtId}/availability")]
    public async Task<IActionResult> GetAvailability(int courtId, [FromQuery] DateTime date)
    {
        try
        {
            return Ok(await bookingService.GetAvailabilityAsync(courtId, date));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }
}
