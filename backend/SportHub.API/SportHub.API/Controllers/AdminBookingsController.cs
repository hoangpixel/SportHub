using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs.Booking;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed class AdminCreateBookingRequest : CreateBookingRequest
{
    public string CustomerType { get; set; } = "USER";
    public int? CustomerId { get; set; }
    public string? GuestName { get; set; }
    public string? GuestPhone { get; set; }
}

public sealed class AdminBookingsQuery
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public bool NewestFirst { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public DateOnly? DateFrom { get; set; }
    public DateOnly? DateTo { get; set; }
    public int? VenueId { get; set; }
    public int? CourtId { get; set; }
    public string? Code { get; set; }
    public string? Customer { get; set; }
    public string? Status { get; set; }
    public string? Type { get; set; }
}

[ApiController]
[Authorize]
[Route("api/admin/bookings")]
public sealed class AdminBookingsController(
    AppDbContext context,
    PendingBookingPolicy policy) : ControllerBase
{
    private sealed record Operation(
        string Type,
        int CourtId,
        int? SessionId,
        int? VenueId = null,
        DateOnly? Day = null);

    private bool IsOperationalRole =>
        VenueAccess.IsAdmin(User)
        || VenueAccess.HasRole(User, "OWNER")
        || VenueAccess.HasRole(User, "STAFF");
    private bool CanCreateForCustomer => IsOperationalRole && VenueAccess.UserId(User).HasValue
        && User.HasClaim("permission", Permissions.ManageBookings)
        && User.HasClaim("permission", Permissions.CreateBooking);
    private bool CanManageBookings => IsOperationalRole && VenueAccess.UserId(User).HasValue
        && User.HasClaim("permission", Permissions.ManageBookings);
    private bool CanRefund => IsOperationalRole && VenueAccess.UserId(User).HasValue
        && User.HasClaim("permission", Permissions.RefundPayment);

    private Task<bool> CourtIsInScopeAsync(int courtId)
    {
        var venues = VenueAccess.OperationalVenues(context, User);
        return context.Courts.AnyAsync(court => court.Id == courtId && venues.Any(venue => venue.Id == court.VenueId));
    }

    [HttpGet("/api/admin/users/lookup")]
    public async Task<IActionResult> LookupUsers(
        [FromQuery] string? q = null,
        [FromQuery] int limit = 20,
        CancellationToken cancellationToken = default)
    {
        if (!CanManageBookings)
        {
            return Forbid();
        }
        var keyword = q?.Trim() ?? string.Empty;
        if (keyword.Length > 100)
        {
            return BadRequest(new { message = "Từ khóa tối đa 100 ký tự." });
        }
        var take = Math.Clamp(limit, 1, 50);

        var query = context.Users.AsNoTracking().Where(user => user.Status == UserStatus.Active);
        if (keyword.Length > 0)
        {
            query = query.Where(user =>
                user.Username.Contains(keyword)
                || user.Email.Contains(keyword)
                || (user.Profile != null && (
                    (user.Profile.FullName != null && user.Profile.FullName.Contains(keyword))
                || (user.Profile.Phone != null && user.Profile.Phone.Contains(keyword)))));
        }

        var users = await query
            .OrderBy(user => user.Username)
            .Take(take)
            .Select(user => new
            {
                user.Id,
                user.Username,
                FullName = user.Profile != null ? user.Profile.FullName : null,
                user.Email,
                Phone = user.Profile != null ? user.Profile.Phone : null,
                AvatarUrl = user.Profile != null ? user.Profile.AvatarUrl : null
            })
            .ToListAsync(cancellationToken);

        return Ok(users);
    }

    [HttpGet("create-options")]
    public async Task<IActionResult> CreateOptions(string? search = null)
    {
        if (!CanCreateForCustomer)
        {
            return Forbid();
        }
        var keyword = search?.Trim() ?? "";
        if (keyword.Length > 100)
        {
            return BadRequest(new { message = "Từ khóa tối đa 100 ký tự." });
        }
        var customers = await context.Users
            .AsNoTracking()
            .Where(user => user.Status == UserStatus.Active
            && (keyword == "" || user.Username.Contains(keyword) || user.Email.Contains(keyword)
            || user.Profile != null && (user.Profile.FullName != null && user.Profile.FullName.Contains(keyword)
            || user.Profile.Phone != null && user.Profile.Phone.Contains(keyword))))
            .OrderBy(user => user.Username)
            .Take(20)
            .Select(user => new
            {
                user.Id,
                user.Username,
                Name = user.Profile != null && user.Profile.FullName != null ? user.Profile.FullName : user.Username,
                FullName = user.Profile != null ? user.Profile.FullName : null,
                user.Email,
                Phone = user.Profile != null ? user.Profile.Phone : null
            })
            .ToListAsync();
        var venues = await VenueAccess.OperationalVenues(context, User)
            .AsNoTracking()
            .Where(venue => venue.Status == "ACTIVE")
            .OrderBy(venue => venue.Name)
            .Select(venue => new
            {
                venue.Id,
                venue.Name,
                Courts = venue.Courts
                    .Where(court => court.Status == "AVAILABLE" && court.Sport!.Status == "ACTIVE")
                    .OrderBy(court => court.Name)
                    .Select(court => new
                    {
                        court.Id,
                        court.Name
                    })
                    .ToList()
            })
            .ToListAsync();
        return Ok(new
        {
            customers,
            venues
        });
    }

    [HttpPost("quote")]
    public async Task<IActionResult> Quote(
        AdminCreateBookingRequest request,
        [FromServices] PrivateBookingWriter writer)
    {
        if (!CanCreateForCustomer)
        {
            return Forbid();
        }
        if (!await CourtIsInScopeAsync(request.CourtId))
        {
            return NotFound(new { message = "Không tìm thấy sân trong phạm vi quản lý." });
        }
        var customerType = (request.CustomerType ?? "USER").Trim().ToUpperInvariant();
        try
        {
            if (customerType == "GUEST")
            {
                return Ok(await writer.QuoteForGuestAsync(request.GuestPhone, request));
            }
            if (customerType != "USER" || !request.CustomerId.HasValue || request.CustomerId.Value <= 0)
            {
                return BadRequest(new { message = "Vui lòng chọn khách hàng hợp lệ." });
            }
            return Ok(await writer.QuoteAsync(request.CustomerId.Value, request));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message,
                code = exception.Code
            });
        }
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        AdminCreateBookingRequest request,
        [FromServices] PrivateBookingWriter writer)
    {
        if (!CanCreateForCustomer)
        {
            return Forbid();
        }
        if (!request.ExpectedTotal.HasValue)
        {
            return BadRequest(new { message = "Cần xác nhận báo giá trước khi tạo phiếu." });
        }
        if (!await CourtIsInScopeAsync(request.CourtId))
        {
            return NotFound(new { message = "Không tìm thấy sân trong phạm vi quản lý." });
        }
        var customerType = (request.CustomerType ?? "USER").Trim().ToUpperInvariant();
        var actorId = VenueAccess.UserId(User)!.Value;
        try
        {
            PrivateBookingResult result;
            if (customerType == "GUEST")
            {
                if (request.CustomerId.HasValue && request.CustomerId.Value > 0)
                {
                    return BadRequest(new
                    {
                        message = "Không gửi đồng thời tài khoản và thông tin khách vãng lai."
                    });
                }
                result = await writer.CreateForGuestAsync(request.GuestName, request.GuestPhone, request, actorId);
            }
            else if (customerType == "USER")
            {
                if (!request.CustomerId.HasValue || request.CustomerId.Value <= 0)
                {
                    return BadRequest(new { message = "Vui lòng chọn tài khoản khách hàng." });
                }
                if (!string.IsNullOrWhiteSpace(request.GuestName) || !string.IsNullOrWhiteSpace(request.GuestPhone))
                {
                    return BadRequest(new
                    {
                        message = "Không gửi đồng thời tài khoản và thông tin khách vãng lai."
                    });
                }
                result = await writer.CreateAsync(request.CustomerId.Value, request, actorId);
            }
            else
            {
                return BadRequest(new { message = "Loại khách hàng không hợp lệ (USER hoặc GUEST)." });
            }

            return StatusCode(result.Replayed ? 200 : 201, result.Receipt);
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

    [HttpPost("{bookingId:int}/payment-qr")]
    public async Task<IActionResult> CreatePaymentQr(
        int bookingId,
        [FromServices] AdminBookingOperationsService operations,
        [FromServices] PayOSPaymentService payOS,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await operations.CreatePaymentQrAsync(bookingId, User, payOS, cancellationToken));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message,
                code = exception.Code
            });
        }
    }

    [HttpPost("{bookingId:int}/confirm-cash")]
    public async Task<IActionResult> ConfirmCash(
        int bookingId,
        [FromBody] ConfirmCashBookingRequest? request,
        [FromServices] AdminBookingOperationsService operations,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await operations.ConfirmCashAsync(
                bookingId,
                User,
                request ?? new ConfirmCashBookingRequest(
                null,
                null,
                null),
                cancellationToken));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message,
                code = exception.Code
            });
        }
    }

    [HttpPost("{bookingId:int}/cancel")]
    public async Task<IActionResult> Cancel(
        int bookingId,
        [FromBody] AdminCancelBookingRequest request,
        [FromServices] AdminBookingOperationsService operations,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await operations.CancelAsync(bookingId, User, request, cancellationToken));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message,
                code = exception.Code
            });
        }
    }

    [HttpPost("{bookingId:int}/refund/mark-paid")]
    public async Task<IActionResult> MarkRefunded(
        int bookingId,
        [FromBody] MarkRefundedRequest? request,
        [FromServices] AdminBookingOperationsService operations,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await operations.MarkRefundedAsync(
                bookingId,
                User,
                request ?? new MarkRefundedRequest(null),
                cancellationToken));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message,
                code = exception.Code
            });
        }
    }

    [HttpPut("/api/admin/open-play/{bookingId:int}/join-deadline")]
    public async Task<IActionResult> UpdateOpenPlayJoinDeadline(
        int bookingId,
        [FromBody] AdminUpdateJoinDeadlineRequest request,
        [FromServices] AdminBookingOperationsService operations,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await operations.UpdateOpenPlayJoinDeadlineAsync(bookingId, User, request, cancellationToken));
        }
        catch (BookingRequestException exception)
        {
            return StatusCode(exception.StatusCode, new
            {
                message = exception.Message,
                code = exception.Code
            });
        }
    }

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] AdminBookingsQuery query,
        CancellationToken cancellationToken)
    {
        var isAdmin = VenueAccess.IsAdmin(User);
        if (!VenueAccess.UserId(User).HasValue
            || !IsOperationalRole
            || !(User.HasClaim("permission", Permissions.ManageBookings)
                || User.HasClaim("permission", Permissions.ViewOwnerBookings)))
        {
            return Forbid();
        }
        if (query.Page < 1 || query.PageSize is < 1 or > 100 || (long)(query.Page - 1) * query.PageSize > int.MaxValue)
        {
            return BadRequest(new { message = "Thông số phân trang không hợp lệ (pageSize tối đa 100)." });
        }
        var utcNow = policy.UtcNow;
        var localNow = VenueClock.ToVenueLocal(utcNow);
        var defaultMonthStart = new DateOnly(localNow.Year, localNow.Month, 1);
        var defaultMonthEnd = defaultMonthStart.AddMonths(1).AddDays(-1);

        var rawFrom = query.DateFrom ?? query.From;
        var rawTo = query.DateTo ?? query.To;
        var firstDay = rawFrom ?? (rawTo ?? defaultMonthStart);
        var lastDay = rawTo ?? (rawFrom ?? defaultMonthEnd);
        if (firstDay.Year < 1000
            || lastDay.Year >= 9999
            || lastDay < firstDay
            || lastDay.DayNumber - firstDay.DayNumber > 366)
        {
            return BadRequest(new { message = "Khoảng ngày chơi phải hợp lệ và không quá 366 ngày." });
        }
        var start = firstDay.ToDateTime(TimeOnly.MinValue);
        var end = lastDay.AddDays(1).ToDateTime(TimeOnly.MinValue);

        var statusFilter = query.Status?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(statusFilter) && statusFilter is not (
            "ALL" or "PENDING" or "CONFIRMED" or "COMPLETED" or "CANCELLED" or "REJECTED" or "EXPIRED" or "UNVERIFIED"))
        {
            return BadRequest(new { message = "Trạng thái lọc không hợp lệ." });
        }
        var typeFilter = query.Type?.Trim().ToUpperInvariant();
        if (!string.IsNullOrEmpty(typeFilter) && typeFilter is not ("ALL" or "PRIVATE" or "OPEN_PLAY"))
        {
            return BadRequest(new { message = "Loại booking không hợp lệ (PRIVATE hoặc OPEN_PLAY)." });
        }
        await using var snapshot = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken) : null;

        var venueScope = VenueAccess.OperationalVenues(context, User);
        var venues = await venueScope.OrderBy(venue => venue.Name)
            .Select(venue => new
            {
                venue.Id,
                venue.Name
            }).ToListAsync(cancellationToken);

        if (query.VenueId.HasValue && venues.All(venue => venue.Id != query.VenueId))
        {
            return NotFound(new
            {
                code = "VENUE_OUT_OF_SCOPE",
                message = "Cơ sở đã chọn không còn trong phạm vi truy cập.",
                allVenues = isAdmin,
                venues
            });
        }
        var scopedCourts = context.Courts
            .AsNoTracking()
            .Where(court => venueScope.Any(venue => venue.Id == court.VenueId));
        var courtList = await scopedCourts
            .OrderBy(c => c.Venue!.Name).ThenBy(c => c.Name)
            .Select(c => new
            {
                c.Id,
                c.Name,
                c.VenueId,
                VenueName = c.Venue!.Name
            })
            .ToListAsync(cancellationToken);

        var courtIds = scopedCourts.Select(court => court.Id);
        var baseQuery = context.Bookings
            .AsNoTracking()
            .Where(booking =>
            booking.BookingDate >= start && booking.BookingDate < end
            && (isAdmin
                || (booking.BookingDetails.Any()
                && booking.BookingDetails.All(detail => courtIds.Contains(detail.CourtId)))));

        if (query.VenueId.HasValue)
        {
            baseQuery = baseQuery.Where(booking => booking.BookingDetails.Any(detail =>
                scopedCourts.Any(court => court.Id == detail.CourtId && court.VenueId == query.VenueId.Value)));
        }
        if (query.CourtId.HasValue)
        {
            baseQuery = baseQuery.Where(booking => booking.BookingDetails.Any(detail => detail.CourtId == query.CourtId.Value));
        }
        if (!string.IsNullOrWhiteSpace(query.Code))
        {
            var codeTerm = query.Code.Trim();
            baseQuery = baseQuery.Where(booking => booking.BookingCode != null
                && booking.BookingCode.Contains(codeTerm));
        }

        if (!string.IsNullOrWhiteSpace(query.Customer))
        {
            var cust = query.Customer.Trim();
            baseQuery = baseQuery.Where(booking =>
                (booking.GuestName != null && booking.GuestName.Contains(cust))
                || (booking.GuestPhone != null && booking.GuestPhone.Contains(cust))
                || (booking.ContactPhone != null && booking.ContactPhone.Contains(cust))
                || (booking.User != null && (
                    booking.User.Username.Contains(cust)
                || booking.User.Email.Contains(cust)
                || (booking.User.Profile != null && (
                        (booking.User.Profile.FullName != null && booking.User.Profile.FullName.Contains(cust))
                || (booking.User.Profile.Phone != null && booking.User.Profile.Phone.Contains(cust)))))));
        }

        if (!string.IsNullOrEmpty(typeFilter) && typeFilter != "ALL")
        {
            baseQuery = baseQuery.Where(booking => booking.BookingType == typeFilter);
        }
        // Compute status counts on filtered baseQuery (before status filter) using SQL expressions matching PendingBookingPolicy.
        var statusProjection = baseQuery.Select(booking => new
        {
            booking.Id,
            EffectiveStatus =
                !booking.Payments.Any(p => p.Status == PaymentStatus.Success)
                    &&
                (booking.CancellationReason == "HOLD_EXPIRED"
                    ||
                 (booking.Status == BookingStatus.Pending
                     && booking.HoldExpiresAtUtc != null
                     && booking.HoldExpiresAtUtc <= utcNow))
                    ? "EXPIRED"
                : booking.Status == BookingStatus.Confirmed
                    && !booking.Payments.Any(p => p.Status == PaymentStatus.Success)
                    ? "UNVERIFIED"
                : booking.Status == BookingStatus.Pending ? "PENDING"
                : booking.Status == BookingStatus.Confirmed ? "CONFIRMED"
                : booking.Status == BookingStatus.Completed ? "COMPLETED"
                : booking.Status == BookingStatus.Cancelled ? "CANCELLED"
                : "REJECTED"
        });

        var groupedCounts = await statusProjection
            .GroupBy(x => x.EffectiveStatus)
            .Select(g => new
            {
                Status = g.Key,
                Count = g.Count()
            })
            .ToListAsync(cancellationToken);

        var statusCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["ALL"] = groupedCounts.Sum(x => x.Count),
            ["PENDING"] = 0,
            ["CONFIRMED"] = 0,
            ["COMPLETED"] = 0,
            ["CANCELLED"] = 0,
            ["REJECTED"] = 0,
            ["EXPIRED"] = 0,
            ["UNVERIFIED"] = 0
        };
        foreach (var row in groupedCounts)
        {
            statusCounts[row.Status] = row.Count;
        }
        var filteredQuery = baseQuery;
        if (!string.IsNullOrEmpty(statusFilter) && statusFilter != "ALL")
        {
            filteredQuery = statusFilter switch
            {
                "EXPIRED" => filteredQuery.Where(b =>
                    !b.Payments.Any(p => p.Status == PaymentStatus.Success)
                        &&
                    (b.CancellationReason == "HOLD_EXPIRED"
                        ||
                     (b.Status == BookingStatus.Pending
                         && b.HoldExpiresAtUtc != null
                         && b.HoldExpiresAtUtc <= utcNow))),
                "UNVERIFIED" => filteredQuery.Where(b =>
                    b.Status == BookingStatus.Confirmed && !b.Payments.Any(p => p.Status == PaymentStatus.Success)),
                "PENDING" => filteredQuery.Where(b =>
                    b.Status == BookingStatus.Pending
                        &&
                    (b.HoldExpiresAtUtc == null
                        || b.HoldExpiresAtUtc > utcNow
                        || b.Payments.Any(p => p.Status == PaymentStatus.Success))),
                "CONFIRMED" => filteredQuery.Where(b =>
                    b.Status == BookingStatus.Confirmed && b.Payments.Any(p => p.Status == PaymentStatus.Success)),
                "COMPLETED" => filteredQuery.Where(b => b.Status == BookingStatus.Completed),
                "CANCELLED" => filteredQuery.Where(b =>
                    b.Status == BookingStatus.Cancelled && b.CancellationReason != "HOLD_EXPIRED"),
                "REJECTED" => filteredQuery.Where(b => b.Status == BookingStatus.Rejected),
                _ => filteredQuery
            };
        }

        IOrderedQueryable<Booking> OrderBookings(IQueryable<Booking> bookings) => query.NewestFirst
            ? bookings.OrderByDescending(booking => booking.Id)
            : bookings
                .OrderByDescending(booking => booking.BookingDate)
                .ThenByDescending(booking => booking.Id);

        var totalCount = await filteredQuery.CountAsync(cancellationToken);
        var pageIds = await OrderBookings(filteredQuery)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(booking => booking.Id)
            .ToListAsync(cancellationToken);

        var records = pageIds.Count == 0
            ? new List<Booking>()
            : await OrderBookings(context.Bookings.AsNoTracking()
                .Where(b => pageIds.Contains(b.Id))
                .Include(booking => booking.User).ThenInclude(user => user!.Profile)
                .Include(booking => booking.Payments)
                .Include(booking => booking.CreatedByUser).ThenInclude(user => user!.Profile))
                .AsSingleQuery()
                .ToListAsync(cancellationToken);

        var detailQuery = context.BookingDetails
            .AsNoTracking()
            .Where(detail => pageIds.Contains(detail.BookingId));
        var slots = (await (from detail in detailQuery
                            join court in scopedCourts on detail.CourtId equals court.Id into courtMatches
                            from court in courtMatches.DefaultIfEmpty()
                            join time in context.TimeSlots.AsNoTracking() on detail.TimeSlotId equals time.Id into timeMatches
                            from time in timeMatches.DefaultIfEmpty()
                            select new
                            {
                                detail.Id,
                                detail.BookingId,
                                detail.CourtId,
                                detail.Date,
                                detail.Price,
                                CourtName = court == null ? null : court.Name,
                                SportName = court == null ? null : court.Sport!.Name,
                                VenueId = court == null ? (int?)null : court.VenueId,
                                VenueName = court == null ? null : court.Venue!.Name,
                                Available = court != null
                                    && court.Status == "AVAILABLE"
                                    && court.Venue!.Status == "ACTIVE",
                                StartTime = time == null ? (TimeSpan?)null : time.StartTime,
                                EndTime = time == null ? (TimeSpan?)null : time.EndTime
                            }).ToListAsync(cancellationToken))
            .ToLookup(slot => slot.BookingId);

        var detailIdList = slots.SelectMany(g => g).Select(s => s.Id).ToList();
        var sessions = detailIdList.Count == 0
            ? new List<SportHub.API.Entities.CourtUseSession>()
            : await context.CourtUseSessions.AsNoTracking()
                .Where(session => detailIdList.Contains(session.BookingDetailId))
                .ToListAsync(cancellationToken);
        var byDetail = sessions.ToDictionary(session => session.BookingDetailId);
        var attendance = detailIdList.Count == 0
            ? new Dictionary<int, SportHub.API.Entities.BookingAttendance>()
            : await context.BookingAttendances.AsNoTracking()
                .Where(row => detailIdList.Contains(row.BookingDetailId))
                .ToDictionaryAsync(row => row.BookingDetailId, cancellationToken);

        if (snapshot != null)
        {
            await snapshot.CommitAsync(cancellationToken);
        }
        var canOperate = User.HasClaim("permission", Permissions.OperateCourts);
        var items = records
            .Select(booking =>
        {
            var payment = booking.Payments
                .OrderByDescending(item => item.Status == PaymentStatus.Success)
                .ThenByDescending(item => item.Id)
                .FirstOrDefault();
            var paid = payment?.Status == PaymentStatus.Success;
            var status = policy.Status(booking, paid);
            if (status == "CONFIRMED" && !paid)
            {
                status = "UNVERIFIED";
            }
            var details = slots[booking.Id]
                .Select(slot =>
            {
                var time = slot.StartTime.HasValue && slot.EndTime.HasValue
                    ? BookingTimeRange.From(slot.Date.Date, slot.StartTime.Value, slot.EndTime.Value) : null;
                byDetail.TryGetValue(slot.Id, out var session);
                if (session?.CourtId != slot.CourtId)
                {
                    session = null;
                }
                return new
                {
                    slot.Id,
                    slot.CourtId,
                    slot.CourtName,
                    slot.VenueName,
                    slot.VenueId,
                    slot.SportName,
                    slot.Price,
                    slot.Available,
                    Date = DateOnly.FromDateTime(slot.Date),
                    StartsAt = time?.Start,
                    EndsAt = time?.End,
                    SessionId = session?.Id,
                    Playing = session?.ActiveCourtId == slot.CourtId && !session.EndedAt.HasValue,
                    CheckedOut = session is { ActiveCourtId: null, EndedAt: not null }
                        && session.EndedAt >= session.StartedAt,
                    LegacyArrival = session?.StartedAt,
                    LegacyDeparture = session?.EndedAt
                };
            })
                .OrderBy(slot => slot.StartsAt)
                .ToArray();

            var first = details.FirstOrDefault();
            var known = first != null && details.All(slot => slot.StartsAt.HasValue && slot.CourtName != null);
            var confirmed = booking.Status == BookingStatus.Confirmed;
            var groups = details
                .Where(slot => slot.StartsAt.HasValue && slot.EndsAt.HasValue && slot.VenueId.HasValue)
                .GroupBy(slot => (slot.CourtId, slot.Date))
                .SelectMany(group => BookingAttendanceService.Partition(group,
                    slot => new(slot.StartsAt!.Value, slot.EndsAt!.Value), slot => slot.Id))
                .Select(group =>
                {
                    var anchor = group[0];
                    attendance.TryGetValue(anchor.Id, out var row);
                    var legacy = group.Where(slot => slot.LegacyArrival.HasValue).ToArray();
                    var arrived = row?.CheckedInAt ?? (legacy.Length > 0
                        && legacy.Min(slot => slot.LegacyArrival) is DateTime minArrival ? VenueClock.ToVenueLocal(minArrival) : (DateTime?)null);
                    var left = row?.CheckedOutAt ?? (legacy.Length > 0
                        && legacy.All(slot => slot.CheckedOut)
                        && legacy.Max(slot => slot.LegacyDeparture) is DateTime maxDep ? VenueClock.ToVenueLocal(maxDep) : (DateTime?)null);
                    var state = BookingAttendanceService.State(
                        confirmed,
                        anchor.StartsAt!.Value,
                        group[^1].EndsAt!.Value,
                        localNow,
                        arrived,
                        left,
                        row?.NoShowAt);
                    return new
                    {
                        Anchor = anchor,
                        state.Action,
                        state.Status,
                        CheckedOut = row?.CheckedOutAt != null
                            || (legacy.Length > 0
                            && group.All(slot => slot.CheckedOut))
                    };
                })
                .OrderBy(group => group.Anchor.StartsAt)
                .ToList();

            var active = groups.FirstOrDefault(group => group.Status == "IN_USE");
            var noShow = groups.Any(group => group.Status == "NO_SHOW");
            var upcoming = confirmed && known && active == null && first!.StartsAt > localNow;
            var allCheckedOut = known && groups.Count > 0 && groups.All(group => group.CheckedOut);
            var ready = groups.FirstOrDefault(group => group.Action == "CHECK_IN");
            var singleCourt = first != null && details.All(slot => slot.CourtId == first.CourtId);
            var selected = active ?? ready;
            var action = canOperate && selected?.Action != null
                ? new Operation(
                    selected.Action,
                    selected.Anchor.CourtId,
                    selected.Anchor.Id,
                    selected.Anchor.VenueId,
                    selected.Anchor.Date)
                : canOperate
                    && confirmed
                    && singleCourt
                    && allCheckedOut
                    && details.All(slot => slot.EndsAt <= localNow)
                    && !string.IsNullOrWhiteSpace(booking.BookingCode)
                    ? new Operation("COMPLETE", first!.CourtId, null) : null;

            var customer = BookingCustomerView.From(booking);
            var hasUsage = details.Any(d => d.Playing || d.CheckedOut || d.LegacyArrival.HasValue)
            || details.Any(d => attendance.TryGetValue(d.Id, out var a) && a.CheckedInAt != null);

            return new
            {
                booking.Id,
                booking.BookingCode,
                booking.BookingType,
                Date = DateOnly.FromDateTime(booking.BookingDate),
                Status = status,
                Customer = customer,
                CreatedBy = booking.CreatedByUser == null ? null : new
                {
                    Id = booking.CreatedByUser.Id,
                    Name = booking.CreatedByUser.Profile?.FullName ?? booking.CreatedByUser.Username
                },
                Subtotal = booking.Subtotal == 0 ? booking.TotalAmount + booking.Discount : booking.Subtotal,
                booking.Discount,
                booking.TotalAmount,
                booking.VoucherCode,
                Payment = payment == null ? null : new
                {
                    Status = payment.Status.ToString().ToUpperInvariant(),
                    Method = payment.PaymentMethod.ToString().ToUpperInvariant(),
                    payment.Amount,
                    payment.ReceivedAmount,
                    payment.IsMock,
                    payment.ReconciliationReason
                },
                booking.RefundStatus,
                booking.RefundAmount,
                booking.RefundDueAtUtc,
                booking.RefundedAtUtc,
                booking.RefundNote,
                booking.CancellationReason,
                booking.CancelReasonText,
                booking.JoinDeadline,
                booking.OpenPlayTitle,
                booking.OpenPlayClosedAt,
                HasUsage = hasUsage,
                Usage = active != null ? "PLAYING" : noShow ? "NO_SHOW" : allCheckedOut ? "CHECKED_OUT" : upcoming ? "UPCOMING"
                    : ready != null ? "AWAITING_CHECK_IN" : confirmed
                        && known
                        && details.All(slot => slot.EndsAt <= localNow)
                        ? "ELAPSED" : "NONE",
                Slots = details.Select(slot => new
                {
                    slot.Id,
                    slot.CourtId,
                    slot.CourtName,
                    slot.VenueName,
                    slot.VenueId,
                    slot.SportName,
                    slot.Date,
                    slot.StartsAt,
                    slot.EndsAt,
                    slot.Price
                }),
                Action = action
            };
        })
            .ToList();

        return Ok(new
        {
            From = firstDay,
            To = lastDay,
            Page = query.Page,
            PageSize = query.PageSize,
            TotalCount = totalCount,
            TotalPages = (int)Math.Ceiling(totalCount / (double)query.PageSize),
            StatusCounts = statusCounts,
            AllVenues = isAdmin,
            Venues = venues,
            Courts = courtList,
            Items = items,
            CanCreateForCustomer,
            CanManageBookings,
            CanRefund
        });
    }
}
