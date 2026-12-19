using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SportHub.API.DTOs.OpenPlay;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed partial class OpenPlayService
{
    public async Task<OpenPlaySessionDto> UpdateAsync(
        int bookingId,
        int actor,
        UpdateOpenPlayRequest request,
        CancellationToken token)
    {
        var title = request.Title?.Trim();
        var description = request.Description?.Trim() ?? string.Empty;
        var level = ResolveLevel(request.Level);
        if (title is not { Length: >= 3 and <= 100 } || description.Length > 500 || level is null ||
            request.Capacity < 2 || !request.JoinDeadline.HasValue ||
            request.FeePerPersonVnd is < 0 or > 9999999999L)
        {
            throw new BookingRequestException(400, "Thông tin kèo không hợp lệ.");
        }
        var deadline = request.JoinDeadline.Value;
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, token);
        if (booking.UserId != actor)
        {
            throw new BookingRequestException(403, "Chỉ chủ kèo mới được chỉnh sửa kèo.");
        }
        await RequireActiveUserAsync(actor, token);
        var (start, _) = await GetStartEndAsync(bookingId, token);
        if (!CanEdit(booking, start))
        {
            throw new BookingRequestException(409, "Kèo này đã đóng hoặc không còn chỉnh sửa được.");
        }
        OpenPlayDeadlinePolicy.Validate(deadline, start, LocalNow);

        var options = await GetEditOptionsAsync(booking, token);
        if (request.Capacity < booking.MinPlayers || request.Capacity > options.MaxCapacity)
        {
            throw new BookingRequestException(400, "Số người tối đa không phù hợp với sức chứa của sân.");
        }
        if (request.Capacity < await JoinedCountAsync(booking, token))
        {
            throw new BookingRequestException(409, "Số người tối đa không thể thấp hơn số chỗ đã giữ.");
        }
        var fee = request.FeePerPersonVnd ?? booking.OpenPlayFeePerPersonVnd;
        var feeChanged = fee != booking.OpenPlayFeePerPersonVnd;
        if (feeChanged && options.FeeLocked)
        {
            throw new BookingRequestException(409, "Đã có người đăng ký nên không thể đổi phí mỗi người.");
        }
        if ((feeChanged
            || request.Capacity != booking.MaxPlayers)
            && fee is long amount
            && (decimal)amount * request.Capacity > booking.TotalAmount)
        {
            throw new BookingRequestException(400, "Tổng phí của kèo không được vượt tiền đặt sân.");
        }
        booking.OpenPlayTitle = title;
        booking.OpenPlayDescription = description;
        booking.OpenPlayLevel = level;
        booking.MaxPlayers = request.Capacity;
        booking.JoinDeadline = deadline;
        booking.OpenPlayFeePerPersonVnd = fee;
        await context.SaveChangesAsync(token);
        await mutation.CommitAsync();
        return await GetAsync(bookingId, actor, token);
    }

    private bool CanEdit(Booking booking, DateTime start) =>
        booking.Status == BookingStatus.Confirmed && !booking.OpenPlayClosedAt.HasValue && start > LocalNow;

    private async Task<OpenPlayEditOptions> GetEditOptionsAsync(Booking booking, CancellationToken token)
    {
        var courtIds = await context.BookingDetails.AsNoTracking()
            .Where(detail => detail.BookingId == booking.Id)
            .Select(detail => detail.CourtId).Distinct().ToListAsync(token);
        var court = courtIds.Count > 0
            ? await context.Courts.AsNoTracking().SingleOrDefaultAsync(c => c.Id == courtIds[0], token)
            : null;
        var capacity = court?.OpenPlayMaxCapacity ?? 100;
        if (court?.Capacity is > 0)
        {
            capacity = Math.Min(capacity, court.Capacity.Value);
        }
        var feeLocked = await context.BookingParticipants
            .AsNoTracking()
            .AnyAsync(row => row.BookingId == booking.Id &&
            (row.UserId == null || row.UserId != booking.UserId), token);
        return new OpenPlayEditOptions(Math.Max(capacity, booking.MaxPlayers.GetValueOrDefault()), feeLocked);
    }

    private static string? ResolveLevel(string? level) => level?.Trim() switch
    {
        "ANY" or "Mọi trình độ" => "Mọi trình độ",
        "BEGINNER" or "Mới bắt đầu" => "Mới bắt đầu",
        "INTERMEDIATE" or "Trung bình" => "Trung bình",
        "ADVANCED" or "Khá" => "Khá",
        _ => null
    };

    private IQueryable<Court> ManagedCourts(ClaimsPrincipal principal)
    {
        if (!VenueAccess.IsAdmin(principal) && VenueAccess.UserId(principal) is null)
        {
            return context.Courts.AsNoTracking().Where(court => false);
        }
        var venues = VenueAccess.OperationalVenues(context, principal).Select(item => item.Id);
        return context.Courts.AsNoTracking().Where(item => venues.Contains(item.VenueId));
    }

    private IQueryable<Booking> ManagedOpenPlayBookings(ClaimsPrincipal principal)
    {
        var courts = ManagedCourts(principal);
        return context.Bookings.AsNoTracking().Where(booking => booking.BookingType == OpenPlayType &&
            booking.BookingDetails.Any() &&
            !booking.BookingDetails.Any(detail => !courts.Any(court => court.Id == detail.CourtId)));
    }

    public Task<List<ManagedOpenPlayCourt>> GetManagedCourtsAsync(
        ClaimsPrincipal principal,
        CancellationToken token) =>
        ManagedCourts(principal)
            .OrderBy(court => court.Venue!.Name)
            .ThenBy(court => court.Name)
            .Select(court => new ManagedOpenPlayCourt(
                court.Id,
                court.Name,
                court.Venue!.Name,
                court.SportId,
                court.Sport!.Name))
            .ToListAsync(token);

    public async Task<OpenPlaySessionDto> GetManagedAsync(
        int bookingId,
        ClaimsPrincipal principal,
        CancellationToken token)
    {
        await RequireParticipantManagementAsync(bookingId, principal, token, managerOnly: true);
        var booking = await FindOpenPlayBookingAsync(bookingId, false, token);
        return (await BuildSessionsAsync([booking], VenueAccess.UserId(principal), token)).SingleOrDefault()
            ?? throw new BookingRequestException(404, "Không tìm thấy buổi Open Play.");
    }

    public async Task<OpenPlayPage> ListManagedAsync(
        ClaimsPrincipal principal,
        ManagedOpenPlayQuery filters,
        CancellationToken token)
    {
        var keyword = filters.Keyword?.Trim();
        var state = filters.Status?.Trim();
        var page = filters.Page;
        var pageSize = filters.PageSize;
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue ||
            filters.CourtId is <= 0 || filters.SportId is <= 0 || keyword?.Length > 150
            ||
            state is not (null or "" or "OPEN" or "FULL" or "CLOSED" or "CANCELLED" or "ENDED" or "EXPIRED" or "UNAVAILABLE"))
        {
            throw new BookingRequestException(400, "Bộ lọc Open Play không hợp lệ.");
        }
        if (!principal.HasClaim("permission", Permissions.ManageOpenPlayParticipants))
        {
            throw new BookingRequestException(403, "Bạn không có quyền quản lý Open Play.");
        }
        var query = ManagedOpenPlayBookings(principal);
        if (filters.CourtId is int courtId)
        {
            query = query.Where(item => item.BookingDetails.Any(detail => detail.CourtId == courtId));
        }
        if (filters.SportId is int sportId)
        {
            var sportCourts = ManagedCourts(principal).Where(court => court.SportId == sportId);
            query = query.Where(item => item.BookingDetails.Any(detail =>
                sportCourts.Any(court => court.Id == detail.CourtId)));
        }
        if (filters.Day is DateOnly day)
        {
            var date = day.ToDateTime(TimeOnly.MinValue);
            query = query.Where(item => item.BookingDetails.Any(detail => detail.Date.Date == date));
        }
        if (!string.IsNullOrEmpty(keyword))
        {
            query = query.Where(item => (item.OpenPlayTitle ?? item.Note ?? "").Contains(keyword) ||
                (item.User != null && (item.User.Username.Contains(keyword) || (item.User.Profile != null &&
                item.User.Profile.FullName != null && item.User.Profile.FullName.Contains(keyword)))));
        }
        var now = LocalNow;
        var today = now.Date;
        var time = now.TimeOfDay;
        var sessions = query.Select(item => new
        {
            Booking = item,
            State = item.OpenPlayClosedAt.HasValue ? "CLOSED"
                : item.Status == BookingStatus.Cancelled ? "CANCELLED"
                : item.Status == BookingStatus.Completed || !item.BookingDetails.Any(detail =>
                    context.TimeSlots.Any(slot => slot.Id == detail.TimeSlotId &&
                        (detail.Date.Date > today || detail.Date.Date == today && slot.EndTime > time))) ? "ENDED"
                : item.Status != BookingStatus.Confirmed ? "UNAVAILABLE"
                : item.JoinDeadline <= now || item.BookingDetails.Any(detail =>
                    context.TimeSlots.Any(slot => slot.Id == detail.TimeSlotId &&
                        (detail.Date.Date < today || detail.Date.Date == today && slot.StartTime <= time))) ? "EXPIRED"
                : context.BookingParticipants.Count(row => row.BookingId == item.Id && row.Status == Joined) +
                    (item.OpenPlayExistingGroupSize ?? 1) - 1 >= item.MaxPlayers ? "FULL" : "OPEN"
        });
        if (!string.IsNullOrEmpty(state))
        {
            query = sessions.Where(item => item.State == state).Select(item => item.Booking);
        }
        var total = await query.CountAsync(token);
        var rows = await query.Include(item => item.User).ThenInclude(user => user!.Profile)
            .OrderByDescending(item => item.BookingDate).ThenByDescending(item => item.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);
        return new(page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize),
            await BuildSessionsAsync(rows, VenueAccess.UserId(principal), token));
    }

    public async Task CloseAsync(
        int bookingId,
        ClaimsPrincipal principal,
        string? reason,
        CancellationToken token)
    {
        reason = ValidateReason(reason);
        var actor = VenueAccess.UserId(principal);
        if (!actor.HasValue || !principal.HasClaim("permission", Permissions.ManageOpenPlayParticipants) ||
            !(VenueAccess.HasRole(principal, "ADMIN") || VenueAccess.HasRole(principal, "OWNER")))
        {
            throw new BookingRequestException(403, "Bạn không có quyền đóng kèo.");
        }
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        await RequireActiveUserAsync(actor.Value, token);
        await RequireParticipantManagementAsync(bookingId, principal, token, managerOnly: true);
        var booking = await FindOpenPlayBookingAsync(bookingId, false, token);
        if (booking.OpenPlayClosedAt.HasValue)
        {
            return;
        }
        booking.OpenPlayClosedAt = LocalNow;
        booking.OpenPlayClosedByUserId = actor;
        booking.OpenPlayClosedReason = reason;
        await context.SaveChangesAsync(token);
        await mutation.CommitAsync();
    }

    private static string ValidateReason(string? reason) => reason?.Trim() is { Length: >= 1 and <= 500 } value
        ? value : throw new BookingRequestException(400, "Nhập lý do từ 1 đến 500 ký tự.");
}
