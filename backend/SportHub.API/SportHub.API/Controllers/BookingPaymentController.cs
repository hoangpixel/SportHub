using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed record StartPayOSPaymentRequest(int? PriceRevision = null, decimal? ExpectedTotal = null);

[ApiController]
[Authorize(Policy = Permissions.CreateBooking)]
[Route("api/bookings/{bookingId:int}/payment")]
public sealed class BookingPaymentController(
    BookingPaymentReader payments,
    PayOSPaymentService payOS) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Get(int bookingId) => Execute(userId => payments.GetAsync(userId, bookingId));

    [HttpPost("payos")]
    public Task<IActionResult> StartPayOS(int bookingId, StartPayOSPaymentRequest request) =>
        Execute(userId => payOS!.StartAsync(userId, bookingId, request.PriceRevision, request.ExpectedTotal));

    private async Task<IActionResult> Execute(Func<int, Task<BookingPaymentReceipt>> operation)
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
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }
}

