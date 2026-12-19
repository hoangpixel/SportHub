using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController]
[Route("api")]
public sealed class BookingAttendanceController(BookingAttendanceService attendance) : ControllerBase
{
    public sealed record ScanRequest([Required, StringLength(140)] string Code);
    public sealed record AttendanceUpdate([Range(1, int.MaxValue)] int BookingId, [Required] DateOnly? Day,
        [Required, RegularExpression("^(CHECK_IN|CHECK_OUT|NO_SHOW)$")] string Action);

    [HttpPost("bookings/{bookingId:int}/check-in-code")]
    [Authorize(Policy = Permissions.ViewOwnBookings)]
    public Task<IActionResult> Code(int bookingId, CancellationToken token)
    {
        Response.Headers.CacheControl = "no-store";
        return Read(async () => VenueAccess.UserId(User) is int id
            ? Ok(await attendance.CustomerCode(bookingId, id, token)) : Forbid());
    }

    [HttpGet("operations/venues/{venueId:int}/attendance")]
    [Authorize(Policy = Permissions.OperateCourts)]
    public Task<IActionResult> List(int venueId, [FromQuery] DateOnly? day, CancellationToken token) =>
        Read(async () => Ok(await attendance.List(User, venueId, day, token)));

    [HttpPost("operations/venues/{venueId:int}/attendance/scan")]
    [Authorize(Policy = Permissions.OperateCourts)]
    public Task<IActionResult> Scan(int venueId, ScanRequest request, CancellationToken token) =>
        Read(async () => Ok(await attendance.Scan(User, venueId, request.Code.Trim(), token)));

    [HttpPut("operations/venues/{venueId:int}/attendance/{sessionId:int}")]
    [Authorize(Policy = Permissions.OperateCourts)]
    public Task<IActionResult> Update(
        int venueId,
        int sessionId,
        AttendanceUpdate request,
        CancellationToken token) =>
        Read(async () => Ok(await attendance.Record(User, venueId, request.BookingId, sessionId,
            request.Day!.Value, request.Action, token)));

    private async Task<IActionResult> Read(Func<Task<IActionResult>> run)
    {
        try
        {
            return await run();
        }
        catch (BookingRequestException error)
        {
            return StatusCode(error.StatusCode, new
            {
                message = error.Message
            });
        }
    }
}
