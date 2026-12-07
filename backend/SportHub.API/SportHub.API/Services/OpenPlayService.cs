using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs.OpenPlay;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed partial class OpenPlayService(AppDbContext context, TimeProvider timeProvider)
{
    private const string OpenPlayType = "OPEN_PLAY";
    private const string Joined = "JOINED";
    private const string Left = "LEFT";

    private DateTime LocalNow => VenueClock.ToVenueLocal(timeProvider.GetUtcNow().UtcDateTime);

    public async Task<OpenPlayPage> ListAsync(
        OpenPlayQuery request,
        int? currentUserId,
        CancellationToken cancellationToken)
    {
        if (request.Page < 1
            || request.PageSize is < 1 or > 100
            || (long)(request.Page - 1) * request.PageSize > int.MaxValue
            || request.SportId is <= 0
            || request.VenueId is <= 0
            || request.CourtId is <= 0
            || request.DateFrom.HasValue && request.DateTo.HasValue && request.DateTo < request.DateFrom
            || request.Keyword?.Trim().Length > 100)
        {
            throw new BookingRequestException(400, "Bộ lọc Open Play không hợp lệ.");
        }
        var query = context.Bookings.AsNoTracking().Where(booking =>
            booking.BookingType == OpenPlayType && booking.Status == BookingStatus.Confirmed);
        var now = LocalNow;
        var openOnly = request.OnlyAvailable || (!request.IncludeClosed && !request.JoinedOnly && !request.OwnedOnly);
        if (!request.JoinedOnly && !request.OwnedOnly)
        {
            query = query.Where(booking => !booking.BookingDetails.Any(detail => context.Courts
                .Any(court => court.Id == detail.CourtId && court.Sport!.Status != "ACTIVE")));
        }
        if (!request.JoinedOnly)
        {
            query = query.Where(booking => booking.BookingDetails.Any() &&
                !booking.BookingDetails.Any(detail => context.TimeSlots.Any(time => time.Id == detail.TimeSlotId &&
                    (detail.Date < now.Date || detail.Date == now.Date && time.StartTime <= now.TimeOfDay))));
        }
        if (request.DateFrom.HasValue)
        {
            query = query.Where(booking => booking.BookingDate >= request.DateFrom.Value.ToDateTime(TimeOnly.MinValue));
        }
        if (request.DateTo.HasValue)
        {
            query = query.Where(booking => booking.BookingDate < request.DateTo.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));
        }
        if (request.CourtId.HasValue)
        {
            query = query.Where(booking => booking.BookingDetails.Any(detail => detail.CourtId == request.CourtId.Value));
        }
        if (request.SportId.HasValue)
        {
            query = query.Where(booking => booking.BookingDetails.Any(detail => context.Courts
                .Any(court => court.Id == detail.CourtId && court.SportId == request.SportId.Value)));
        }
        if (request.VenueId.HasValue)
        {
            query = query.Where(booking => booking.BookingDetails.Any(detail => context.Courts
                .Any(court => court.Id == detail.CourtId && court.VenueId == request.VenueId.Value)));
        }
        if (!string.IsNullOrWhiteSpace(request.Level))
        {
            var level = request.Level.Trim();
            query = query.Where(booking => booking.OpenPlayLevel == level);
        }
        if (!string.IsNullOrWhiteSpace(request.City))
        {
            var city = request.City.Trim();
            query = query.Where(booking => booking.BookingDetails.Any(detail => context.Courts.Any(court =>
                court.Id == detail.CourtId
                    && context.Venues.Any(venue => venue.Id == court.VenueId
                    && venue.City == city))));
        }
        if (!string.IsNullOrWhiteSpace(request.District))
        {
            var district = request.District.Trim();
            query = query.Where(booking => booking.BookingDetails.Any(detail => context.Courts.Any(court =>
                court.Id == detail.CourtId
                    && context.Venues.Any(venue => venue.Id == court.VenueId
                    && venue.District == district))));
        }
        if (!string.IsNullOrWhiteSpace(request.Ward))
        {
            var ward = request.Ward.Trim();
            query = query.Where(booking => booking.BookingDetails.Any(detail => context.Courts.Any(court =>
                court.Id == detail.CourtId
                    && context.Venues.Any(venue => venue.Id == court.VenueId
                    && venue.Ward == ward))));
        }
        if (openOnly)
        {
            query = query.Where(booking => booking.MaxPlayers.HasValue
                && booking.OpenPlayClosedAt == null
                && booking.JoinDeadline > now
                && context.BookingParticipants.Count(participant => participant.BookingId == booking.Id
                    && participant.Status == Joined)
                    + (booking.OpenPlayExistingGroupSize ?? 1) - 1 < booking.MaxPlayers.Value);
        }
        if (request.JoinedOnly)
        {
            query = currentUserId.HasValue
                ? query.Where(booking => context.BookingParticipants.Any(participant =>
                    participant.BookingId == booking.Id
                        && participant.UserId == currentUserId
                        && participant.Status == Joined))
                : query.Where(_ => false);
        }
        if (request.OwnedOnly)
        {
            query = currentUserId.HasValue ? query.Where(booking => booking.UserId == currentUserId) : query.Where(_ => false);
        }
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(booking =>
                (booking.OpenPlayTitle != null && booking.OpenPlayTitle.Contains(keyword))
                || (booking.Note != null && booking.Note.Contains(keyword))
                || (booking.User != null && booking.User.Username.Contains(keyword))
                || (booking.User != null && booking.User.Profile != null && booking.User.Profile.FullName != null
                && booking.User.Profile.FullName.Contains(keyword))
                || booking.BookingDetails.Any(detail => context.Courts.Any(court => court.Id == detail.CourtId
                    && (court.Name.Contains(keyword) || context.Venues.Any(venue => venue.Id == court.VenueId &&
                        (venue.Name.Contains(keyword) || venue.Address.Contains(keyword) ||
                         (venue.Ward != null && venue.Ward.Contains(keyword)) ||
                         (venue.District != null && venue.District.Contains(keyword)) ||
                         (venue.City != null && venue.City.Contains(keyword))))))));
        }

        var total = await query.CountAsync(cancellationToken);
        var bookings = await query.OrderBy(booking => booking.BookingDate).ThenBy(booking => booking.Id)
            .Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Include(booking => booking.User).ThenInclude(user => user.Profile)
            .Include(booking => booking.BookingDetails)
            .ToListAsync(cancellationToken);
        var items = await BuildSessionsAsync(bookings, currentUserId, cancellationToken);
        return new(request.Page, request.PageSize, total, (int)Math.Ceiling(total / (double)request.PageSize), items);
    }

    public async Task<OpenPlaySessionDto> GetAsync(
        int bookingId,
        int? currentUserId,
        CancellationToken cancellationToken)
    {
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        if (booking.Status is not (BookingStatus.Confirmed or BookingStatus.Cancelled or BookingStatus.Completed)
            && currentUserId != booking.UserId)
        {
            throw new BookingRequestException(404, "Không tìm thấy buổi Open Play.");
        }
        var result = (await BuildSessionsAsync([booking], currentUserId, cancellationToken)).SingleOrDefault();
        if (result == null)
        {
            throw new BookingRequestException(404, "Không tìm thấy buổi Open Play.");
        }
        var participants = await context.BookingParticipants.AsNoTracking()
            .Where(participant => participant.BookingId == bookingId && participant.Status == Joined)
            .Include(participant => participant.User).ThenInclude(user => user!.Profile)
            .OrderBy(participant => participant.JoinedAt).ThenBy(participant => participant.Id)
            .ToListAsync(cancellationToken);
        var editOptions = currentUserId == booking.UserId && CanEdit(booking, result.StartsAt)
            ? await GetEditOptionsAsync(booking, cancellationToken) : null;
        return CopyWithParticipants(
            result,
            participants
            .Select(participant => ToPublicParticipant(participant, booking.UserId ?? 0))
            .ToList(),
            editOptions);
    }

    public async Task<IReadOnlyList<ManagedOpenPlayParticipantDto>> GetManagedParticipantsAsync(
        int bookingId, ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        await RequireParticipantManagementAsync(bookingId, principal, cancellationToken);
        var participants = await context.BookingParticipants
            .AsNoTracking()
            .Where(participant => participant.BookingId == bookingId)
            .Include(participant => participant.User)
            .ThenInclude(user => user!.Profile)
            .Include(participant => participant.AddedByUser)
            .ThenInclude(user => user!.Profile)
            .OrderByDescending(participant => participant.Status == Joined)
            .ThenBy(participant => participant.JoinedAt)
            .ThenBy(participant => participant.Id)
            .ToListAsync(cancellationToken);
        return participants
            .Select(participant => new ManagedOpenPlayParticipantDto(
            participant.Id,
            participant.UserId.HasValue ? "REGISTERED" : "GUEST",
            participant.UserId.HasValue
                ? DisplayName(participant.User?.Profile?.FullName, participant.User?.Username)
                : participant.GuestName ?? string.Empty,
            participant.UserId.HasValue ? null : participant.GuestPhone,
            participant.AddedByUser == null ? null : DisplayName(participant.AddedByUser.Profile?.FullName, participant.AddedByUser.Username),
            participant.Status,
            participant.JoinedAt,
            participant.LeftAt,
            participant.UserId,
            participant.RemovalReason,
            participant.RemovedByUserId))
            .ToList();
    }

    public async Task<IReadOnlyList<OpenPlayUserOptionDto>> SearchUsersAsync(
        int bookingId, string? username, ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        await RequireParticipantManagementAsync(bookingId, principal, cancellationToken, managerOnly: true);
        var keyword = username?.Trim() ?? string.Empty;
        if (keyword.Length is < 2 or > 50)
        {
            throw new BookingRequestException(400, "Username tìm kiếm phải có từ 2 đến 50 ký tự.");
        }
        return await context.Users.AsNoTracking()
            .Where(user => user.Status == UserStatus.Active && user.Username.Contains(keyword))
            .OrderBy(user => user.Username)
            .Take(20)
            .Select(user => new OpenPlayUserOptionDto(
                user.Id, user.Username, user.Profile == null ? null : user.Profile.FullName,
                user.Profile == null ? null : user.Profile.AvatarUrl))
            .ToListAsync(cancellationToken);
    }

    public async Task JoinAsync(int bookingId, int userId, int quantity, CancellationToken cancellationToken)
    {
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        await RequireActiveUserAsync(userId, cancellationToken);
        await RequireJoinableAsync(booking, cancellationToken);
        if (quantity < 1)
        {
            throw new BookingRequestException(400, "Số lượng người tham gia phải từ 1 trở lên.");
        }
        var participant = await context.BookingParticipants.SingleOrDefaultAsync(row =>
            row.BookingId == bookingId && row.UserId == userId, cancellationToken);
        if (participant?.Status == Joined)
        {
            throw new BookingRequestException(409, "Bạn đã tham gia buổi chơi này.");
        }
        var count = await JoinedCountAsync(booking, cancellationToken);
        if (!booking.MaxPlayers.HasValue || quantity > booking.MaxPlayers.Value - count)
        {
            throw new BookingRequestException(409, "Số lượng người vượt quá số chỗ còn lại.");
        }
        var representative = await context.Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => new
            {
                Name = user.Profile != null && !string.IsNullOrWhiteSpace(user.Profile.FullName)
                    ? user.Profile.FullName.Trim() : user.Username,
                Phone = user.Profile != null ? user.Profile.Phone : null
            })
            .SingleAsync(cancellationToken);
        var companionPhone = ContactPhone.Normalize(representative.Phone)
            ?? ContactPhone.Normalize(booking.ContactPhone)
            ?? "0000000000";
        var now = LocalNow;
        if (participant == null)
        {
            participant = new BookingParticipant
            {
                BookingId = bookingId,
                UserId = userId
            };
            context.BookingParticipants.Add(participant);
        }
        participant.Status = Joined;
        participant.JoinedAt = now;
        participant.LeftAt = null;
        participant.RemovalReason = null;
        participant.RemovedByUserId = null;
        participant.GuestName = null;
        participant.GuestPhone = null;
        participant.AddedByUserId = null;
        context.BookingParticipants.AddRange(Enumerable.Range(1, quantity - 1).Select(index => new BookingParticipant
        {
            BookingId = bookingId,
            GuestName = CompanionName(representative.Name, index),
            GuestPhone = companionPhone,
            AddedByUserId = userId,
            OpenPlayGroupLeaderId = userId,
            Status = Joined,
            JoinedAt = now
        }));
        await context.SaveChangesAsync(cancellationToken);
        await mutation.CommitAsync();
    }

    public Task JoinAsync(int bookingId, int userId, CancellationToken cancellationToken) =>
        JoinAsync(bookingId, userId, 1, cancellationToken);

    public async Task LeaveAsync(int bookingId, int userId, CancellationToken cancellationToken)
    {
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        var participant = await context.BookingParticipants.SingleOrDefaultAsync(row =>
            row.BookingId == bookingId && row.UserId == userId && row.Status == Joined, cancellationToken);
        var startAt = await GetStartEndAsync(bookingId, cancellationToken);
        var now = LocalNow;
        var eligibility = OpenPlayRules.EvaluateParticipantLeave(
            booking,
            userId,
            participant != null,
            startAt.Start,
            now);
        if (!eligibility.CanLeave)
        {
            var statusCode = eligibility.Code == "HOST_CANNOT_LEAVE" ? 403 : 409;
            throw new BookingRequestException(statusCode, eligibility.Reason!, code: eligibility.Code);
        }
        participant!.Status = Left;
        participant.LeftAt = now;
        var companions = await context.BookingParticipants.Where(row =>
            row.BookingId == bookingId && row.UserId == null && row.Status == Joined &&
                (row.OpenPlayGroupLeaderId == userId || booking.OpenPlayExistingGroupSize == null &&
                    row.OpenPlayGroupLeaderId == null && row.AddedByUserId == userId))
            .ToListAsync(cancellationToken);
        foreach (var companion in companions)
        {
            companion.Status = Left;
            companion.LeftAt = now;
        }
        await context.SaveChangesAsync(cancellationToken);
        await mutation.CommitAsync();
    }

    public Task AddRegisteredUserAsync(int bookingId, int actorId, int userId, ClaimsPrincipal principal,
        CancellationToken cancellationToken) =>
        AddRegisteredUserAsync(bookingId, actorId, new AddOpenPlayUserRequest
        {
            UserId = userId
        }, principal, cancellationToken);

    public async Task AddGuestAsync(
        int bookingId,
        int actorId,
        AddOpenPlayGuestRequest request,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        await RequireParticipantManagementAsync(bookingId, principal, cancellationToken, managerOnly: true);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        await RequireJoinableAsync(booking, cancellationToken);
        await RequireActiveUserAsync(actorId, cancellationToken);
        var name = request.GuestName.Trim();
        var phone = ContactPhone.Normalize(request.GuestPhone);
        if (name.Length is < 2 or > 150 || phone == null || request.Quantity < 1)
        {
            throw new BookingRequestException(400, "Họ tên hoặc số điện thoại khách không hợp lệ.");
        }
        var count = await JoinedCountAsync(booking, cancellationToken);
        if (!booking.MaxPlayers.HasValue || request.Quantity > booking.MaxPlayers.Value - count)
        {
            throw new BookingRequestException(409, "Số lượng người vượt quá số chỗ còn lại.");
        }
        var names = Enumerable.Range(1, request.Quantity).Select(index =>
            request.Quantity == 1 ? name : $"{name} ({index}/{request.Quantity})").ToArray();
        var activeGuests = await context.BookingParticipants
            .Where(participant =>
                participant.BookingId == bookingId && participant.UserId == null && participant.Status == Joined)
            .Select(participant => new
            {
                participant.GuestName,
                participant.GuestPhone
            })
            .ToListAsync(cancellationToken);
        if (names.Any(guestName => activeGuests.Any(guest => guest.GuestPhone == phone
            && NormalizeName(guest.GuestName) == NormalizeName(guestName))))
        {
            throw new BookingRequestException(409, "Khách này đã được đăng ký trong buổi chơi.");
        }
        context.BookingParticipants.AddRange(names.Select(guestName => new BookingParticipant
        {
            BookingId = bookingId,
            GuestName = guestName,
            GuestPhone = phone,
            AddedByUserId = actorId,
            Status = Joined,
            JoinedAt = LocalNow
        }));
        await context.SaveChangesAsync(cancellationToken);
        await mutation.CommitAsync();
    }

    public async Task AddRegisteredUserAsync(
        int bookingId,
        int actorId,
        AddOpenPlayUserRequest request,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        await RequireParticipantManagementAsync(bookingId, principal, cancellationToken, managerOnly: true);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        await RequireJoinableAsync(booking, cancellationToken);
        await RequireActiveUserAsync(actorId, cancellationToken);
        if (request.Quantity < 1 || request.UserId is <= 0
            || request.UserId is null && string.IsNullOrWhiteSpace(request.Username)
            || request.Username?.Trim().Length > 50)
        {
            throw new BookingRequestException(400, "Tài khoản hoặc số lượng người chơi không hợp lệ.");
        }
        var username = request.Username?.Trim();
        var target = await context.Users
            .AsNoTracking()
            .Where(user => user.Status == UserStatus.Active
                && (request.UserId.HasValue ? user.Id == request.UserId.Value : user.Username == username))
            .Select(user => new
            {
                user.Id,
                user.Username,
                FullName = user.Profile == null ? null : user.Profile.FullName
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (target == null)
        {
            throw new BookingRequestException(404, "Không tìm thấy tài khoản người chơi.");
        }
        var userId = target.Id;
        if (request.UserId.HasValue && username != null
            && !string.Equals(target.Username, username, StringComparison.OrdinalIgnoreCase))
        {
            throw new BookingRequestException(400, "Username không khớp với tài khoản đã chọn.");
        }
        if (!request.UserId.HasValue && username != null
            && !string.Equals(target.Username, username, StringComparison.OrdinalIgnoreCase))
        {
            throw new BookingRequestException(404, "Không tìm thấy tài khoản người chơi.");
        }
        await RequireActiveUserAsync(userId, cancellationToken);
        var participant = await context.BookingParticipants.SingleOrDefaultAsync(row =>
            row.BookingId == bookingId && row.UserId == userId, cancellationToken);
        if (participant?.Status == Joined)
        {
            throw new BookingRequestException(409, "Người dùng đã tham gia buổi chơi.");
        }
        var count = await JoinedCountAsync(booking, cancellationToken);
        if (!booking.MaxPlayers.HasValue || request.Quantity > booking.MaxPlayers.Value - count)
        {
            throw new BookingRequestException(409, "Số lượng người vượt quá số chỗ còn lại.");
        }
        var representativeName = string.IsNullOrWhiteSpace(target.FullName) ? target.Username : target.FullName.Trim();
        var companionPhone = ContactPhone.Normalize(booking.ContactPhone);
        if (request.Quantity > 1 && companionPhone == null)
        {
            throw new BookingRequestException(409, "Không thể giữ chỗ cho người đi cùng vì thiếu số điện thoại liên hệ.");
        }
        if (participant == null)
        {
            participant = new BookingParticipant
            {
                BookingId = bookingId,
                UserId = userId
            };
            context.BookingParticipants.Add(participant);
        }
        participant.Status = Joined;
        participant.JoinedAt = LocalNow;
        participant.LeftAt = null;
        participant.RemovalReason = null;
        participant.RemovedByUserId = null;
        participant.GuestName = null;
        participant.GuestPhone = null;
        participant.AddedByUserId = actorId;
        context.BookingParticipants.AddRange(Enumerable.Range(1, request.Quantity - 1).Select(index => new BookingParticipant
        {
            BookingId = bookingId,
            GuestName = CompanionName(representativeName, index),
            GuestPhone = companionPhone,
            AddedByUserId = userId,
            OpenPlayGroupLeaderId = userId,
            Status = Joined,
            JoinedAt = LocalNow
        }));
        await context.SaveChangesAsync(cancellationToken);
        await mutation.CommitAsync();
    }

    public async Task RemoveParticipantAsync(int bookingId, int participantId, ClaimsPrincipal principal,
        CancellationToken cancellationToken, string? reason = null)
    {
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        await RequireParticipantManagementAsync(bookingId, principal, cancellationToken);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        var participant = await context.BookingParticipants.SingleOrDefaultAsync(row =>
            row.Id == participantId && row.BookingId == bookingId && row.Status == Joined, cancellationToken);
        if (participant == null)
        {
            throw new BookingRequestException(404, "Không tìm thấy participant đang tham gia.");
        }
        if (participant.UserId == booking.UserId)
        {
            throw new BookingRequestException(409, "Không thể xóa chủ kèo; hãy hủy booking để giải phóng sân.");
        }
        var startAt = await GetStartEndAsync(bookingId, cancellationToken);
        if (booking.Status != BookingStatus.Confirmed
            || booking.OpenPlayClosedAt.HasValue
            || startAt.Start <= LocalNow
            ||
            (booking.JoinDeadline.HasValue && booking.JoinDeadline <= LocalNow))
        {
            throw new BookingRequestException(409, "Không thể xóa participant sau khi buổi chơi đã bắt đầu, chốt danh sách hoặc đóng.");
        }
        var removalReason = reason is not null
            || (booking.OpenPlayExistingGroupSize.HasValue
            && !participant.UserId.HasValue)
            ? ValidateReason(reason) : null;
        participant.Status = Left;
        participant.LeftAt = LocalNow;
        participant.RemovalReason = removalReason;
        participant.RemovedByUserId = VenueAccess.UserId(principal);
        if (booking.OpenPlayExistingGroupSize.HasValue && participant.UserId is int groupLeader)
        {
            var companions = await context.BookingParticipants
                .Where(row => row.BookingId == bookingId &&
                row.OpenPlayGroupLeaderId == groupLeader && row.Status == Joined)
                .ToListAsync(cancellationToken);
            foreach (var companion in companions)
            {
                companion.Status = Left;
                companion.LeftAt = participant.LeftAt;
                companion.RemovedByUserId = participant.RemovedByUserId;
                companion.RemovalReason = participant.RemovalReason;
            }
        }
        await context.SaveChangesAsync(cancellationToken);
        await mutation.CommitAsync();
    }

    private async Task RequireParticipantManagementAsync(
        int bookingId,
        ClaimsPrincipal principal,
        CancellationToken cancellationToken,
        bool managerOnly = false)
    {
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        if (!managerOnly && VenueAccess.UserId(principal) == booking.UserId)
        {
            return;
        }
        if (!principal.HasClaim("permission", Permissions.ManageOpenPlayParticipants))
        {
            throw new BookingRequestException(403, "Bạn không có quyền quản lý người tham gia buổi chơi này.");
        }
        var venueIds = VenueAccess.OperationalVenues(context, principal).Select(venue => venue.Id);
        var courtIds = await context.BookingDetails
            .AsNoTracking()
            .Where(detail => detail.BookingId == booking.Id)
            .Select(detail => detail.CourtId)
            .Distinct()
            .ToListAsync(cancellationToken);
        var inScope = courtIds.Count > 0
            && await context.Courts
            .AsNoTracking()
            .Where(court => courtIds.Contains(court.Id)).AllAsync(court => venueIds.Contains(court.VenueId), cancellationToken);
        if (!inScope)
        {
            throw new BookingRequestException(403, "Buổi chơi không thuộc phạm vi cơ sở bạn được quản lý.");
        }
    }

    private async Task<Booking> FindOpenPlayBookingAsync(
        int bookingId,
        bool publicOnly,
        CancellationToken cancellationToken)
    {
        var booking = await context.Bookings.Include(item => item.User).ThenInclude(user => user.Profile)
            .Include(item => item.BookingDetails)
            .SingleOrDefaultAsync(item => item.Id == bookingId && item.BookingType == OpenPlayType
                && (!publicOnly || item.Status == BookingStatus.Confirmed), cancellationToken);
        return booking ?? throw new BookingRequestException(404, "Không tìm thấy buổi Open Play.");
    }

    private async Task RequireActiveUserAsync(int userId, CancellationToken cancellationToken)
    {
        if (!await context.Users.AnyAsync(user => user.Id == userId
            && user.Status == UserStatus.Active, cancellationToken))
        {
            throw new BookingRequestException(403, "Tài khoản không hoạt động.");
        }
    }

    private async Task RequireJoinableAsync(Booking booking, CancellationToken cancellationToken)
    {
        if (booking.Status != BookingStatus.Confirmed
            || booking.OpenPlayClosedAt.HasValue
            || !booking.JoinDeadline.HasValue
            || booking.JoinDeadline.Value <= LocalNow)
        {
            throw new BookingRequestException(409, "Buổi chơi chưa được xác nhận hoặc đã hết hạn đăng ký.");
        }
        var window = await GetStartEndAsync(booking.Id, cancellationToken);
        if (window.Start <= LocalNow)
        {
            throw new BookingRequestException(409, "Buổi chơi đã bắt đầu.");
        }
        if (!booking.MaxPlayers.HasValue
            || await JoinedCountAsync(booking, cancellationToken) >= booking.MaxPlayers.Value)
        {
            throw new BookingRequestException(409, "Buổi chơi đã đủ người.");
        }
    }

    private async Task<int> JoinedCountAsync(Booking booking, CancellationToken cancellationToken) =>
        await context.BookingParticipants.CountAsync(participant => participant.BookingId == booking.Id &&
            participant.Status == Joined, cancellationToken) + (booking.OpenPlayExistingGroupSize ?? 1) - 1;

    private async Task<(DateTime Start, DateTime End)> GetStartEndAsync(
        int bookingId,
        CancellationToken cancellationToken)
    {
        var slots = await (from detail in context.BookingDetails.AsNoTracking()
                           join slot in context.TimeSlots.AsNoTracking() on detail.TimeSlotId equals slot.Id
                           where detail.BookingId == bookingId
                           select new
                           {
                               detail.Date,
                               slot.StartTime,
                               slot.EndTime
                           }).ToListAsync(cancellationToken);
        if (slots.Count == 0)
        {
            throw new BookingRequestException(409, "Buổi chơi chưa có khung giờ hợp lệ.");
        }
        var start = slots.Min(slot => slot.Date.Date + slot.StartTime);
        var end = slots.Max(slot => slot.Date.Date + slot.EndTime);
        if (end <= start)
        {
            throw new BookingRequestException(409, "Khung giờ buổi chơi không hợp lệ.");
        }
        return (start, end);
    }

    private async Task<IReadOnlyList<OpenPlaySessionDto>> BuildSessionsAsync(
        IReadOnlyList<Booking> bookings, int? currentUserId, CancellationToken cancellationToken)
    {
        if (bookings.Count == 0)
        {
            return [];
        }
        var ids = bookings.Select(booking => booking.Id).ToArray();
        var slots = await (from detail in context.BookingDetails.AsNoTracking()
                           join time in context.TimeSlots.AsNoTracking() on detail.TimeSlotId equals time.Id
                           join court in context.Courts.AsNoTracking() on detail.CourtId equals court.Id
                           join venue in context.Venues.AsNoTracking() on court.VenueId equals venue.Id
                           join sport in context.Sports.AsNoTracking() on court.SportId equals sport.Id
                           where ids.Contains(detail.BookingId)
                           select new SessionSlot(
                               detail.BookingId,
                               detail.Date,
                               time.StartTime,
                               time.EndTime,
                               detail.Price,
                               court.Id,
                               court.Name,
                               sport.Id,
                               sport.Name,
                               sport.IconUrl,
                               venue.Id,
                               venue.Name,
                               venue.Address,
                               venue.Ward,
                               venue.District,
                               venue.City,
                               venue.ImageUrl,
                               venue.Latitude,
                               venue.Longitude))
            .ToListAsync(cancellationToken);
        var counts = await context.BookingParticipants.AsNoTracking().Where(participant =>
                ids.Contains(participant.BookingId) && participant.Status == Joined)
            .GroupBy(participant => participant.BookingId)
            .Select(group => new
            {
                Id = group.Key,
                Count = group.Count()
            }).ToDictionaryAsync(row => row.Id, row => row.Count, cancellationToken);
        var currentGroupSizes = currentUserId.HasValue
            ? await context.BookingParticipants
                .AsNoTracking()
                .Where(participant =>
                    ids.Contains(participant.BookingId) && participant.Status == Joined
                    && (participant.UserId == currentUserId
                        || participant.UserId == null
                        && (participant.OpenPlayGroupLeaderId == currentUserId
                            || participant.OpenPlayGroupLeaderId == null
                            && participant.Booking.OpenPlayExistingGroupSize == null
                            && participant.AddedByUserId == currentUserId)))
                .GroupBy(participant => participant.BookingId)
                .Select(group => new
                {
                    Id = group.Key,
                    Count = group.Count()
                })
                .ToDictionaryAsync(row => row.Id, row => row.Count, cancellationToken)
            : new Dictionary<int, int>();
        var current = currentUserId.HasValue
            ? await context.BookingParticipants
                .AsNoTracking()
                .Where(participant =>
                    ids.Contains(participant.BookingId) && participant.UserId == currentUserId)
                .ToDictionaryAsync(
                    participant => participant.BookingId,
                    participant => participant.Status,
                    cancellationToken)
            : new Dictionary<int, string>();
        var now = LocalNow;
        return bookings
            .Select(booking =>
        {
            var bookingSlots = slots
                .Where(slot => slot.BookingId == booking.Id)
                .OrderBy(slot => slot.Date)
                .ThenBy(slot => slot.Start)
                .ToList();
            if (bookingSlots.Count == 0
                || !booking.MaxPlayers.HasValue
                || !booking.MinPlayers.HasValue
                || !booking.JoinDeadline.HasValue)
            {
                return null;
            }
            var first = bookingSlots[0];
            var count = counts.GetValueOrDefault(booking.Id) + (booking.OpenPlayExistingGroupSize ?? 1) - 1;
            var available = Math.Max(0, booking.MaxPlayers.Value - count);
            var startAt = bookingSlots.Min(slot => slot.Date.Date + slot.Start);
            var endAt = bookingSlots.Max(slot => slot.Date.Date + slot.End);
            var effectiveStatus = booking.OpenPlayClosedAt.HasValue ? "CLOSED"
                : booking.Status == BookingStatus.Cancelled ? "CANCELLED"
                : booking.Status == BookingStatus.Completed || endAt <= now ? "ENDED"
                : booking.Status != BookingStatus.Confirmed ? "UNAVAILABLE"
                : booking.JoinDeadline <= now || startAt <= now ? "EXPIRED"
                : available == 0 ? "FULL" : "OPEN";
            var registrationStatus = effectiveStatus is "FULL" or "OPEN" ? effectiveStatus : "CLOSED";
            var participationStatus = current.GetValueOrDefault(booking.Id);
            var leaveCheck = currentUserId.HasValue
                ? OpenPlayRules.EvaluateParticipantLeave(
                    booking,
                    currentUserId.Value,
                    participationStatus == Joined,
                    startAt,
                    now)
                : new LeaveEligibility(false, null, null);
            return new OpenPlaySessionDto
            {
                Id = booking.Id,
                BookingCode = booking.BookingCode ?? string.Empty,
                BookingStatus = booking.Status.ToString().ToUpperInvariant(),
                RegistrationStatus = registrationStatus,
                Title = booking.OpenPlayTitle ?? booking.Note ?? "Buổi Open Play",
                EffectiveStatus = effectiveStatus,
                ExistingGroupSize = booking.OpenPlayExistingGroupSize,
                FeePerPersonVnd = booking.OpenPlayFeePerPersonVnd,
                ClosedAt = booking.OpenPlayClosedAt,
                ClosedReason = booking.OpenPlayClosedReason,
                Description = booking.OpenPlayDescription ?? (booking.OpenPlayExistingGroupSize.HasValue ? null : booking.Note),
                Level = booking.OpenPlayLevel ?? "Mọi trình độ",
                StartsAt = startAt,
                EndsAt = endAt,
                JoinDeadline = booking.JoinDeadline.Value,
                MinPlayers = booking.MinPlayers.Value,
                MaxPlayers = booking.MaxPlayers.Value,
                ParticipantCount = count,
                AvailableSlots = available,
                MinimumReached = count >= booking.MinPlayers.Value,
                CurrentUserGroupSize = currentGroupSizes.GetValueOrDefault(booking.Id),
                CurrentUserParticipationStatus = participationStatus,
                CurrentUserCanLeave = leaveCheck.CanLeave,
                LeaveBlockedReason = participationStatus == Joined && !leaveCheck.CanLeave ? leaveCheck.Reason : null,
                RefundStatus = booking.RefundStatus,
                CancellationReason = booking.CancellationReason,
                CancelReasonText = booking.CancelReasonText,
                TotalAmount = booking.TotalAmount,
                EstimatedAmountPerPlayer = decimal.Round(booking.TotalAmount / booking.MaxPlayers.Value, 2),
                Host = new(
                    booking.UserId ?? 0,
                    DisplayName(booking.User?.Profile?.FullName, booking.User?.Username),
                    booking.User?.Profile?.AvatarUrl),
                Sport = new(first.SportId, first.SportName, first.SportIcon),
                Court = new(first.CourtId, first.CourtName),
                Venue = new(
                    first.VenueId,
                    first.VenueName,
                    first.VenueAddress,
                    first.VenueWard,
                    first.VenueDistrict,
                    first.VenueCity,
                    first.VenueImage,
                    first.VenueLatitude,
                    first.VenueLongitude)
            };
        })
            .Where(session => session != null)
            .Select(session => session!)
            .ToList();
    }

    private static OpenPlayParticipantDto ToPublicParticipant(BookingParticipant participant, int hostId) =>
        new(participant.Id, participant.UserId.HasValue ? "REGISTERED" : "GUEST",
            participant.UserId.HasValue
                ? DisplayName(participant.User?.Profile?.FullName, participant.User?.Username)
                : participant.GuestName ?? string.Empty,
            participant.User?.Profile?.AvatarUrl, participant.Status, participant.UserId == hostId, participant.UserId);

    private static OpenPlaySessionDto CopyWithParticipants(
        OpenPlaySessionDto source,
        IReadOnlyList<OpenPlayParticipantDto> participants,
        OpenPlayEditOptions? editOptions) =>
        new()
        {
            Id = source.Id,
            BookingCode = source.BookingCode,
            BookingStatus = source.BookingStatus,
            RegistrationStatus = source.RegistrationStatus,
            EffectiveStatus = source.EffectiveStatus,
            FeePerPersonVnd = source.FeePerPersonVnd,
            ExistingGroupSize = source.ExistingGroupSize,
            ClosedAt = source.ClosedAt,
            ClosedReason = source.ClosedReason,
            Title = source.Title,
            Description = source.Description,
            Level = source.Level,
            StartsAt = source.StartsAt,
            EndsAt = source.EndsAt,
            JoinDeadline = source.JoinDeadline,
            MinPlayers = source.MinPlayers,
            MaxPlayers = source.MaxPlayers,
            ParticipantCount = source.ParticipantCount,
            AvailableSlots = source.AvailableSlots,
            CurrentUserGroupSize = source.CurrentUserGroupSize,
            MinimumReached = source.MinimumReached,
            CurrentUserParticipationStatus = source.CurrentUserParticipationStatus,
            CurrentUserCanLeave = source.CurrentUserCanLeave,
            LeaveBlockedReason = source.LeaveBlockedReason,
            RefundStatus = source.RefundStatus,
            CancellationReason = source.CancellationReason,
            CancelReasonText = source.CancelReasonText,
            TotalAmount = source.TotalAmount,
            EstimatedAmountPerPlayer = source.EstimatedAmountPerPlayer,
            Host = source.Host,
            Sport = source.Sport,
            Court = source.Court,
            Venue = source.Venue,
            Participants = participants,
            EditOptions = editOptions
        };

    private static string DisplayName(string? fullName, string? username) =>
        string.IsNullOrWhiteSpace(fullName) ? username ?? string.Empty : fullName.Trim();

    private static string NormalizeName(string? value) =>
        string.Join(' ', (value ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    private static string CompanionName(string representativeName, int index)
    {
        var name = $"{representativeName} (đi cùng)";
        return name.Length <= 150 ? name : name[..150];
    }

    private sealed record SessionSlot(
        int BookingId,
        DateTime Date,
        TimeSpan Start,
        TimeSpan End,
        decimal Price,
        int CourtId,
        string CourtName,
        int SportId,
        string SportName,
        string? SportIcon,
        int VenueId,
        string VenueName,
        string VenueAddress,
        string? VenueWard,
        string? VenueDistrict,
        string? VenueCity,
        string? VenueImage,
        decimal? VenueLatitude,
        decimal? VenueLongitude);
}
