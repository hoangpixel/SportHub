using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed record OwnerCancelBookingRequest(string Reason);

[ApiController, Authorize(Policy = Permissions.ManageBookings), Route("api/owner/bookings")]
public sealed class OwnerBookingCancellationController(AppDbContext db) : ControllerBase
{
    [HttpPost("{bookingId:int}/cancel")]
    public async Task<IActionResult> Cancel(
        int bookingId,
        OwnerCancelBookingRequest request,
        CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
        {
            return BadRequest(new { message = "Ly do huy tu 1 den 500 ky tu." });
        }
        var actor = VenueAccess.UserId(User);
        if (!actor.HasValue)
        {
            return Forbid();
        }
        await using var scope = await BookingMutationLock.BeginAsync(db, bookingId);
        var booking = await db.Bookings
            .Include(x => x.BookingDetails)
            .ThenInclude(x => x.Booking)
            .Include(x => x.Payments)
            .SingleOrDefaultAsync(x => x.Id == bookingId, token);
        if (booking == null)
        {
            return NotFound();
        }
        var courtIds = booking.BookingDetails.Select(x => x.CourtId).Distinct().ToArray();
        var allowed = VenueAccess.IsAdmin(User)
            || await db.Courts.AnyAsync(court => courtIds.Contains(court.Id)
            && db.Venues.Any(venue => venue.Id == court.VenueId
            && venue.OwnerId == actor.Value), token);
        if (!allowed)
        {
            return Forbid();
        }
        if (booking.BookingGroupId.HasValue)
        {
            return Conflict(new { message = "Can xu ly huy tren ca nhom dat san co dinh." });
        }
        if (booking.Status is BookingStatus.Cancelled or BookingStatus.Rejected)
        {
            return Ok(new
            {
                bookingId,
                status = booking.Status.ToString().ToUpperInvariant()
            });
        }
        booking.Status = BookingStatus.Cancelled;
        booking.CancellationReason = request.Reason.Trim();
        booking.CancelledAtUtc = DateTime.UtcNow;
        await PendingBookingService.InvalidateAttemptsAsync(db, booking.Id, "OWNER_CANCELLED");
        await PendingBookingService.ReleaseVoucherReservationAsync(db, booking.Id);
        foreach (var payment in booking.Payments.Where(x => x.Status == PaymentStatus.Success))
        {
            payment.ReconciliationReason ??= "OWNER_CANCELLED_REFUND_REQUIRED";
        }
        await db.SaveChangesAsync(token);
        await scope.CommitAsync();
        return Ok(new
        {
            bookingId,
            status = "CANCELLED",
            reason = booking.CancellationReason
        });
    }
}
