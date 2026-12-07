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
[Authorize]
[Route("api/operations/courts")]
public class CourtOperationsController(
    AppDbContext context,
    CourtUsageReader usage,
    IContractVenueScope contractScope,
    TimeProvider? clock = null) : ControllerBase
{
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    private IQueryable<Court> ScopedCourts()
    {
        var userId = VenueAccess.UserId(User);
        var query = context.Courts.Include(court => court.Venue).AsQueryable();
        if (VenueAccess.IsAdmin(User))
        {
            return query;
        }
        if (VenueAccess.HasRole(User, "OWNER"))
        {
            return query.Where(court => court.Venue!.OwnerId == userId);
        }
        if (!VenueAccess.HasRole(User, "STAFF"))
        {
            return query.Where(court => false);
        }
        var venues = contractScope.StaffAssignments(Now)
            .Where(scope => scope.StaffId == userId)
            .Select(scope => scope.VenueId);
        return query.Where(court => venues.Contains(court.VenueId));
    }

    [HttpGet]
    [Authorize(Policy = Permissions.ViewCourts)]
    public async Task<IActionResult> List([FromQuery] int? venueId = null, [FromQuery] int? sportId = null,
        [FromQuery] string? keyword = null, [FromQuery] string? status = null)
    {
        if (!VenueAccess.UserId(User).HasValue ||
            (!VenueAccess.IsAdmin(User) && !VenueAccess.HasRole(User, "OWNER") && !VenueAccess.HasRole(User, "STAFF")))
        {
            return Forbid();
        }
        var query = ScopedCourts();
        if (venueId.HasValue)
        {
            query = query.Where(court => court.VenueId == venueId);
        }
        if (sportId.HasValue)
        {
            query = query.Where(court => court.SportId == sportId);
        }
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var search = keyword.Trim();
            query = query.Where(court => court.Name.Contains(search));
        }
        var courts = await query.OrderBy(court => court.Name).ToListAsync();
        var courtIds = courts.Select(court => court.Id).ToList();
        var sessions = await context.CourtUseSessions
            .Where(session => courtIds.Contains(session.CourtId)
                && session.ActiveCourtId != null)
            .ToListAsync();
        var activeAttendance = await (from row in context.BookingAttendances
                                      join detail in context.BookingDetails on row.BookingDetailId equals detail.Id
                                      where courtIds.Contains(detail.CourtId)
                                          && row.CheckedInAt != null
                                          && row.CheckedOutAt == null
                                      select detail.CourtId)
            .Distinct()
            .ToListAsync();
        var result = new List<object>();
        var now = Now;
        var local = now.AddHours(7);
        foreach (var court in courts)
        {
            var session = sessions.FirstOrDefault(item => item.CourtId == court.Id);
            var effectiveStatus = court.Venue!.Status != "ACTIVE" ? "INACTIVE" : court.Status;
            if (effectiveStatus == "AVAILABLE")
            {
                if (session != null || activeAttendance.Contains(court.Id))
                {
                    effectiveStatus = "IN_USE";
                }
                else
                {
                    var occupancy = await usage.ReadAsync(court.Id, local, local.AddSeconds(1));
                    effectiveStatus = !occupancy.IsKnown ? "UNKNOWN"
                        : occupancy.Reservations.Any(reservation => reservation.Start <= local
                            && reservation.End > local) ? "RESERVED" : "AVAILABLE";
                }
            }
            if (!string.IsNullOrWhiteSpace(status)
                && !string.Equals(
                effectiveStatus,
                status.Trim(),
                StringComparison.OrdinalIgnoreCase)
                && !(status.Trim().Equals("AVAILABLE", StringComparison.OrdinalIgnoreCase)
                    && court.Status == "AVAILABLE" && court.Venue.Status == "ACTIVE"))
            {
                continue;
            }
            result.Add(new
            {
                court.Id,
                court.Name,
                court.VenueId,
                VenueName = court.Venue!.Name,
                court.SportId,
                ConfiguredStatus = court.Status,
                Status = effectiveStatus,
                SessionId = session?.Id,
                StartedAt = session?.StartedAt,
                ScheduledEndAt = session?.ScheduledEndAt,
                IsOverdue = session != null && session.ScheduledEndAt <= now
            });
        }
        return Ok(result);
    }

    [Authorize(Policy = Permissions.OperateCourts)]
    [Authorize(Policy = Permissions.ViewCourts)]
    [RequireOwnerEntitlement]
    [HttpPost("{id:int}/reservation-decision")]
    public async Task<IActionResult> DecideReservation(
        int id,
        CourtReservationDecision dto,
        [FromServices] CourtBookingStore store)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var court = await ScopedCourts().SingleOrDefaultAsync(court => court.Id == id);
        if (court == null)
        {
            return NotFound();
        }
        var booking = await store.FindAsync(dto.BookingCode.Trim());
        if (booking == null || booking.CourtId != id)
        {
            return NotFound();
        }
        if (booking.Receipt.Status != "PENDING")
        {
            return Conflict(new { message = "Chi xu ly booking PENDING." });
        }
        if (dto.Status == "CONFIRMED")
        {
            if (court.Status != "AVAILABLE" || court.Venue!.Status != "ACTIVE")
            {
                return Conflict(new { message = "San khong san sang." });
            }
            var slotIds = booking.Slots.ToList();
            var slots = await context.TimeSlots.Where(slot => slotIds.Contains(slot.Id)).ToListAsync();
            if (slots.Count != slotIds.Count || slots.Any(slot => slot.Status != "ACTIVE")
                || slots.All(slot => booking.Date + slot.EndTime <= CourtUsageReader.LocalNow))
            {
                return Conflict(new { message = "Booking da het gio hoac khung gio khong hop le." });
            }
        }
        try
        {
            if (!await store.TransitionAsync(booking.Receipt.Id, dto.Status))
            {
                return Conflict();
            }
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message
            });
        }
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }
        return NoContent();
    }

    [Authorize(Policy = Permissions.OperateCourts)]
    [Authorize(Policy = Permissions.ViewCourts)]
    [RequireOwnerEntitlement]
    [HttpPost("{id:int}/complete-booking")]
    public async Task<IActionResult> CompleteBooking(int id, CourtCheckIn dto)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        if (!await ScopedCourts().AnyAsync(court => court.Id == id))
        {
            return NotFound();
        }
        var bookingId = await context.Bookings
            .Where(booking => booking.BookingCode == dto.BookingCode.Trim())
            .Select(booking => (int?)booking.Id)
            .SingleOrDefaultAsync();
        if (!bookingId.HasValue)
        {
            return NotFound();
        }
        try
        {
            await new BookingLifecycleService(context).CompleteAsync(id, bookingId.Value, true);
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
            return Ok(new
            {
                bookingId = bookingId.Value,
                status = "COMPLETED"
            });
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message
            });
        }
    }

    [Authorize(Policy = Permissions.OperateCourts)]
    [HttpPut("{id:int}/status")]
    public async Task<IActionResult> ChangeStatus(int id, CourtStatusUpdate dto)
    {
        if (dto.Status is not ("AVAILABLE" or "UNAVAILABLE" or "MAINTENANCE"))
        {
            return BadRequest();
        }
        await using var transaction = await CourtWriteLock.BeginAsync(
            context,
            id,
            isolation: System.Data.IsolationLevel.ReadCommitted);
        var court = await ScopedCourts().SingleOrDefaultAsync(court => court.Id == id);
        if (court == null)
        {
            return NotFound();
        }
        if (court.Venue == null
            || !await VenueAccess.MayOperateVenue(
            User,
            contractScope,
            court.VenueId,
            court.Venue.OwnerId,
            Now))
        {
            return StatusCode(403, new { message = "Bạn không có quyền đổi trạng thái sân tại cơ sở này." });
        }
        if (court.Status == "INACTIVE" || court.Venue!.Status != "ACTIVE")
        {
            return Conflict(new { message = "Co so/san da ngung hoat dong." });
        }
        if (await context.CourtUseSessions.AnyAsync(session => session.ActiveCourtId == id))
        {
            return Conflict(new { message = "Phai ket thuc su dung truoc khi doi trang thai." });
        }
        if (dto.Status != "AVAILABLE" && dto.Status != court.Status)
        {
            var occupancy = await usage.ReadAsync(id, Now.AddHours(7));
            if (!occupancy.IsKnown)
            {
                return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
            }
            if (occupancy.Reservations.Count != 0)
            {
                return Conflict(new { message = "San co Booking/Match, khong the ngung khai thac." });
            }
        }
        court.Status = dto.Status;
        court.UpdatedAt = Now;
        await context.SaveChangesAsync();
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }
        return NoContent();
    }

    [Authorize(Policy = Permissions.OperateCourts)]
    [Authorize(Policy = Permissions.ViewCourts)]
    [RequireOwnerEntitlement]
    [HttpPost("{id:int}/check-in")]
    public async Task<IActionResult> CheckIn(int id, CourtCheckIn dto)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        var court = await ScopedCourts().SingleOrDefaultAsync(court => court.Id == id);
        if (court == null)
        {
            return NotFound();
        }
        if (court.Status != "AVAILABLE" || court.Venue!.Status != "ACTIVE")
        {
            return Conflict(new { message = "San khong san sang." });
        }
        if (await context.CourtUseSessions.AnyAsync(session => session.ActiveCourtId == id))
        {
            return Conflict(new { message = "San dang su dung." });
        }
        if (await (from row in context.BookingAttendances
                   join detail in context.BookingDetails on row.BookingDetailId equals detail.Id
                   where detail.CourtId == id && (row.CheckedInAt != null && row.CheckedOutAt == null
                       || detail.Booking.BookingCode == dto.BookingCode.Trim())
                   select row.BookingDetailId).AnyAsync())
        {
            return Conflict(new
            {
                message = "Lượt đặt đã có điểm danh. Hãy mở màn hình Check-in của cơ sở."
            });
        }
        var result = await usage.FindCurrentBookingAsync(id, dto.BookingCode.Trim());
        if (!result.IsKnown)
        {
            return StatusCode(503, new { message = CourtUsageReader.UnavailableMessage });
        }
        if (result.Booking == null)
        {
            return Conflict(new { message = "Can booking CONFIRMED dung san va dang trong khung gio su dung." });
        }
        if (await context.CourtUseSessions.AnyAsync(session => session.BookingDetailId == result.Booking.DetailId))
        {
            return Conflict(new { message = "Khung gio booking nay da check-in." });
        }
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            return Forbid();
        }
        var session = new CourtUseSession
        {
            CourtId = id,
            ActiveCourtId = id,
            BookingDetailId = result.Booking.DetailId,
            StartedByUserId = userId.Value,
            StartedAt = DateTime.UtcNow,
            ScheduledEndAt = result.Booking.End.AddHours(-7)
        };
        context.CourtUseSessions.Add(session);
        await context.SaveChangesAsync();
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }
        return Ok(new
        {
            session.Id,
            session.CourtId,
            session.StartedAt,
            session.ScheduledEndAt
        });
    }

    [Authorize(Policy = Permissions.OperateCourts)]
    [Authorize(Policy = Permissions.ViewCourts)]
    [RequireOwnerEntitlement]
    [HttpPost("{id:int}/sessions/{sessionId:int}/finish")]
    public async Task<IActionResult> Finish(int id, int sessionId)
    {
        await using var transaction = await CourtWriteLock.BeginAsync(context, id);
        if (!await ScopedCourts().AnyAsync(court => court.Id == id))
        {
            return NotFound();
        }
        var session = await context.CourtUseSessions.SingleOrDefaultAsync(item => item.Id == sessionId
            && item.ActiveCourtId == id);
        if (session == null)
        {
            return Conflict(new { message = "Phien su dung da ket thuc hoac khong ton tai." });
        }
        var userId = VenueAccess.UserId(User);
        if (!userId.HasValue)
        {
            return Forbid();
        }
        session.EndedAt = DateTime.UtcNow;
        session.EndedByUserId = userId;
        session.ActiveCourtId = null;
        await context.SaveChangesAsync();
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }
        return NoContent();
    }
}
