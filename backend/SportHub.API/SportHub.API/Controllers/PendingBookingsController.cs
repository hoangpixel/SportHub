using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed record PendingVoucherRequest([MaxLength(50)] string? VoucherCode);
public sealed record ChangePendingVoucherRequest(
    [MaxLength(50)] string? VoucherCode,
    [Range(0, int.MaxValue)] int? PriceRevision,
    [Range(typeof(decimal), "0", "9999999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true)] decimal? ExpectedTotal);

[ApiController]
[Authorize(Policy = Permissions.CreateBooking)]
[Route("api/bookings/{bookingId:int}")]
public sealed class PendingBookingsController(PendingBookingService bookings) : ControllerBase
{
    [HttpPost("cancel")]
    public Task<IActionResult> Cancel(int bookingId) =>
        Execute(async userId => await bookings.CancelAsync(userId, bookingId));
    [HttpPost("voucher/quote")]
    public Task<IActionResult> Quote(
        int bookingId,
        PendingVoucherRequest request) =>
        Execute(async userId => await bookings.QuoteAsync(
        userId,
        bookingId,
        request.VoucherCode));
    [HttpPut("voucher")]
    public Task<IActionResult> Change(
        int bookingId,
        ChangePendingVoucherRequest request) =>
        Execute(async userId =>
    {
        if (!request.PriceRevision.HasValue || !request.ExpectedTotal.HasValue)
        {
            throw new BookingRequestException(400, "Can revision va tong tien da xac nhan.");
        }
        return await bookings.ChangeVoucherAsync(
            userId,
            bookingId,
            request.VoucherCode,
            request.PriceRevision.Value,
            request.ExpectedTotal.Value);
    });
    private async Task<IActionResult> Execute(Func<int, Task<object>> action)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            return Forbid();
        }
        try
        {
            return Ok(await action(userId.Value));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message,
                code = exception.Code,
                currentTotal = exception.CurrentTotal
            });
        }
    }
}
