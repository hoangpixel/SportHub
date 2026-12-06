using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs.Booking;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed class AdminCreateBookingRequest : CreateBookingRequest
{
    public int CustomerId { get; set; }
}

[ApiController]
[Authorize]
[Route("api/admin/bookings")]
public sealed class AdminBookingsController(AppDbContext context, PendingBookingPolicy policy) : ControllerBase
{
    private sealed record Operation(string Type, int CourtId, int? SessionId, int? VenueId = null, DateOnly? Day = null);

    private bool CanCreateForCustomer => (VenueAccess.IsAdmin(User) || VenueAccess.HasRole(User, "OWNER")) && VenueAccess.UserId(User).HasValue
        && User.HasClaim("permission", Permissions.ManageBookings) && User.HasClaim("permission", Permissions.CreateBooking);

    private Task<bool> CourtIsInScopeAsync(int courtId)
    {
        var venues = VenueAccess.OperationalVenues(context, User);
        return context.Courts.AnyAsync(court => court.Id == courtId && venues.Any(venue => venue.Id == court.VenueId));
    }

    [HttpGet("create-options")]
    public async Task<IActionResult> CreateOptions(string? search = null)
    {
        if (!CanCreateForCustomer) return Forbid();
        var keyword = search?.Trim() ?? "";
        if (keyword.Length > 100) return BadRequest(new { message = "Từ khóa tối đa 100 ký tự." });
        var customers = await context.Users.AsNoTracking().Where(user => user.Status == UserStatus.Active
            && (keyword == "" || user.Username.Contains(keyword) || user.Email.Contains(keyword)
                || user.Profile != null && (user.Profile.FullName != null && user.Profile.FullName.Contains(keyword)
                    || user.Profile.Phone != null && user.Profile.Phone.Contains(keyword))))
            .OrderBy(user => user.Username).Take(20)
            .Select(user => new { user.Id, Name = user.Profile != null && user.Profile.FullName != null
                ? user.Profile.FullName : user.Username, user.Email }).ToListAsync();
        var venues = await VenueAccess.OperationalVenues(context, User).AsNoTracking()
            .Where(venue => venue.Status == "ACTIVE").OrderBy(venue => venue.Name)
            .Select(venue => new { venue.Id, venue.Name, Courts = venue.Courts.Where(court => court.Status == "AVAILABLE")
                .OrderBy(court => court.Name).Select(court => new { court.Id, court.Name }).ToList() }).ToListAsync();
        return Ok(new { customers, venues });
    }

    [HttpPost("quote")]
    public async Task<IActionResult> Quote(AdminCreateBookingRequest request, [FromServices] PrivateBookingWriter writer)
    {
        if (!CanCreateForCustomer) return Forbid();
        if (!await CourtIsInScopeAsync(request.CourtId))
            return NotFound(new { message = "Không tìm thấy sân trong phạm vi quản lý." });
        try { return Ok(await writer.QuoteAsync(request.CustomerId, request)); }
        catch (BookingRequestException exception) { return StatusCode(exception.StatusCode, new { message = exception.Message }); }
    }

    [HttpPost]
    public async Task<IActionResult> Create(AdminCreateBookingRequest request, [FromServices] PrivateBookingWriter writer)
    {
        if (!CanCreateForCustomer) return Forbid();
        if (!request.ExpectedTotal.HasValue) return BadRequest(new { message = "Cần xác nhận báo giá trước khi tạo phiếu." });
        if (!await CourtIsInScopeAsync(request.CourtId))
            return NotFound(new { message = "Không tìm thấy sân trong phạm vi quản lý." });
        try
        {
            var result = await writer.CreateAsync(request.CustomerId, request, VenueAccess.UserId(User)!.Value);
            return StatusCode(result.Replayed ? 200 : 201, result.Receipt);
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new { message = exception.Message, currentTotal = exception.CurrentTotal });
        }
    }

    [HttpGet]
    public async Task<IActionResult> List(DateOnly? from, DateOnly? to, int? venueId, CancellationToken cancellationToken)
    {
        var isAdmin = VenueAccess.IsAdmin(User);
        if (!VenueAccess.UserId(User).HasValue
            || (!isAdmin && !VenueAccess.HasRole(User, "OWNER") && !VenueAccess.HasRole(User, "STAFF"))
            || !(User.HasClaim("permission", Permissions.ManageBookings) || User.HasClaim("permission", Permissions.ViewOwnerBookings)))
            return Forbid();

        var now = policy.UtcNow.AddHours(7);
        var firstDay = from ?? DateOnly.FromDateTime(now);
        var lastDay = to ?? firstDay;
        if (!from.HasValue && to.HasValue) firstDay = lastDay;
        if (firstDay.Year < 1000 || lastDay.Year >= 9999 || lastDay < firstDay || lastDay.DayNumber - firstDay.DayNumber >= 31)
            return BadRequest(new { message = "Khoang ngay choi phai hop le va khong qua 31 ngay." });
        var start = firstDay.ToDateTime(TimeOnly.MinValue);
        var end = lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue);

        await using var snapshot = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken) : null;
        var venueScope = VenueAccess.OperationalVenues(context, User);
        var venues = await venueScope.OrderBy(venue => venue.Name)
            .Select(venue => new { venue.Id, venue.Name }).ToListAsync(cancellationToken);
        if (venueId.HasValue && venues.All(venue => venue.Id != venueId))
            return NotFound(new { code = "VENUE_OUT_OF_SCOPE", message = "Cơ sở đã chọn không còn trong phạm vi truy cập.",
                allVenues = isAdmin, venues });
        var courts = context.Courts.AsNoTracking().Where(court => venueScope.Any(venue => venue.Id == court.VenueId));
        var courtIds = courts.Select(court => court.Id);
        var bookings = context.Bookings.AsNoTracking().Where(booking => booking.BookingDate >= start && booking.BookingDate < end
            && (isAdmin || (booking.BookingDetails.Any() && booking.BookingDetails.All(detail => courtIds.Contains(detail.CourtId)))));
        if (venueId.HasValue)
            bookings = bookings.Where(booking => booking.BookingDetails.Any(detail =>
                courts.Any(court => court.Id == detail.CourtId && court.VenueId == venueId)));

        var records = await bookings.OrderByDescending(booking => booking.BookingDate).ThenByDescending(booking => booking.Id)
            .Include(booking => booking.User).ThenInclude(user => user.Profile).Include(booking => booking.Payments)
            .Include(booking => booking.CreatedByUser).ThenInclude(user => user!.Profile)
            .AsSingleQuery().ToListAsync(cancellationToken);
        var detailQuery = context.BookingDetails.AsNoTracking().Where(detail => bookings.Any(booking => booking.Id == detail.BookingId));
        var slots = (await (from detail in detailQuery
                           join court in courts on detail.CourtId equals court.Id into courtMatches
                           from court in courtMatches.DefaultIfEmpty()
                           join time in context.TimeSlots.AsNoTracking() on detail.TimeSlotId equals time.Id into timeMatches
                           from time in timeMatches.DefaultIfEmpty()
                           select new
                           {
                               detail.Id, detail.BookingId, detail.CourtId, detail.Date, detail.Price,
                               CourtName = court == null ? null : court.Name,
                               SportName = court == null ? null : court.Sport!.Name,
                               VenueId = court == null ? (int?)null : court.VenueId,
                               VenueName = court == null ? null : court.Venue!.Name,
                               Available = court != null && court.Status == "AVAILABLE" && court.Venue!.Status == "ACTIVE",
                               StartTime = time == null ? (TimeSpan?)null : time.StartTime,
                               EndTime = time == null ? (TimeSpan?)null : time.EndTime
                           }).ToListAsync(cancellationToken))
            .ToLookup(slot => slot.BookingId);
        var sessions = await context.CourtUseSessions.AsNoTracking()
            .Where(session => detailQuery.Any(detail => detail.Id == session.BookingDetailId)
                || (session.ActiveCourtId.HasValue && courtIds.Contains(session.ActiveCourtId.Value)))
            .ToListAsync(cancellationToken);
        var byDetail = sessions.ToDictionary(session => session.BookingDetailId);
        var attendance = await context.BookingAttendances.AsNoTracking()
            .Where(row => detailQuery.Any(detail => detail.Id == row.BookingDetailId))
            .ToDictionaryAsync(row => row.BookingDetailId, cancellationToken);
        if (snapshot != null) await snapshot.CommitAsync(cancellationToken);

        var canOperate = User.HasClaim("permission", Permissions.OperateCourts);
        var items = records.Select(booking =>
        {
            var payment = booking.Payments.OrderByDescending(item => item.Status == PaymentStatus.Success)
                .ThenByDescending(item => item.Id).FirstOrDefault();
            var paid = payment?.Status == PaymentStatus.Success;
            var status = policy.Status(booking, paid);
            if (status == "CONFIRMED" && !paid) status = "UNVERIFIED";
            var details = slots[booking.Id].Select(slot =>
            {
                var time = slot.StartTime.HasValue && slot.EndTime.HasValue
                    ? BookingTimeRange.From(slot.Date.Date, slot.StartTime.Value, slot.EndTime.Value) : null;
                byDetail.TryGetValue(slot.Id, out var session);
                if (session?.CourtId != slot.CourtId) session = null;
                return new
                {
                    slot.Id, slot.CourtId, slot.CourtName, slot.VenueName, slot.VenueId, slot.SportName, slot.Price, slot.Available,
                    Date = DateOnly.FromDateTime(slot.Date), StartsAt = time?.Start, EndsAt = time?.End,
                    SessionId = session?.Id, Playing = session?.ActiveCourtId == slot.CourtId && !session.EndedAt.HasValue,
                    CheckedOut = session is { ActiveCourtId: null, EndedAt: not null } && session.EndedAt >= session.StartedAt,
                    LegacyArrival = session?.StartedAt,
                    LegacyDeparture = session?.EndedAt
                };
            }).OrderBy(slot => slot.StartsAt).ToArray();
            var first = details.FirstOrDefault();
            var known = first != null && details.All(slot => slot.StartsAt.HasValue && slot.CourtName != null);
            var confirmed = booking.Status == BookingStatus.Confirmed;
            var groups = details.Where(slot => slot.StartsAt.HasValue && slot.EndsAt.HasValue && slot.VenueId.HasValue)
                .GroupBy(slot => (slot.CourtId, slot.Date))
                .SelectMany(group => BookingAttendanceService.Partition(group,
                    slot => new(slot.StartsAt!.Value, slot.EndsAt!.Value), slot => slot.Id))
                .Select(group =>
                {
                    var anchor = group[0];
                    attendance.TryGetValue(anchor.Id, out var row);
                    var legacy = group.Where(slot => slot.LegacyArrival.HasValue).ToArray();
                    var arrived = row?.CheckedInAt ?? legacy.Min(slot => slot.LegacyArrival)?.AddHours(7);
                    var left = row?.CheckedOutAt ?? (legacy.All(slot => slot.CheckedOut) ? legacy.Max(slot => slot.LegacyDeparture)?.AddHours(7) : null);
                    var state = BookingAttendanceService.State(confirmed, anchor.StartsAt!.Value, group[^1].EndsAt!.Value,
                        now, arrived, left, row?.NoShowAt);
                    return new {
                        Anchor = anchor, state.Action, state.Status,
                        CheckedOut = row?.CheckedOutAt != null || group.All(slot => slot.CheckedOut)
                    };
                }).OrderBy(group => group.Anchor.StartsAt).ToList();
            var active = groups.FirstOrDefault(group => group.Status == "IN_USE");
            var upcoming = confirmed && known && active == null && first!.StartsAt > now;
            var allCheckedOut = known && groups.Count > 0 && groups.All(group => group.CheckedOut);
            var ready = groups.FirstOrDefault(group => group.Action == "CHECK_IN");
            var singleCourt = first != null && details.All(slot => slot.CourtId == first.CourtId);
            var selected = active ?? ready;
            var action = canOperate && selected?.Action != null
                ? new Operation(selected.Action, selected.Anchor.CourtId, selected.Anchor.Id, selected.Anchor.VenueId, selected.Anchor.Date)
                : canOperate && confirmed && singleCourt && allCheckedOut && details.All(slot => slot.EndsAt <= now)
                    && !string.IsNullOrWhiteSpace(booking.BookingCode)
                    ? new Operation("COMPLETE", first!.CourtId, null) : null;

            return new
            {
                booking.Id, booking.BookingCode, booking.BookingType, Date = DateOnly.FromDateTime(booking.BookingDate), Status = status,
                Customer = new { Id = booking.UserId, Name = string.IsNullOrWhiteSpace(booking.User.Profile?.FullName) ? booking.User.Username : booking.User.Profile.FullName.Trim(),
                    booking.User.Email, Phone = booking.ContactPhone ?? booking.User.Profile?.Phone },
                CreatedBy = booking.CreatedByUser == null ? null : new { Id = booking.CreatedByUser.Id,
                    Name = booking.CreatedByUser.Profile?.FullName ?? booking.CreatedByUser.Username },
                Subtotal = booking.Subtotal == 0 ? booking.TotalAmount + booking.Discount : booking.Subtotal,
                booking.Discount, booking.TotalAmount, booking.VoucherCode,
                Payment = payment == null ? null : new { Status = payment.Status.ToString().ToUpperInvariant(), payment.Amount, payment.IsMock },
                Usage = active != null ? "PLAYING" : allCheckedOut ? "CHECKED_OUT" : upcoming ? "UPCOMING"
                    : ready != null ? "AWAITING_CHECK_IN" : confirmed && known && details.All(slot => slot.EndsAt <= now)
                        ? "ELAPSED" : "NONE",
                Slots = details.Select(slot => new { slot.Id, slot.CourtName, slot.VenueName, slot.VenueId, slot.SportName, slot.Date, slot.StartsAt, slot.EndsAt, slot.Price }),
                Action = action
            };
        }).ToList();

        return Ok(new { From = firstDay, To = lastDay, AllVenues = isAdmin, Venues = venues, Items = items,
            CanCreateForCustomer });
    }
}
