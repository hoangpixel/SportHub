using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.DTOs.Booking;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api/bookings")]
public class BookingController(IBookingService bookingService, PrivateBookingWriter writer) : ControllerBase
{
    [Authorize(Policy = Permissions.CreateBooking)]
    [HttpGet("pending-personal")]
    public async Task<IActionResult> CurrentPersonalHold()
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            return Forbid();
        }
        return Ok(new { bookingId = await writer.CurrentPersonalHoldAsync(userId.Value) });
    }
    [Authorize(Policy = Permissions.CreateBooking)]
    [HttpPost("quote")]
    public async Task<IActionResult> Quote([FromBody] CreateBookingRequest request)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            return Forbid();
        }
        try
        {
            return Ok(await writer.QuoteAsync(userId.Value, request));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message,
                currentTotal = exception.CurrentTotal,
                pendingBookingId = exception.PendingBookingId
            });
        }
    }

    [Authorize(Policy = Permissions.CreateBooking)]
    [HttpPost]
    public async Task<IActionResult> CreateBooking([FromBody] CreateBookingRequest request)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            return Forbid();
        }
        try
        {
            return StatusCode(201, await bookingService.CreateBookingAsync(userId.Value, request));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message,
                currentTotal = exception.CurrentTotal,
                pendingBookingId = exception.PendingBookingId
            });
        }
    }
}
