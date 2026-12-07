using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[Authorize(Policy = Permissions.CreateBooking)]
[Route("api/bookings")]
public sealed class PrivateBookingHistoryController(PrivateBookingReviewService reviews) : ControllerBase
{
    [HttpGet("mine")]
    public Task<IActionResult> List(
        int skip = 0,
        int take = 50) =>
        Execute(async userId => await reviews.ListBookingsAsync(
        userId,
        skip,
        take));

    [HttpGet("{bookingId:int}")]
    public Task<IActionResult> Get(int bookingId) =>
        Execute(async userId => await reviews.GetBookingAsync(userId, bookingId));

    private async Task<IActionResult> Execute(Func<int, Task<object>> operation)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            return Forbid();
        }
        try
        {
            return Ok(await operation(userId.Value));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message
            });
        }
    }
}

