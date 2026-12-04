using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs.OpenPlay;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed class OpenPlayService(AppDbContext context, TimeProvider timeProvider)
{
    private const string OpenPlayType = "OPEN_PLAY";
    private const string Joined = "JOINED";
    private const string Left = "LEFT";

    private DateTime LocalNow => DateTime.SpecifyKind(timeProvider.GetUtcNow().UtcDateTime.AddHours(7), DateTimeKind.Unspecified);

    public async Task<OpenPlayPage> ListAsync(OpenPlayQuery request, int? currentUserId, CancellationToken cancellationToken)
    {
        if (request.Page < 1 || request.PageSize is < 1 or > 100
            || request.SportId is <= 0 || request.VenueId is <= 0 || request.CourtId is <= 0
            || request.DateFrom.HasValue && request.DateTo.HasValue && request.DateTo < request.DateFrom
            || request.Keyword?.Trim().Length > 100)
            throw new BookingRequestException(400, "Bộ lọc Open Play không hợp lệ.");

        var query = context.Bookings.AsNoTracking().Where(booking =>
            booking.BookingType == OpenPlayType && booking.Status == BookingStatus.Confirmed);
        if (request.DateFrom.HasValue)
            query = query.Where(booking => booking.BookingDate >= request.DateFrom.Value.ToDateTime(TimeOnly.MinValue));
        if (request.DateTo.HasValue)
            query = query.Where(booking => booking.BookingDate < request.DateTo.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));
        if (request.CourtId.HasValue)
            query = query.Where(booking => booking.BookingDetails.Any(detail => detail.CourtId == request.CourtId.Value));
        if (request.SportId.HasValue)
            query = query.Where(booking => booking.BookingDetails.Any(detail => context.Courts
                .Any(court => court.Id == detail.CourtId && court.SportId == request.SportId.Value)));
        if (request.VenueId.HasValue)
            query = query.Where(booking => booking.BookingDetails.Any(detail => context.Courts
                .Any(court => court.Id == detail.CourtId && court.VenueId == request.VenueId.Value)));
        if (request.OnlyAvailable)
            query = query.Where(booking => booking.MaxPlayers.HasValue
                && context.BookingParticipants.Count(participant => participant.BookingId == booking.Id && participant.Status == Joined) < booking.MaxPlayers.Value);
        if (request.JoinedOnly)
            query = currentUserId.HasValue
                ? query.Where(booking => context.BookingParticipants.Any(participant =>
                    participant.BookingId == booking.Id && participant.UserId == currentUserId && participant.Status == Joined))
                : query.Where(_ => false);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(booking =>
                (booking.OpenPlayTitle != null && booking.OpenPlayTitle.Contains(keyword))
                || (booking.Note != null && booking.Note.Contains(keyword))
                || booking.User.Username.Contains(keyword)
                || (booking.User.Profile != null && booking.User.Profile.FullName != null
                    && booking.User.Profile.FullName.Contains(keyword))
                || booking.BookingDetails.Any(detail => context.Courts.Any(court => court.Id == detail.CourtId
                    && (court.Name.Contains(keyword) || context.Venues.Any(venue => venue.Id == court.VenueId && venue.Name.Contains(keyword))))));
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

    public async Task<OpenPlaySessionDto> GetAsync(int bookingId, int? currentUserId, CancellationToken cancellationToken)
    {
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: true, cancellationToken);
        var result = (await BuildSessionsAsync([booking], currentUserId, cancellationToken)).SingleOrDefault();
        if (result == null) throw new BookingRequestException(404, "Không tìm thấy buổi Open Play.");
        var participants = await context.BookingParticipants.AsNoTracking()
            .Where(participant => participant.BookingId == bookingId && participant.Status == Joined)
            .Include(participant => participant.User).ThenInclude(user => user!.Profile)
            .OrderBy(participant => participant.JoinedAt).ThenBy(participant => participant.Id)
            .ToListAsync(cancellationToken);
        return CopyWithParticipants(result, participants.Select(participant => ToPublicParticipant(participant, booking.UserId)).ToList());
    }

    public async Task<IReadOnlyList<ManagedOpenPlayParticipantDto>> GetManagedParticipantsAsync(
        int bookingId, ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        await RequireManagedBookingAsync(bookingId, principal, cancellationToken);
        var participants = await context.BookingParticipants.AsNoTracking().Where(participant => participant.BookingId == bookingId)
            .Include(participant => participant.User).ThenInclude(user => user!.Profile)
            .Include(participant => participant.AddedByUser).ThenInclude(user => user!.Profile)
            .OrderByDescending(participant => participant.Status == Joined).ThenBy(participant => participant.JoinedAt)
            .ThenBy(participant => participant.Id).ToListAsync(cancellationToken);
        return participants.Select(participant => new ManagedOpenPlayParticipantDto(
            participant.Id,
            participant.UserId.HasValue ? "REGISTERED" : "GUEST",
            participant.UserId.HasValue
                ? DisplayName(participant.User?.Profile?.FullName, participant.User?.Username)
                : participant.GuestName ?? string.Empty,
            participant.UserId.HasValue ? null : participant.GuestPhone,
            participant.AddedByUser == null ? null : DisplayName(participant.AddedByUser.Profile?.FullName, participant.AddedByUser.Username),
            participant.Status, participant.JoinedAt, participant.LeftAt)).ToList();
    }

    public async Task JoinAsync(int bookingId, int userId, CancellationToken cancellationToken)
    {
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        await RequireActiveUserAsync(userId, cancellationToken);
        await RequireJoinableAsync(booking, cancellationToken);
        var participant = await context.BookingParticipants.SingleOrDefaultAsync(row =>
            row.BookingId == bookingId && row.UserId == userId, cancellationToken);
        if (participant?.Status == Joined) throw new BookingRequestException(409, "Bạn đã tham gia buổi chơi này.");
        var count = await JoinedCountAsync(bookingId, cancellationToken);
        if (count >= booking.MaxPlayers) throw new BookingRequestException(409, "Buổi chơi đã đủ người.");
        var now = LocalNow;
        if (participant == null)
        {
            participant = new BookingParticipant { BookingId = bookingId, UserId = userId };
            context.BookingParticipants.Add(participant);
        }
        participant.Status = Joined;
        participant.JoinedAt = now;
        participant.LeftAt = null;
        participant.GuestName = null;
        participant.GuestPhone = null;
        participant.AddedByUserId = null;
        await context.SaveChangesAsync(cancellationToken);
        await mutation.CommitAsync();
    }

    public async Task LeaveAsync(int bookingId, int userId, CancellationToken cancellationToken)
    {
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        var participant = await context.BookingParticipants.SingleOrDefaultAsync(row =>
            row.BookingId == bookingId && row.UserId == userId && row.Status == Joined, cancellationToken);
        if (participant == null) throw new BookingRequestException(409, "Bạn chưa tham gia buổi chơi này.");
        if (booking.UserId == userId) throw new BookingRequestException(409, "Chủ kèo không thể rời buổi chơi; hãy hủy booking để giải phóng sân.");
        var startAt = await GetStartEndAsync(bookingId, cancellationToken);
        if (booking.Status != BookingStatus.Confirmed || startAt.Start <= LocalNow)
            throw new BookingRequestException(409, "Không thể rời buổi chơi sau khi buổi chơi đã bắt đầu hoặc đóng.");
        participant.Status = Left;
        participant.LeftAt = LocalNow;
        await context.SaveChangesAsync(cancellationToken);
        await mutation.CommitAsync();
    }

    public async Task AddGuestAsync(int bookingId, int actorId, AddOpenPlayGuestRequest request, ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await RequireManagedBookingAsync(bookingId, principal, cancellationToken);
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        await RequireJoinableAsync(booking, cancellationToken);
        await RequireActiveUserAsync(actorId, cancellationToken);
        var name = request.GuestName.Trim();
        var phone = ContactPhone.Normalize(request.GuestPhone);
        if (name.Length is < 2 or > 150 || phone == null)
            throw new BookingRequestException(400, "Họ tên hoặc số điện thoại khách không hợp lệ.");

        var activeGuests = await context.BookingParticipants.Where(participant =>
                participant.BookingId == bookingId && participant.UserId == null && participant.Status == Joined)
            .Select(participant => new { participant.GuestName, participant.GuestPhone }).ToListAsync(cancellationToken);
        if (activeGuests.Any(guest => guest.GuestPhone == phone && NormalizeName(guest.GuestName) == NormalizeName(name)))
            throw new BookingRequestException(409, "Khách này đã được đăng ký trong buổi chơi.");
        if (await JoinedCountAsync(bookingId, cancellationToken) >= booking.MaxPlayers)
            throw new BookingRequestException(409, "Buổi chơi đã đủ người.");

        context.BookingParticipants.Add(new BookingParticipant
        {
            BookingId = bookingId, GuestName = name, GuestPhone = phone, AddedByUserId = actorId,
            Status = Joined, JoinedAt = LocalNow
        });
        await context.SaveChangesAsync(cancellationToken);
        await mutation.CommitAsync();
    }

    public async Task AddRegisteredUserAsync(int bookingId, int actorId, int userId, ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await RequireManagedBookingAsync(bookingId, principal, cancellationToken);
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        await RequireJoinableAsync(booking, cancellationToken);
        await RequireActiveUserAsync(actorId, cancellationToken);
        await RequireActiveUserAsync(userId, cancellationToken);
        var participant = await context.BookingParticipants.SingleOrDefaultAsync(row =>
            row.BookingId == bookingId && row.UserId == userId, cancellationToken);
        if (participant?.Status == Joined) throw new BookingRequestException(409, "Người dùng đã tham gia buổi chơi.");
        if (await JoinedCountAsync(bookingId, cancellationToken) >= booking.MaxPlayers)
            throw new BookingRequestException(409, "Buổi chơi đã đủ người.");
        if (participant == null)
        {
            participant = new BookingParticipant { BookingId = bookingId, UserId = userId };
            context.BookingParticipants.Add(participant);
        }
        participant.Status = Joined;
        participant.JoinedAt = LocalNow;
        participant.LeftAt = null;
        participant.GuestName = null;
        participant.GuestPhone = null;
        participant.AddedByUserId = actorId;
        await context.SaveChangesAsync(cancellationToken);
        await mutation.CommitAsync();
    }

    public async Task RemoveParticipantAsync(int bookingId, int participantId, ClaimsPrincipal principal,
        CancellationToken cancellationToken)
    {
        await RequireManagedBookingAsync(bookingId, principal, cancellationToken);
        await using var mutation = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        var participant = await context.BookingParticipants.SingleOrDefaultAsync(row =>
            row.Id == participantId && row.BookingId == bookingId && row.Status == Joined, cancellationToken);
        if (participant == null) throw new BookingRequestException(404, "Không tìm thấy participant đang tham gia.");
        if (participant.UserId == booking.UserId)
            throw new BookingRequestException(409, "Không thể xóa chủ kèo; hãy hủy booking để giải phóng sân.");
        var startAt = await GetStartEndAsync(bookingId, cancellationToken);
        if (booking.Status != BookingStatus.Confirmed || startAt.Start <= LocalNow)
            throw new BookingRequestException(409, "Không thể xóa participant sau khi buổi chơi đã bắt đầu hoặc đóng.");
        participant.Status = Left;
        participant.LeftAt = LocalNow;
        await context.SaveChangesAsync(cancellationToken);
        await mutation.CommitAsync();
    }

    private async Task RequireManagedBookingAsync(int bookingId, ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        var booking = await FindOpenPlayBookingAsync(bookingId, publicOnly: false, cancellationToken);
        var venueIds = VenueAccess.OperationalVenues(context, principal).Select(venue => venue.Id);
        var courtIds = await context.BookingDetails.AsNoTracking().Where(detail => detail.BookingId == booking.Id)
            .Select(detail => detail.CourtId).Distinct().ToListAsync(cancellationToken);
        var inScope = courtIds.Count > 0 && await context.Courts.AsNoTracking()
            .Where(court => courtIds.Contains(court.Id)).AllAsync(court => venueIds.Contains(court.VenueId), cancellationToken);
        if (!inScope) throw new BookingRequestException(403, "Buổi chơi không thuộc phạm vi cơ sở bạn được quản lý.");
    }

    private async Task<Booking> FindOpenPlayBookingAsync(int bookingId, bool publicOnly, CancellationToken cancellationToken)
    {
        var booking = await context.Bookings.Include(item => item.User).ThenInclude(user => user.Profile)
            .Include(item => item.BookingDetails)
            .SingleOrDefaultAsync(item => item.Id == bookingId && item.BookingType == OpenPlayType
                && (!publicOnly || item.Status == BookingStatus.Confirmed), cancellationToken);
        return booking ?? throw new BookingRequestException(404, "Không tìm thấy buổi Open Play.");
    }

    private async Task RequireActiveUserAsync(int userId, CancellationToken cancellationToken)
    {
        if (!await context.Users.AnyAsync(user => user.Id == userId && user.Status == UserStatus.Active, cancellationToken))
            throw new BookingRequestException(403, "Tài khoản không hoạt động.");
    }

    private async Task RequireJoinableAsync(Booking booking, CancellationToken cancellationToken)
    {
        if (booking.Status != BookingStatus.Confirmed || !booking.JoinDeadline.HasValue
            || booking.JoinDeadline.Value <= LocalNow)
            throw new BookingRequestException(409, "Buổi chơi chưa được xác nhận hoặc đã hết hạn đăng ký.");
        var window = await GetStartEndAsync(booking.Id, cancellationToken);
        if (window.Start <= LocalNow) throw new BookingRequestException(409, "Buổi chơi đã bắt đầu.");
        if (!booking.MaxPlayers.HasValue || await JoinedCountAsync(booking.Id, cancellationToken) >= booking.MaxPlayers.Value)
            throw new BookingRequestException(409, "Buổi chơi đã đủ người.");
    }

    private Task<int> JoinedCountAsync(int bookingId, CancellationToken cancellationToken) =>
        context.BookingParticipants.CountAsync(participant => participant.BookingId == bookingId && participant.Status == Joined, cancellationToken);

    private async Task<(DateTime Start, DateTime End)> GetStartEndAsync(int bookingId, CancellationToken cancellationToken)
    {
        var slots = await (from detail in context.BookingDetails.AsNoTracking()
                           join slot in context.TimeSlots.AsNoTracking() on detail.TimeSlotId equals slot.Id
                           where detail.BookingId == bookingId
                           select new { detail.Date, slot.StartTime, slot.EndTime }).ToListAsync(cancellationToken);
        if (slots.Count == 0) throw new BookingRequestException(409, "Buổi chơi chưa có khung giờ hợp lệ.");
        var start = slots.Min(slot => slot.Date.Date + slot.StartTime);
        var end = slots.Max(slot => slot.Date.Date + slot.EndTime);
        if (end <= start) throw new BookingRequestException(409, "Khung giờ buổi chơi không hợp lệ.");
        return (start, end);
    }

    private async Task<IReadOnlyList<OpenPlaySessionDto>> BuildSessionsAsync(
        IReadOnlyList<Booking> bookings, int? currentUserId, CancellationToken cancellationToken)
    {
        if (bookings.Count == 0) return [];
        var ids = bookings.Select(booking => booking.Id).ToArray();
        var slots = await (from detail in context.BookingDetails.AsNoTracking()
                           join time in context.TimeSlots.AsNoTracking() on detail.TimeSlotId equals time.Id
                           join court in context.Courts.AsNoTracking() on detail.CourtId equals court.Id
                           join venue in context.Venues.AsNoTracking() on court.VenueId equals venue.Id
                           join sport in context.Sports.AsNoTracking() on court.SportId equals sport.Id
                           where ids.Contains(detail.BookingId)
                           select new SessionSlot(detail.BookingId, detail.Date, time.StartTime, time.EndTime, detail.Price,
                               court.Id, court.Name, sport.Id, sport.Name, sport.IconUrl,
                               venue.Id, venue.Name, venue.Address, venue.Ward, venue.District, venue.City, venue.ImageUrl))
            .ToListAsync(cancellationToken);
        var counts = await context.BookingParticipants.AsNoTracking().Where(participant =>
                ids.Contains(participant.BookingId) && participant.Status == Joined)
            .GroupBy(participant => participant.BookingId)
            .Select(group => new { Id = group.Key, Count = group.Count() }).ToDictionaryAsync(row => row.Id, row => row.Count, cancellationToken);
        var current = currentUserId.HasValue
            ? await context.BookingParticipants.AsNoTracking().Where(participant =>
                    ids.Contains(participant.BookingId) && participant.UserId == currentUserId)
                .ToDictionaryAsync(participant => participant.BookingId, participant => participant.Status, cancellationToken)
            : new Dictionary<int, string>();
        var now = LocalNow;
        return bookings.Select(booking =>
        {
            var bookingSlots = slots.Where(slot => slot.BookingId == booking.Id).OrderBy(slot => slot.Date).ThenBy(slot => slot.Start).ToList();
            if (bookingSlots.Count == 0 || !booking.MaxPlayers.HasValue || !booking.MinPlayers.HasValue || !booking.JoinDeadline.HasValue)
                return null;
            var first = bookingSlots[0];
            var count = counts.GetValueOrDefault(booking.Id);
            var available = Math.Max(0, booking.MaxPlayers.Value - count);
            var startAt = bookingSlots.Min(slot => slot.Date.Date + slot.Start);
            var endAt = bookingSlots.Max(slot => slot.Date.Date + slot.End);
            var registrationStatus = available == 0 ? "FULL" : booking.JoinDeadline.Value <= now || startAt <= now ? "CLOSED" : "OPEN";
            return new OpenPlaySessionDto
            {
                Id = booking.Id, BookingCode = booking.BookingCode ?? string.Empty,
                BookingStatus = booking.Status.ToString().ToUpperInvariant(), RegistrationStatus = registrationStatus,
                Title = booking.OpenPlayTitle ?? booking.Note ?? "Buổi Open Play",
                Description = booking.Note, Level = booking.OpenPlayLevel ?? "Mọi trình độ",
                StartsAt = startAt, EndsAt = endAt, JoinDeadline = booking.JoinDeadline.Value,
                MinPlayers = booking.MinPlayers.Value, MaxPlayers = booking.MaxPlayers.Value,
                ParticipantCount = count, AvailableSlots = available, MinimumReached = count >= booking.MinPlayers.Value,
                CurrentUserParticipationStatus = current.GetValueOrDefault(booking.Id),
                TotalAmount = booking.TotalAmount,
                EstimatedAmountPerPlayer = decimal.Round(booking.TotalAmount / booking.MaxPlayers.Value, 2),
                Host = new(booking.UserId, DisplayName(booking.User.Profile?.FullName, booking.User.Username), booking.User.Profile?.AvatarUrl),
                Sport = new(first.SportId, first.SportName, first.SportIcon),
                Court = new(first.CourtId, first.CourtName),
                Venue = new(first.VenueId, first.VenueName, first.VenueAddress, first.VenueWard, first.VenueDistrict, first.VenueCity, first.VenueImage)
            };
        }).Where(session => session != null).Select(session => session!).ToList();
    }

    private static OpenPlayParticipantDto ToPublicParticipant(BookingParticipant participant, int hostId) =>
        new(participant.Id, participant.UserId.HasValue ? "REGISTERED" : "GUEST",
            participant.UserId.HasValue
                ? DisplayName(participant.User?.Profile?.FullName, participant.User?.Username)
                : participant.GuestName ?? string.Empty,
            participant.User?.Profile?.AvatarUrl, participant.Status, participant.UserId == hostId);

    private static OpenPlaySessionDto CopyWithParticipants(OpenPlaySessionDto source, IReadOnlyList<OpenPlayParticipantDto> participants) =>
        new()
        {
            Id = source.Id, BookingCode = source.BookingCode, BookingStatus = source.BookingStatus,
            RegistrationStatus = source.RegistrationStatus, Title = source.Title, Description = source.Description,
            Level = source.Level, StartsAt = source.StartsAt, EndsAt = source.EndsAt, JoinDeadline = source.JoinDeadline,
            MinPlayers = source.MinPlayers, MaxPlayers = source.MaxPlayers, ParticipantCount = source.ParticipantCount,
            AvailableSlots = source.AvailableSlots, MinimumReached = source.MinimumReached,
            CurrentUserParticipationStatus = source.CurrentUserParticipationStatus, TotalAmount = source.TotalAmount,
            EstimatedAmountPerPlayer = source.EstimatedAmountPerPlayer, Host = source.Host, Sport = source.Sport,
            Court = source.Court, Venue = source.Venue, Participants = participants
        };

    private static string DisplayName(string? fullName, string? username) =>
        string.IsNullOrWhiteSpace(fullName) ? username ?? string.Empty : fullName.Trim();

    private static string NormalizeName(string? value) =>
        string.Join(' ', (value ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    private sealed record SessionSlot(
        int BookingId, DateTime Date, TimeSpan Start, TimeSpan End, decimal Price,
        int CourtId, string CourtName, int SportId, string SportName, string? SportIcon,
        int VenueId, string VenueName, string VenueAddress, string? VenueWard, string? VenueDistrict, string? VenueCity, string? VenueImage);
}
