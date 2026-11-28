using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed record StartMockPaymentRequest(Guid RequestId, int? PriceRevision = null, decimal? ExpectedTotal = null);
public sealed record MockPaymentResultRequest(string? Result);
public sealed record StartPayOSPaymentRequest(int? PriceRevision = null, decimal? ExpectedTotal = null);

[ApiController]
[Authorize(Policy = Permissions.CreateBooking)]
[Route("api/bookings/{bookingId:int}/payment")]
public sealed class BookingPaymentController(MockPaymentService payments, PayOSPaymentService? payOS = null) : ControllerBase
{
    [HttpGet]
    public Task<IActionResult> Get(int bookingId) => Execute(userId => payments.GetAsync(userId, bookingId));

    [HttpPost("payos")]
    public Task<IActionResult> StartPayOS(int bookingId, StartPayOSPaymentRequest request) =>
        Execute(userId => payOS!.StartAsync(userId, bookingId, request.PriceRevision, request.ExpectedTotal));

    [HttpPost("attempts")]
    public Task<IActionResult> Start(int bookingId, StartMockPaymentRequest request) =>
        Execute(userId => payments.StartAsync(userId, bookingId, request.RequestId, request.PriceRevision, request.ExpectedTotal));

    [HttpPost("attempts/{paymentId:int}/mock-result")]
    public Task<IActionResult> Complete(int bookingId, int paymentId, MockPaymentResultRequest request) =>
        Execute(userId => payments.CompleteAsync(userId, bookingId, paymentId, request.Result));

    private async Task<IActionResult> Execute(Func<int, Task<BookingPaymentReceipt>> operation)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue) return Forbid();
        try { return Ok(await operation(userId.Value)); }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message });
        }
    }
}

