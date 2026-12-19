using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs.Booking;
using SportHub.API.DTOs.OpenPlay;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed class BookingRequestException(
    int statusCode,
    string message,
    decimal? currentTotal = null,
    int? pendingBookingId = null,
    string? code = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public decimal? CurrentTotal { get; } = currentTotal;
    public int? PendingBookingId { get; } = pendingBookingId;
    public string? Code { get; } = code;
}

public record PrivateBookingResult(CourtBookingReceipt Receipt, bool Replayed);
public sealed record OpenPlayBookingOptions(
    string Title,
    string Level,
    int MinPlayers,
    int MaxPlayers,
    DateTime JoinDeadline,
    int InitialPlayers = 1,
    IReadOnlyList<AddOpenPlayGuestRequest>? Guests = null);

public class PrivateBookingWriter(
    AppDbContext context,
    CourtUsageReader usage,
    CourtBookingStore store,
    PendingBookingPolicy? pendingPolicy = null)
{
    private static readonly SemaphoreSlim[] CourtGates = Enumerable.Range(0, 256)
        .Select(index => new SemaphoreSlim(1, 1))
        .ToArray();
    private static readonly SemaphoreSlim[] UserGates = Enumerable.Range(0, 256)
        .Select(index => new SemaphoreSlim(1, 1))
        .ToArray();
    private readonly PendingBookingPolicy policy = pendingPolicy ?? PendingBookingPolicy.Default;

    public static Task<SportHub.API.Entities.Booking?> FindPersonalHoldAsync(
        AppDbContext context,
        int userId,
        DateTime now) =>
        context.Bookings.AsNoTracking().Where(booking => booking.UserId == userId
            && (booking.CreatedByUserId == null || booking.CreatedByUserId == booking.UserId)
            && booking.Status == BookingStatus.Pending && booking.HoldExpiresAtUtc > now
            && !booking.Payments.Any(payment => payment.Status == PaymentStatus.Success))
            .OrderByDescending(booking => booking.Id).FirstOrDefaultAsync();

    public async Task<int?> CurrentPersonalHoldAsync(int userId) =>
        (await FindPersonalHoldAsync(context, userId, policy.UtcNow))?.Id;

    public async Task<BookingQuote> QuoteAsync(int userId, CreateBookingRequest request)
    {
        await ValidateAsync(userId, request);
        var slots = await ReadSlotsAsync(request);
        return await BookingVoucherPricing.QuoteAsync(
            context,
            slots.Sum(slot => slot.Price),
            request.VoucherCode,
            userId);
    }

    public async Task<BookingQuote> QuoteForGuestAsync(string? guestPhone, CreateBookingRequest request)
    {
        ValidateRequestOnly(request);
        var normalizedPhone = ContactPhone.Normalize(guestPhone);
        if (normalizedPhone == null)
        {
            throw new BookingRequestException(400, "Số điện thoại khách vãng lai không hợp lệ.");
        }
        var slots = await ReadSlotsAsync(request);
        return await BookingVoucherPricing.QuoteAsync(
            context,
            slots.Sum(slot => slot.Price),
            request.VoucherCode,
            null,
            null,
            normalizedPhone);
    }

    public async Task<PrivateBookingResult> CreateForGuestAsync(
        string? guestName,
        string? guestPhone,
        CreateBookingRequest request,
        int createdByUserId)
    {
        ValidateRequestOnly(request);
        if (!await context.Users.AnyAsync(user => user.Id == createdByUserId && user.Status == UserStatus.Active))
        {
            throw new BookingRequestException(403, "Tai khoan lap phieu khong hoat dong.");
        }
        var trimmedName = guestName?.Trim() ?? string.Empty;
        if (trimmedName.Length is < 2 or > 150)
        {
            throw new BookingRequestException(400, "Họ tên khách vãng lai phải từ 2 đến 150 ký tự.");
        }
        var normalizedPhone = ContactPhone.Normalize(guestPhone);
        if (normalizedPhone == null)
        {
            throw new BookingRequestException(400, "Số điện thoại khách vãng lai không hợp lệ.");
        }
        var voucherCode = BookingVoucherPricing.Normalize(request.VoucherCode);
        var gate = context.Database.IsRelational() ? null : CourtGates[request.CourtId % CourtGates.Length];
        if (gate != null)
        {
            await gate.WaitAsync();
        }
        try
        {
            await using var transaction = await CourtWriteLock.BeginAsync(
                context,
                request.CourtId,
                createdByUserId,
                lockSport: true);
            var code = "SH" + request.RequestId.ToString("N");
            var existing = await store.FindAsync(code);
            if (existing != null)
            {
                if (existing.UserId != null || existing.CreatedByUserId != createdByUserId
                    || !string.Equals(existing.GuestName, trimmedName, StringComparison.Ordinal)
                    || !string.Equals(existing.GuestPhone, normalizedPhone, StringComparison.Ordinal)
                    || existing.CourtId != request.CourtId || existing.Date != request.Date
                    || existing.Note != request.Note || existing.RequestVoucherCode != voucherCode
                    || (request.ExpectedTotal.HasValue && existing.RequestTotalAmount != request.ExpectedTotal)
                    || !existing.Slots.Order().SequenceEqual(request.TimeSlotIds.Order())
                    || !string.Equals(existing.BookingType, "PRIVATE", StringComparison.OrdinalIgnoreCase))
                {
                    throw new BookingRequestException(409, "Ma yeu cau da duoc dung cho noi dung khac.");
                }
                return new(existing.Receipt, true);
            }

            var slots = await ReadSlotsAsync(request);
            var quote = await BookingVoucherPricing.QuoteAsync(
                context,
                slots.Sum(slot => slot.Price),
                voucherCode,
                null,
                null,
                normalizedPhone);
            if (request.ExpectedTotal.HasValue && quote.TotalAmount != request.ExpectedTotal)
            {
                throw new BookingRequestException(
                    409,
                    "Gia da thay doi. Hay tai lai va xac nhan gia moi.",
                    quote.TotalAmount);
            }
            var receipt = await store.CreateForGuestAsync(
                trimmedName,
                normalizedPhone,
                createdByUserId,
                request.CourtId,
                request.Date,
                code,
                request.Note,
                slots,
                quote);
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
            return new(receipt, false);
        }
        finally
        {
            gate?.Release();
        }
    }

    private async Task ValidateAsync(int userId, CreateBookingRequest request)
    {
        if (!await context.Users.AnyAsync(user => user.Id == userId && user.Status == UserStatus.Active))
        {
            throw new BookingRequestException(403, "Tai khoan khong hoat dong.");
        }
        ValidateRequestOnly(request);
    }

    private static void ValidateRequestOnly(CreateBookingRequest request)
    {
        if (request.CourtId <= 0 || request.Date.TimeOfDay != TimeSpan.Zero || request.Date.Year >= 9999
            || request.RequestId == Guid.Empty
            || request.TimeSlotIds == null
            || request.TimeSlotIds.Count is < 1 or > 24
            || request.TimeSlotIds.Any(id => id <= 0)
            || request.TimeSlotIds
                .Distinct()
                .Count() != request.TimeSlotIds.Count
            || request.Note?.Length > 500
            || request.ExpectedTotal is < 0 or > 9999999999.99m)
        {
            throw new BookingRequestException(400, "Ngay, khung gio, ghi chu hoac ma yeu cau khong hop le.");
        }
    }

    private async Task<List<SportHub.API.DTOs.CourtBaseSlotDto>> ReadSlotsAsync(CreateBookingRequest request)
    {
        var baseSlots = await CourtPricing.GetSlotsAsync(context, request.CourtId, request.Date);
        if (baseSlots == null)
        {
            throw new BookingRequestException(404, "Khong tim thay san hoat dong.");
        }
        var configuredSlots = await context.TimeSlots
            .Where(slot => request.TimeSlotIds.Contains(slot.Id))
            .OrderBy(slot => slot.StartTime)
            .ThenBy(slot => slot.EndTime)
            .ToListAsync();
        if (configuredSlots.Count != request.TimeSlotIds.Count || configuredSlots.Any(slot => slot.Status != "ACTIVE"
            || slot.StartTime < TimeSpan.Zero || slot.StartTime >= slot.EndTime || slot.EndTime > TimeSpan.FromDays(1)))
        {
            throw new BookingRequestException(409, "Khung gio khong hoat dong hoac co khoang thoi gian khong hop le.");
        }
        if (configuredSlots
            .Skip(1)
            .Where((
            slot,
            index) => slot.StartTime < configuredSlots[index].EndTime)
            .Any())
        {
            throw new BookingRequestException(409, "Cac khung gio duoc chon khong duoc chong lan. Co the chon cac khung gio lien nhau.");
        }
        var slots = baseSlots
            .Where(slot => request.TimeSlotIds.Contains(slot.TimeSlotId))
            .OrderBy(slot => slot.StartTime)
            .ToList();
        if (slots.Count != request.TimeSlotIds.Count
            || slots.Any(slot => request.Date + slot.StartTime <= VenueClock.ToVenueLocal(policy.UtcNow)))
        {
            throw new BookingRequestException(409, "Khung gio khong con hop le hoac da qua.");
        }
        var occupancy = await usage.ReadAsync(request.CourtId, request.Date, request.Date.AddDays(1));
        if (!occupancy.IsKnown)
        {
            throw new BookingRequestException(503, CourtUsageReader.UnavailableMessage);
        }
        if (slots.Any(slot => occupancy.Reservations.Any(reservation => request.Date + slot.StartTime < reservation.End
            && request.Date + slot.EndTime > reservation.Start)))
        {
            throw new BookingRequestException(409, "San da co Booking/Match trong khung gio nay.");
        }
        if (slots.Any(slot => slot.Price < 0))
        {
            throw new BookingRequestException(409, "Gia san khong hop le.");
        }
        return slots;
    }

    public async Task<PrivateBookingResult> CreateAsync(
        int userId,
        CreateBookingRequest request,
        int? createdByUserId = null,
        OpenPlayBookingOptions? openPlay = null)
    {
        if (openPlay != null)
        {
            openPlay = openPlay with
            {
                Title = openPlay.Title?.Trim() ?? string.Empty,
                Level = openPlay.Level?.Trim() ?? string.Empty,
                Guests = NormalizeOpenPlayGuests(openPlay.Guests)
            };
        }
        await ValidateAsync(userId, request);
        if (createdByUserId.HasValue
            && !await context.Users.AnyAsync(user => user.Id == createdByUserId
            && user.Status == UserStatus.Active))
        {
            throw new BookingRequestException(403, "Tai khoan lap phieu khong hoat dong.");
        }
        var requestedPhone = request.Phone == null ? null : ContactPhone.Normalize(request.Phone);
        if (request.Phone != null && requestedPhone == null)
        {
            throw new BookingRequestException(400, "Số điện thoại không hợp lệ");
        }
        var voucherCode = BookingVoucherPricing.Normalize(request.VoucherCode);
        var personal = !createdByUserId.HasValue || createdByUserId.Value == userId;
        var userGate = !context.Database.IsRelational() ? UserGates[userId % UserGates.Length] : null;
        var gate = context.Database.IsRelational() ? null : CourtGates[request.CourtId % CourtGates.Length];
        if (userGate != null)
        {
            await userGate.WaitAsync();
        }
        try
        {
            if (gate != null)
            {
                await gate.WaitAsync();
            }
            try
            {
                // Lock the account before the court: requests from different tabs/courts
                // must observe the hold committed by the preceding request, on any API instance.
                await using var transaction = await CourtWriteLock.BeginAsync(
                    context,
                    request.CourtId,
                    userId,
                    lockSport: true);
                var code = "SH" + request.RequestId.ToString("N");
                var existing = await store.FindAsync(code);
                if (existing != null)
                {
                    if (existing.UserId != userId
                        || (existing.CreatedByUserId ?? existing.UserId) != (createdByUserId ?? userId)
                        || existing.CourtId != request.CourtId
                        || existing.Date != request.Date
                        || existing.Note != request.Note
                        || existing.RequestVoucherCode != voucherCode
                        || (request.ExpectedTotal.HasValue && existing.RequestTotalAmount != request.ExpectedTotal)
                        || !existing.Slots.Order().SequenceEqual(request.TimeSlotIds.Order())
                        || (openPlay != null) != string.Equals(
                            existing.BookingType,
                            "OPEN_PLAY",
                            StringComparison.OrdinalIgnoreCase)
                        || openPlay != null
                            && (existing.OpenPlayTitle != openPlay.Title
                            || existing.OpenPlayLevel != openPlay.Level
                            || existing.MinPlayers != openPlay.MinPlayers
                            || existing.MaxPlayers != openPlay.MaxPlayers
                            || existing.JoinDeadline != openPlay.JoinDeadline
                            || existing.InitialPlayers != openPlay.InitialPlayers
                            || !SameOpenPlayGuests(existing.OpenPlayGuests, openPlay.Guests))
                        || request.Phone != null && requestedPhone != existing.Receipt.ContactPhone)
                    {
                        throw new BookingRequestException(409, "Ma yeu cau da duoc dung cho noi dung khac.");
                    }
                    return new(existing.Receipt, true);
                }
                if (personal && await CurrentPersonalHoldAsync(userId) is int pendingId)
                {
                    throw new BookingRequestException(
                        409,
                        "Bạn có đơn đang chờ thanh toán. Vui lòng tiếp tục đơn hiện tại.",
                        pendingBookingId: pendingId);
                }
                var profilePhone = request.Phone == null
                    ? await context.UserProfiles
                        .AsNoTracking()
                        .Where(profile => profile.UserId == userId)
                        .Select(profile => profile.Phone)
                        .SingleOrDefaultAsync()
                    : null;
                var contactPhone = request.Phone == null ? ContactPhone.Normalize(profilePhone) : requestedPhone;
                if (personal && contactPhone == null)
                {
                    throw new BookingRequestException(400, string.IsNullOrWhiteSpace(profilePhone) ? "Vui lòng nhập số điện thoại" : "Số điện thoại không hợp lệ");
                }
                var slots = await ReadSlotsAsync(request);
                var quote = await BookingVoucherPricing.QuoteAsync(
                    context,
                    slots.Sum(slot => slot.Price),
                    voucherCode,
                    userId);
                if (request.ExpectedTotal.HasValue && quote.TotalAmount != request.ExpectedTotal)
                {
                    throw new BookingRequestException(
                        409,
                        "Gia da thay doi. Hay tai lai va xac nhan gia moi.",
                        quote.TotalAmount);
                }
                if (openPlay != null)
                {
                    var court = await context.Courts
                        .AsNoTracking()
                        .Where(item => item.Id == request.CourtId)
                        .Select(item => new
                        {
                            item.Status,
                            item.Capacity,
                            item.OpenPlayEnabled,
                            item.OpenPlayMaxCapacity,
                            SportStatus = item.Sport!.Status
                        })
                        .SingleOrDefaultAsync();
                    if (court == null || court.Status != "AVAILABLE" || court.SportStatus != "ACTIVE")
                    {
                        throw new BookingRequestException(409, "Sân hoặc môn thể thao hiện không hoạt động.");
                    }
                    if (!court.OpenPlayEnabled)
                    {
                        throw new BookingRequestException(409, "Sân đã tắt mở kèo mới.");
                    }
                    var firstStart = request.Date + slots.Min(slot => slot.StartTime);
                    var now = VenueClock.ToVenueLocal(policy.UtcNow);
                    if (string.IsNullOrWhiteSpace(openPlay.Title) || openPlay.Title.Trim().Length is < 3 or > 100
                        || string.IsNullOrWhiteSpace(openPlay.Level) || openPlay.Level.Trim().Length > 30
                        || openPlay.Level is not ("Mới bắt đầu" or "Trung bình" or "Khá" or "Mọi trình độ")
                        || openPlay.MinPlayers < 2
                        || openPlay.MaxPlayers < openPlay.MinPlayers
                        || openPlay.MaxPlayers > court.OpenPlayMaxCapacity
                        || court.Capacity is > 0 && openPlay.MaxPlayers > court.Capacity
                        || openPlay.InitialPlayers < 1
                        || openPlay.InitialPlayers > openPlay.MaxPlayers
                        || openPlay.Guests!.Count > openPlay.InitialPlayers - 1)
                    {
                        throw new BookingRequestException(400, "Thông tin Open Play hoặc sức chứa không hợp lệ.");
                    }
                    OpenPlayDeadlinePolicy.Validate(openPlay.JoinDeadline, firstStart, now);
                }
                var receipt = (createdByUserId, openPlay) switch
                {
                    (int creatorId, OpenPlayBookingOptions options) => await store.CreateOpenPlayForCustomerAsync(
                        userId,
                        creatorId,
                        request.CourtId,
                        request.Date,
                        code,
                        request.Note,
                        slots,
                        quote,
                        contactPhone,
                        options),
                    (null, OpenPlayBookingOptions options) => await store.CreateOpenPlayAsync(
                        userId,
                        request.CourtId,
                        request.Date,
                        code,
                        request.Note,
                        slots,
                        quote,
                        contactPhone,
                        options),
                    (int creatorId, null) => await store.CreateForCustomerAsync(userId, creatorId, request.CourtId,
                        request.Date, code, request.Note, slots, quote, contactPhone),
                    _ => await store.CreateAsync(
                        userId,
                        request.CourtId,
                        request.Date,
                        code,
                        request.Note,
                        slots,
                        quote,
                        contactPhone)
                };
                if (transaction != null)
                {
                    await transaction.CommitAsync();
                }
                return new(receipt, false);
            }
            finally
            {
                gate?.Release();
            }
        }
        finally
        {
            userGate?.Release();
        }
    }

    private static IReadOnlyList<AddOpenPlayGuestRequest> NormalizeOpenPlayGuests(
        IReadOnlyList<AddOpenPlayGuestRequest>? guests)
    {
        var normalized = new List<AddOpenPlayGuestRequest>();
        foreach (var guest in guests ?? [])
        {
            var name = string.Join(' ', (guest.GuestName ?? string.Empty).Split(
                (char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();
            var phone = ContactPhone.Normalize(guest.GuestPhone);
            if (name.Length is < 2 or > 150 || phone == null)
            {
                throw new BookingRequestException(400, "Thông tin Guest không hợp lệ.");
            }
            if (normalized.Any(existing => NormalizeGuestName(existing.GuestName) == NormalizeGuestName(name)
                && existing.GuestPhone == phone))
            {
                throw new BookingRequestException(409, "Guest đã được thêm vào danh sách.");
            }
            normalized.Add(new AddOpenPlayGuestRequest
            {
                GuestName = name,
                GuestPhone = phone
            });
        }
        return normalized;
    }

    private static bool SameOpenPlayGuests(
        IReadOnlyList<(string Name, string Phone)> existing,
        IReadOnlyList<AddOpenPlayGuestRequest>? requested)
    {
        var actual = existing
            .Select(guest => (Name: NormalizeGuestName(guest.Name), guest.Phone))
            .OrderBy(guest => guest.Name, StringComparer.Ordinal)
            .ThenBy(guest => guest.Phone, StringComparer.Ordinal)
            .ToList();
        var expected = (requested ?? [])
            .Select(guest => (Name: NormalizeGuestName(guest.GuestName), Phone: guest.GuestPhone))
            .OrderBy(guest => guest.Name, StringComparer.Ordinal)
            .ThenBy(guest => guest.Phone, StringComparer.Ordinal)
            .ToList();
        return actual.SequenceEqual(expected);
    }

    private static string NormalizeGuestName(string name) =>
        string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim().ToUpperInvariant();
}

