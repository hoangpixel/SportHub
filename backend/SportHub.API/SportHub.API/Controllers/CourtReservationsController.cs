using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public class ReserveCourtDto
{
    public required DateTime Date { get; set; }
    [Required, MinLength(1), MaxLength(24)]
    public List<int> TimeSlotIds { get; set; } = [];
    [StringLength(500)]
    public string? Note { get; set; }
    public string? VoucherCode { get; set; }
    public required Guid RequestId { get; set; }
    [Range(0, 9999999999d)]
    public required decimal ExpectedTotal { get; set; }
}

[ApiController]
[Route("api/courts/{courtId:int}/reservations")]
public class CourtReservationsController(
    AppDbContext context,
    CourtUsageReader usage,
    CourtBookingStore store) : ControllerBase
{
    [Authorize(Policy = Permissions.CreateBooking)]
    [HttpPost]
    public async Task<IActionResult> Reserve(int courtId, ReserveCourtDto dto)
    {
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            return Forbid();
        }
        try
        {
            var result = await new PrivateBookingWriter(context, usage, store).CreateAsync(userId.Value, new()
            {
                CourtId = courtId,
                Date = dto.Date,
                TimeSlotIds = dto.TimeSlotIds,
                RequestId = dto.RequestId,
                ExpectedTotal = dto.ExpectedTotal,
                Note = dto.Note,
                VoucherCode = dto.VoucherCode
            });
            return result.Replayed ? Ok(result.Receipt) : StatusCode(201, result.Receipt);
        }
        catch (BookingRequestException exception)
        {
            return exception.StatusCode switch
            {
                400 => BadRequest(new { message = exception.Message }),
                409 => Conflict(new
                {
                    message = exception.Message,
                    currentTotal = exception.CurrentTotal,
                    pendingBookingId = exception.PendingBookingId
                }),
                _ => StatusCode(exception.StatusCode, new { message = exception.Message })
            };
        }
    }
}
