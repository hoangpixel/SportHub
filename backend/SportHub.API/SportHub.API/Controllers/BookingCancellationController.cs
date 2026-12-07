using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed record ConfirmBookingCancellation(
    Guid RequestId,
    decimal ExpectedRefundAmount,
    string? PolicyVersion);

[ApiController]
[Authorize(Policy = Permissions.ViewOwnBookings)]
[Route("api/bookings/{bookingId:int}/cancellation")]
public sealed class BookingCancellationController(BookingCancellationService cancellations) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Quote(int bookingId) =>
        Execute(async userId => await cancellations.QuoteAsync(userId, bookingId));

    [HttpPost]
    public Task<IActionResult> Cancel(
        int bookingId,
        ConfirmBookingCancellation request) =>
        Execute(async userId =>
        await cancellations.CancelAsync(
            userId,
            bookingId,
            request.RequestId,
            request.ExpectedRefundAmount,
            request.PolicyVersion));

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
        catch (BookingRequestException failure)
        {
            return StatusCode(failure.StatusCode, new
            {
                message = failure.Message,
                code = failure.Code
            });
        }
    }
}
