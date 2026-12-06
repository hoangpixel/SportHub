using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SportHub.API.DTOs.OpenPlay;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed partial class OpenPlayService
{
    private sealed record BookingSlot(int BookingId, Court Court, DateTime Date, TimeSpan Start, TimeSpan End);

    public async Task<IReadOnlyList<OpenPlayBookingOption>> MyBookingsAsync(int actor, int[] ids, CancellationToken token)
    {
        if (ids.Length > 100) throw new BookingRequestException(400, "Chỉ chọn tối đa 100 lượt đặt sân.");
        var query = context.Bookings.AsNoTracking().Where(item => item.UserId == actor);
        if (ids.Length > 0) query = query.Where(item => ids.Contains(item.Id));
        var bookings = await query.OrderByDescending(item => item.Id).Take(100).ToListAsync(token);
        var slots = (await ReadBookingSlots(bookings.Select(item => item.Id).ToArray(), token)).ToLookup(slot => slot.BookingId);
        return bookings.Select(item => BookingOption(item, slots[item.Id].ToArray())).ToArray();
    }

    private Task<List<BookingSlot>> ReadBookingSlots(int[] ids, CancellationToken token) =>
        (from detail in context.BookingDetails.AsNoTracking()
         join time in context.TimeSlots on detail.TimeSlotId equals time.Id
         join court in context.Courts.Include(item => item.Venue).Include(item => item.Sport) on detail.CourtId equals court.Id
         where ids.Contains(detail.BookingId)
         orderby detail.Date, time.StartTime
         select new BookingSlot(detail.BookingId, court, detail.Date, time.StartTime, time.EndTime)).ToListAsync(token);

    private OpenPlayBookingOption BookingOption(Booking booking, IReadOnlyList<BookingSlot> slots, bool checkDefaultDeadline = true)
    {
        var first = slots.FirstOrDefault();
        var court = first?.Court;
        var start = first is null ? (DateTime?)null : first.Date.Date + first.Start;
        var end = start;
        var continuous = first is not null;
        foreach (var slot in slots)
        {
            if (slot.Court.Id != court!.Id || slot.Date.Date + slot.Start != end || slot.End <= slot.Start)
                continuous = false;
            end = slot.Date.Date + slot.End;
        }

        var deadline = start?.AddMinutes(-Math.Clamp(court?.OpenPlayCloseBeforeMinutes ?? 0, 0, 10080));
        var capacity = court?.OpenPlayMaxCapacity ?? 100;
        if (court?.Capacity is > 0) capacity = Math.Min(capacity, court.Capacity.Value);
        var existing = booking.BookingType == OpenPlayType ? booking.Id : (int?)null;
        var now = LocalNow;
        var reason = existing.HasValue ? null
            : booking.BookingType != "PRIVATE" || booking.BookingGroupId.HasValue ? "Chỉ mở kèo từ lượt đặt sân lẻ."
            : booking.Status != BookingStatus.Confirmed ? "Lượt đặt sân chưa được xác nhận hoặc không còn hiệu lực."
            : !continuous ? "Cần các khung giờ liên tục trên cùng một sân."
            : court is not { OpenPlayEnabled: true } ? "Sân đã tắt mở kèo mới."
            : capacity < 2 ? "Sức chứa của sân không đủ để mở kèo."
            : start <= now || (checkDefaultDeadline && deadline <= now) ? "Đã qua thời gian mở kèo."
            : null;
        return new(booking.Id, existing, !existing.HasValue && reason is null, reason, court?.Name,
            court?.Venue?.Name, court?.Sport?.Name, start, end, deadline, capacity, booking.TotalAmount);
    }

    public async Task<OpenPlaySessionDto> PublishAsync(int actor, PublishOpenPlayRequest request, CancellationToken token)
    {
        var title = request.Title?.Trim();
        var description = request.Description?.Trim();
        var level = ResolveLevel(request.Level);
        if (request.BookingId <= 0 || title is not { Length: >= 3 and <= 100 } || description?.Length > 500 ||
            level is null || request.Capacity is < 2 or > 100 ||
            request.ExistingGroupSize < 1 || request.ExistingGroupSize > request.Capacity ||
            request.FeePerPersonVnd is < 0 or > 9999999999L)
            throw new BookingRequestException(400, "Thông tin kèo, số người hoặc phí VND không hợp lệ.");

        await using var mutation = await BookingMutationLock.BeginAsync(context, request.BookingId);
        await RequireActiveUserAsync(actor, token);
        var booking = await context.Bookings.SingleOrDefaultAsync(item => item.Id == request.BookingId && item.UserId == actor, token)
            ?? throw new BookingRequestException(404, "Không tìm thấy lượt đặt sân của bạn.");
        var slots = await ReadBookingSlots([booking.Id], token);
        var option = BookingOption(booking, slots, checkDefaultDeadline: false);
        if (!option.OpenPlayEligible)
            throw new BookingRequestException(409, option.OpenPlayReason ?? "Lượt đặt sân đã được mở thành kèo.");
        if (await context.BookingParticipants.AnyAsync(item => item.BookingId == booking.Id, token))
            throw new BookingRequestException(409, "Lượt đặt sân đã có dữ liệu người tham gia.");
        var deadline = request.JoinDeadline ?? option.DefaultJoinDeadline;
        if (!deadline.HasValue || deadline <= LocalNow || deadline > option.StartsAt ||
            request.Capacity > option.OpenPlayMaxCapacity ||
            (decimal)request.FeePerPersonVnd * request.Capacity > booking.TotalAmount)
            throw new BookingRequestException(400, "Sức chứa, hạn tham gia hoặc tổng phí của kèo không hợp lệ.");

        booking.BookingType = OpenPlayType;
        booking.OpenPlayTitle = title;
        booking.OpenPlayDescription = description;
        booking.OpenPlayLevel = level;
        booking.MinPlayers = 2;
        booking.MaxPlayers = request.Capacity;
        booking.JoinDeadline = deadline;
        booking.OpenPlayFeePerPersonVnd = request.FeePerPersonVnd;
        booking.OpenPlayExistingGroupSize = request.ExistingGroupSize;
        booking.Participants.Add(new BookingParticipant { UserId = actor, Status = Joined, JoinedAt = LocalNow });
        await context.SaveChangesAsync(token);
        await mutation.CommitAsync();
        return await GetAsync(booking.Id, actor, token);
    }

    public async Task<OpenPlaySessionDto> UpdateAsync(int bookingId, int actor, UpdateOpenPlayRequest request, CancellationToken token)
    {
        var title = request.Title?.Trim();
        var description = request.Description?.Trim() ?? string.Empty;
        var level = ResolveLevel(request.Level);
        if (title is not { Length: >= 3 and <= 100 } || description.Length > 500 || level is null ||
            request.Capacity < 2 || request.JoinDeadline is not { Kind: DateTimeKind.Unspecified } deadline ||
            request.FeePerPersonVnd is < 0 or > 9999999999L)
            throw new BookingRequestException(400, "Thông tin kèo không hợp lệ.");

        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, token);
        if (booking.UserId != actor) throw new BookingRequestException(403, "Chỉ chủ kèo mới được chỉnh sửa kèo.");
        await RequireActiveUserAsync(actor, token);
        var (start, _) = await GetStartEndAsync(bookingId, token);
        if (!CanEdit(booking, start)) throw new BookingRequestException(409, "Kèo này đã đóng hoặc không còn chỉnh sửa được.");
        if (deadline <= LocalNow || deadline > start || (deadline == start && deadline != booking.JoinDeadline))
            throw new BookingRequestException(400, "Hạn tham gia phải ở tương lai và trước giờ chơi.");

        var options = await GetEditOptionsAsync(booking, token);
        if (request.Capacity < booking.MinPlayers || request.Capacity > options.MaxCapacity)
            throw new BookingRequestException(400, "Số người tối đa không phù hợp với sức chứa của sân.");
        if (request.Capacity < await JoinedCountAsync(booking, token))
            throw new BookingRequestException(409, "Số người tối đa không thể thấp hơn số chỗ đã giữ.");
        var fee = request.FeePerPersonVnd ?? booking.OpenPlayFeePerPersonVnd;
        var feeChanged = fee != booking.OpenPlayFeePerPersonVnd;
        if (feeChanged && options.FeeLocked)
            throw new BookingRequestException(409, "Đã có người đăng ký nên không thể đổi phí mỗi người.");
        if ((feeChanged || request.Capacity != booking.MaxPlayers) && fee is long amount && (decimal)amount * request.Capacity > booking.TotalAmount)
            throw new BookingRequestException(400, "Tổng phí của kèo không được vượt tiền đặt sân.");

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
        var slots = await ReadBookingSlots([booking.Id], token);
        var capacity = BookingOption(booking, slots).OpenPlayMaxCapacity;
        var feeLocked = await context.BookingParticipants.AsNoTracking().AnyAsync(row => row.BookingId == booking.Id &&
            (row.UserId == null || row.UserId != booking.UserId), token);
        return new OpenPlayEditOptions(Math.Max(capacity, booking.MaxPlayers.GetValueOrDefault()), feeLocked);
    }

    private static string? ResolveLevel(string? level) => level switch
    {
        "ANY" => "Mọi trình độ", "BEGINNER" => "Mới bắt đầu",
        "INTERMEDIATE" => "Trung bình", "ADVANCED" => "Khá", _ => null
    };

    private IQueryable<Court> ManagedCourts(ClaimsPrincipal principal)
    {
        var venues = VenueAccess.OperationalVenues(context, principal).Select(item => item.Id);
        return context.Courts.AsNoTracking().Where(item => venues.Contains(item.VenueId));
    }

    public Task<List<ManagedOpenPlayCourt>> GetManagedCourtsAsync(ClaimsPrincipal principal, CancellationToken token) =>
        ManagedCourts(principal).OrderBy(court => court.Venue!.Name).ThenBy(court => court.Name)
            .Select(court => new ManagedOpenPlayCourt(court.Id, court.Name, court.Venue!.Name, court.SportId, court.Sport!.Name))
            .ToListAsync(token);

    public async Task<OpenPlaySessionDto> GetManagedAsync(int bookingId, ClaimsPrincipal principal, CancellationToken token)
    {
        await RequireParticipantManagementAsync(bookingId, principal, token, managerOnly: true);
        var booking = await FindOpenPlayBookingAsync(bookingId, false, token);
        return (await BuildSessionsAsync([booking], VenueAccess.UserId(principal), token)).SingleOrDefault()
            ?? throw new BookingRequestException(404, "Không tìm thấy buổi Open Play.");
    }

    public async Task<OpenPlayPage> ListManagedAsync(ClaimsPrincipal principal, ManagedOpenPlayQuery filters, CancellationToken token)
    {
        var keyword = filters.Keyword?.Trim();
        var state = filters.Status?.Trim();
        var page = filters.Page;
        var pageSize = filters.PageSize;
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue ||
            filters.CourtId is <= 0 || filters.SportId is <= 0 || keyword?.Length > 150 ||
            state is not (null or "" or "OPEN" or "FULL" or "CLOSED" or "CANCELLED" or "ENDED" or "EXPIRED" or "UNAVAILABLE"))
            throw new BookingRequestException(400, "Bộ lọc Open Play không hợp lệ.");
        if (!principal.HasClaim("permission", Permissions.ManageOpenPlayParticipants))
            throw new BookingRequestException(403, "Bạn không có quyền quản lý Open Play.");

        var courts = ManagedCourts(principal);
        var query = context.Bookings.AsNoTracking().Where(item => item.BookingType == OpenPlayType &&
            item.BookingDetails.Any() && !item.BookingDetails.Any(detail => !courts.Any(court => court.Id == detail.CourtId)));
        if (filters.CourtId is int courtId)
            query = query.Where(item => item.BookingDetails.Any(detail => detail.CourtId == courtId));
        if (filters.SportId is int sportId)
            query = query.Where(item => item.BookingDetails.Any(detail =>
                courts.Any(court => court.Id == detail.CourtId && court.SportId == sportId)));
        if (filters.Day is DateOnly day)
        {
            var date = day.ToDateTime(TimeOnly.MinValue);
            query = query.Where(item => item.BookingDetails.Any(detail => detail.Date.Date == date));
        }
        if (!string.IsNullOrEmpty(keyword))
            query = query.Where(item => (item.OpenPlayTitle ?? item.Note ?? "").Contains(keyword) ||
                item.User.Username.Contains(keyword) || (item.User.Profile != null &&
                item.User.Profile.FullName != null && item.User.Profile.FullName.Contains(keyword)));

        var now = LocalNow;
        var today = now.Date;
        var time = now.TimeOfDay;
        // Match BuildSessionsAsync so the state filter and page totals agree with the table.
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
            query = sessions.Where(item => item.State == state).Select(item => item.Booking);
        var total = await query.CountAsync(token);
        var rows = await query.Include(item => item.User).ThenInclude(user => user.Profile)
            .OrderByDescending(item => item.BookingDate).ThenByDescending(item => item.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);
        return new(page, pageSize, total, (int)Math.Ceiling(total / (double)pageSize),
            await BuildSessionsAsync(rows, VenueAccess.UserId(principal), token));
    }

    public async Task CloseAsync(int bookingId, ClaimsPrincipal principal, string? reason, CancellationToken token)
    {
        reason = ValidateReason(reason);
        var actor = VenueAccess.UserId(principal);
        if (!actor.HasValue || !principal.HasClaim("permission", Permissions.ManageOpenPlayParticipants) ||
            !(VenueAccess.HasRole(principal, "ADMIN") || VenueAccess.HasRole(principal, "OWNER")))
            throw new BookingRequestException(403, "Bạn không có quyền đóng kèo.");
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        await RequireActiveUserAsync(actor.Value, token);
        await RequireParticipantManagementAsync(bookingId, principal, token, managerOnly: true);
        var booking = await FindOpenPlayBookingAsync(bookingId, false, token);
        if (booking.OpenPlayClosedAt.HasValue) return;
        booking.OpenPlayClosedAt = LocalNow;
        booking.OpenPlayClosedByUserId = actor;
        booking.OpenPlayClosedReason = reason;
        await context.SaveChangesAsync(token);
        await mutation.CommitAsync();
    }

    private static string ValidateReason(string? reason) => reason?.Trim() is { Length: >= 1 and <= 500 } value
        ? value : throw new BookingRequestException(400, "Nhập lý do từ 1 đến 500 ký tự.");
}
