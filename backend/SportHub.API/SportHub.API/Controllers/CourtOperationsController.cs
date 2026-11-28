using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public class CourtStatusUpdate
{
    [Required, RegularExpression("^(AVAILABLE|UNAVAILABLE|MAINTENANCE)$")]
    public string Status { get; set; } = "";
}

public class CourtCheckIn
{
    [Required, StringLength(50)]
    public string BookingCode { get; set; } = "";
}

public class CourtReservationDecision : CourtCheckIn
{
    [Required, RegularExpression("^(CONFIRMED|REJECTED)$")]
    public string Status { get; set; } = "";
}

[ApiController]
[Authorize(Policy = Permissions.ViewCourts)]
[Route("api/operations/courts")]
public class CourtOperationsController(AppDbContext context, CourtUsageReader usage, IContractVenueScope contractScope) : ControllerBase
{
    private IQueryable<Court> ScopedCourts()
    {
        var userId = VenueAccess.UserId(User);
        var query = context.Courts.Include(court => court.Venue).AsQueryable();
        if (VenueAccess.IsAdmin(User)) return query;
        if (VenueAccess.HasRole(User, "OWNER")) return query.Where(court => court.Venue!.OwnerId == userId);
        if (!VenueAccess.HasRole(User, "STAFF")) return query.Where(court => false);
        var venues = contractScope.StaffAssignments(DateTime.UtcNow).Where(scope => scope.StaffId == userId).Select(scope => scope.VenueId);
        return query.Where(court => venues.Contains(court.VenueId));
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int? venueId = null, [FromQuery] int? sportId = null,
        [FromQuery] string? keyword = null, [FromQuery] string? status = null)
    {
        if (!VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER") && !VenueAccess.HasRole(User, "STAFF")) return Forbid();
        var query = ScopedCourts();
        if (venueId.HasValue) query = query.Where(court => court.VenueId == venueId);
        if (sportId.HasValue) query = query.Where(court => court.SportId == sportId);
        if (!string.IsNullOrWhiteSpace(keyword)) query = query.Where(court => court.Name.Contains(keyword));
        var courts = await query.OrderBy(court => court.Name).ToListAsync();
        var courtIds = courts.Select(court => court.Id).ToList();
        var sessions = await context.CourtUseSessions.Where(session => courtIds.Contains(session.CourtId) && session.ActiveCourtId != null).ToListAsync();
        var result = new List<object>();
        foreach (var court in courts)
        {
            var session = sessions.FirstOrDefault(item => item.CourtId == court.Id);
            var occupancy = await usage.ReadAsync(court.Id, CourtUsageReader.LocalNow, CourtUsageReader.LocalNow.AddSeconds(1));
            var effectiveStatus = session != null ? "IN_USE" : court.Status != "AVAILABLE" ? court.Status
                : court.Venue!.Status != "ACTIVE" ? "INACTIVE" : !occupancy.IsKnown ? "UNKNOWN"
                : occupancy.Reservations.Any(reservation => reservation.Start <= CourtUsageReader.LocalNow && reservation.End > CourtUsageReader.LocalNow) ? "RESERVED" : "AVAILABLE";
            if (!string.IsNullOrWhiteSpace(status) && effectiveStatus != status) continue;
            result.Add(new { court.Id, court.Name, court.VenueId, VenueName = court.Venue!.Name, court.SportId,
                ConfiguredStatus = court.Status, Status = effectiveStatus, SessionId = session?.Id,
                StartedAt = session?.StartedAt, ScheduledEndAt = session?.ScheduledEndAt, IsOverdue = session != null && session.ScheduledEndAt <= DateTime.UtcNow });
        }
        return Ok(result);
    }

    [Authorize(Policy = Permissions.OperateCourts)]
    [RequireOwnerEntitlement]
    [HttpPost("{id:int}/reservation-decision")]
    public async Task<IActionResult> DecideReservation(int id, CourtReservationDecision dto, [FromServices] CourtBookingStore store)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var court = await ScopedCourts().SingleOrDefaultAsync(court => court.Id == id);
        if (court == null) return NotFound();
        var booking = await store.FindAsync(dto.BookingCode.Trim());
        if (booking == null || booking.CourtId != id) return NotFound();
        if (booking.Receipt.Status != "PENDING") return Conflict(new { message = "Chi xu ly booking PENDING." });
        if (dto.Status == "CONFIRMED")
        {
            if (court.Status != "AVAILABLE" || court.Venue!.Status != "ACTIVE") return Conflict(new { message = "San khong san sang." });
            var slotIds = booking.Slots.ToList();
            var slots = await context.TimeSlots.Where(slot => slotIds.Contains(slot.Id)).ToListAsync();
            if (slots.Count != slotIds.Count || slots.Any(slot => slot.Status != "ACTIVE")
                || slots.All(slot => booking.Date + slot.EndTime <= CourtUsageReader.LocalNow))
                return Conflict(new { message = "Booking da het gio hoac khung gio khong hop le." });
        }
        try { if (!await store.TransitionAsync(booking.Receipt.Id, dto.Status)) return Conflict(); }
        catch (BookingRequestException exception) { return StatusCode(exception.StatusCode, new { message = exception.Message }); }
        if (transaction != null) await transaction.CommitAsync();
        return NoContent();
    }

    [Authorize(Policy = Permissions.OperateCourts)]
    [RequireOwnerEntitlement]
    [HttpPost("{id:int}/complete-booking")]
    public async Task<IActionResult> CompleteBooking(int id, CourtCheckIn dto)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        if (!await ScopedCourts().AnyAsync(court => court.Id == id)) return NotFound();
        var bookingId = await context.Bookings.Where(booking => booking.BookingCode == dto.BookingCode.Trim())
            .Select(booking => (int?)booking.Id).SingleOrDefaultAsync();
        if (!bookingId.HasValue) return NotFound();
        try
        {
            await new BookingLifecycleService(context).CompleteAsync(id, bookingId.Value, true);
            if (transaction != null) await transaction.CommitAsync();
            return Ok(new { bookingId = bookingId.Value, status = "COMPLETED" });
        }
        catch (BookingRequestException exception) { return StatusCode(exception.StatusCode, new { message = exception.Message }); }
    }

    [Authorize(Policy = Permissions.OperateCourts)]
    [RequireOwnerEntitlement]
    [HttpPut("{id:int}/status")]
    public async Task<IActionResult> ChangeStatus(int id, CourtStatusUpdate dto)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var court = await ScopedCourts().SingleOrDefaultAsync(court => court.Id == id);
        if (court == null) return NotFound();
        if (court.Status == "INACTIVE" || court.Venue!.Status != "ACTIVE") return Conflict(new { message = "Co so/san da ngung hoat dong." });
        if (await context.CourtUseSessions.AnyAsync(session => session.ActiveCourtId == id)) return Conflict(new { message = "Phai ket thuc su dung truoc khi doi trang thai." });
        if (dto.Status != "AVAILABLE" && dto.Status != court.Status)
        {
            var occupancy = await usage.ReadAsync(id, CourtUsageReader.LocalNow);
            if (!occupancy.IsKnown) return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
            if (occupancy.Reservations.Count != 0) return Conflict(new { message = "San co Booking/Match, khong the ngung khai thac." });
        }
        court.Status = dto.Status;
        court.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return NoContent();
    }

    [Authorize(Policy = Permissions.OperateCourts)]
    [RequireOwnerEntitlement]
    [HttpPost("{id:int}/check-in")]
    public async Task<IActionResult> CheckIn(int id, CourtCheckIn dto)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var court = await ScopedCourts().SingleOrDefaultAsync(court => court.Id == id);
        if (court == null) return NotFound();
        if (court.Status != "AVAILABLE" || court.Venue!.Status != "ACTIVE") return Conflict(new { message = "San khong san sang." });
        if (await context.CourtUseSessions.AnyAsync(session => session.ActiveCourtId == id)) return Conflict(new { message = "San dang su dung." });
        var result = await usage.FindCurrentBookingAsync(id, dto.BookingCode.Trim());
        if (!result.IsKnown) return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
        if (result.Booking == null) return Conflict(new { message = "Can booking CONFIRMED dung san va dang trong khung gio su dung." });
        if (await context.CourtUseSessions.AnyAsync(session => session.BookingDetailId == result.Booking.DetailId))
            return Conflict(new { message = "Khung gio booking nay da check-in." });
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue) return Forbid();
        var session = new CourtUseSession { CourtId = id, ActiveCourtId = id, BookingDetailId = result.Booking.DetailId,
            StartedByUserId = userId.Value, StartedAt = DateTime.UtcNow, ScheduledEndAt = result.Booking.End.AddHours(-7) };
        context.CourtUseSessions.Add(session);
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return Ok(new { session.Id, session.CourtId, session.StartedAt, session.ScheduledEndAt });
    }

    [Authorize(Policy = Permissions.OperateCourts)]
    [RequireOwnerEntitlement]
    [HttpPost("{id:int}/sessions/{sessionId:int}/finish")]
    public async Task<IActionResult> Finish(int id, int sessionId)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        if (!await ScopedCourts().AnyAsync(court => court.Id == id)) return NotFound();
        var session = await context.CourtUseSessions.SingleOrDefaultAsync(item => item.Id == sessionId && item.ActiveCourtId == id);
        if (session == null) return Conflict(new { message = "Phien su dung da ket thuc hoac khong ton tai." });
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue) return Forbid();
        session.EndedAt = DateTime.UtcNow;
        session.EndedByUserId = userId;
        session.ActiveCourtId = null;
        await context.SaveChangesAsync();
        var bookingId = await context.BookingDetails.Where(detail => detail.Id == session.BookingDetailId)
            .Select(detail => (int?)detail.BookingId).SingleOrDefaultAsync();
        if (bookingId.HasValue) await new BookingLifecycleService(context).CompleteAsync(id, bookingId.Value, false);
        if (transaction != null) await transaction.CommitAsync();
        return NoContent();
    }
}
