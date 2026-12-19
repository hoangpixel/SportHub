using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed record RecurringPolicy(
    bool Enabled,
    int DiscountOne,
    int DiscountTwo,
    int DiscountThree,
    int MinSessions)
{
    public int MinAdvanceDays => 3;
    public int RecommendedAdvanceDays => 5;
    public int ManagerResponseHours => 48;
    public int CustomerResponseHours => 24;
    public int PaymentHours => 24;
    public int PaymentBeforeFirstSessionHours => 48;
    public DateTime EarliestStartDate { get; init; }
}
public sealed record RecurringSelection(
    int CourtId,
    DateTime StartDate,
    int Months,
    IReadOnlyCollection<int> Weekdays,
    IReadOnlyCollection<int> TimeSlotIds,
    IReadOnlyCollection<DateTime>? ExcludedDates = null,
    IReadOnlyDictionary<DateTime, IReadOnlyCollection<int>>? Replacements = null);
public sealed record RecurringSessionQuote(
    DateTime Date,
    IReadOnlyCollection<int> TimeSlotIds,
    decimal Subtotal,
    decimal Discount,
    decimal Total,
    string? Conflict);
public sealed record RecurringQuote(
    string Revision,
    DateTime EndDate,
    IReadOnlyList<RecurringSessionQuote> Sessions,
    decimal Subtotal,
    int DiscountPercent,
    decimal DiscountAmount,
    decimal TotalAmount,
    int MinSessions,
    bool MeetsMinimum,
    bool CanConfirm);
public sealed record RecurringRequestView(
    int Id,
    string Status,
    int CourtId,
    string CourtName,
    string VenueName,
    string Customer,
    string Contact,
    string? Note,
    RecurringSelection RequestedSelection,
    RecurringQuote RequestedQuote,
    int SuggestedDiscount,
    int OfferVersion,
    RecurringSelection? OfferedSelection,
    RecurringQuote? OfferedQuote,
    string? OfferNote,
    string? RejectionReason,
    DateTime ExpiresAt,
    int? BookingGroupId);
public sealed record RecurringRequestListItem(
    int Id,
    string Status,
    int CourtId,
    string CourtName,
    string VenueName,
    string Customer,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    int OfferVersion,
    decimal RequestedTotalAmount,
    decimal? OfferedTotalAmount,
    int? BookingGroupId)
{
    public DateTime StartDate { get; init; }
    public DateTime EndDate { get; init; }
    public int Months { get; init; }
    public int SessionCount { get; init; }
    public IReadOnlyCollection<int> Weekdays { get; init; } = [];
}
public sealed record RecurringRequestPage(
    IReadOnlyList<RecurringRequestListItem> Items,
    int Total,
    int Skip,
    int Take);
public sealed record BookingGroupSummary(
    int Id,
    int CourtId,
    string CourtName,
    string VenueName,
    string Customer,
    DateTime StartDate,
    DateTime EndDate,
    int Months,
    string Status,
    decimal Subtotal,
    int DiscountPercent,
    decimal DiscountAmount,
    decimal TotalAmount,
    DateTime ExpiresAt,
    int SessionCount)
{
    public DateTime ServerNowUtc { get; init; }
    public DateTime HoldExpiresAtUtc { get; init; }
}
public sealed record BookingGroupDetail(
    BookingGroupSummary Group,
    IReadOnlyList<PrivateBookingHistory> Sessions);

public sealed class RecurringBookingService(
    AppDbContext db,
    CourtUsageReader usage,
    PendingBookingPolicy policy,
    TimeProvider clock)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<RecurringPolicy> PolicyAsync(int courtId, CancellationToken token = default)
    {
        var court = await db.Courts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == courtId, token)
            ?? throw new BookingRequestException(404, "Khong tim thay san.");
        return ReadPolicy(court);
    }

    public async Task<RecurringPolicy> SavePolicyAsync(
        int ownerId,
        int courtId,
        RecurringPolicy input,
        CancellationToken token = default)
    {
        if (input.DiscountOne is < 0 or > 100
            || input.DiscountTwo is < 0 or > 100
            || input.DiscountThree is < 0 or > 100
            || input.MinSessions is < 2 or > 92)
        {
            throw new BookingRequestException(400, "Chinh sach dat san co dinh khong hop le.");
        }
        var court = await db.Courts
            .Include(x => x.Venue)
            .SingleOrDefaultAsync(x => x.Id == courtId, token)
            ?? throw new BookingRequestException(404, "Khong tim thay san.");
        if (court.Venue?.OwnerId != ownerId)
        {
            throw new BookingRequestException(403, "Ban khong quan ly san nay.");
        }
        court.RecurringEnabled = input.Enabled;
        court.RecurringDiscountOne = input.DiscountOne;
        court.RecurringDiscountTwo = input.DiscountTwo;
        court.RecurringDiscountThree = input.DiscountThree;
        court.RecurringMinSessions = input.MinSessions;
        await db.SaveChangesAsync(token);
        return ReadPolicy(court);
    }

    public async Task<RecurringQuote> QuoteAsync(
        RecurringSelection selection,
        int? negotiatedDiscount = null,
        CancellationToken token = default)
    {
        var court = await db.Courts.Include(x => x.Venue).Include(x => x.CourtSchedules)
            .Include(x => x.CourtPrices).ThenInclude(x => x.TimeSlot)
            .SingleOrDefaultAsync(x => x.Id == selection.CourtId, token)
            ?? throw new BookingRequestException(404, "Khong tim thay san.");
        if (!await db.Sports.AnyAsync(sport => sport.Id == court.SportId && sport.Status == "ACTIVE", token))
        {
            throw new BookingRequestException(409, "Môn thể thao đang ngừng hoạt động.");
        }
        if (!court.RecurringEnabled)
        {
            throw new BookingRequestException(409, "San chua mo dat san co dinh.");
        }
        ValidateSelection(selection);
        if (negotiatedDiscount is < 0 or > 100)
        {
            throw new BookingRequestException(400, "Muc giam gia khong hop le.");
        }
        var excluded = selection.ExcludedDates ?? [];
        var replacements = selection.Replacements ?? new Dictionary<DateTime, IReadOnlyCollection<int>>();
        var end = selection.StartDate.Date.AddMonths(selection.Months);
        var scheduledDates = Enumerable.Range(0, (end - selection.StartDate.Date).Days)
            .Select(offset => selection.StartDate.Date.AddDays(offset))
            .Where(date => selection.Weekdays.Contains(DayOfWeekNumber(date))).ToArray();
        if (excluded.Any(date => date != date.Date || !scheduledDates.Contains(date))
            || replacements.Any(item => item.Key != item.Key.Date
                || !scheduledDates.Contains(item.Key)
                || excluded.Contains(item.Key)
                || item.Value.Count == 0
                || item.Value.Any(id => id <= 0)
                || item.Value
                    .Distinct()
                    .Count() != item.Value.Count))
        {
            throw new BookingRequestException(400, "Ngày bỏ hoặc đổi giờ phải thuộc lịch đã chọn; không vừa bỏ và đổi cùng một buổi.");
        }
        var dates = scheduledDates.Where(date => !excluded.Contains(date)).ToArray();
        var sessions = new List<RecurringSessionQuote>();
        foreach (var date in dates)
        {
            var slotIds = replacements.TryGetValue(date, out var replacement) ? replacement : selection.TimeSlotIds;
            var available = CourtPricing.GetSlots(court, date);
            var chosen = available?.Where(x => slotIds.Contains(x.TimeSlotId))
                .OrderBy(x => x.StartTime)
                .ToList() ?? [];
            var conflict = chosen.Count != slotIds.Count ? "Khong du khung gio" : null;
            if (chosen
                .Where((slot, index) => index > 0 && chosen[index - 1].EndTime != slot.StartTime)
                .Any())
            {
                conflict = "Các khung giờ trong buổi phải liền nhau";
            }
            if (conflict == null && chosen.Count > 0)
            {
                var first = date.Date + chosen[0].StartTime;
                var last = date.Date + chosen[^1].EndTime;
                var occupancy = await usage.ReadAsync(court.Id, first, last);
                if (!occupancy.IsKnown)
                {
                    conflict = "Chua xac minh duoc lich san";
                }
                else if (occupancy.Reservations.Any(x => x.Start < last && x.End > first))
                {
                    conflict = "Trung lich";
                }
            }
            var subtotal = chosen.Sum(x => x.Price);
            sessions.Add(new(date, chosen
                .Select(x => x.TimeSlotId)
                .ToArray(), subtotal, 0, subtotal, conflict));
        }
        var minSessions = court.RecurringMinSessions * selection.Months;
        var start = selection.StartDate.Date;
        var meetsMinimum = Enumerable.Range(0, selection.Months).All(month => sessions.Count(session =>
            session.Conflict == null
                && session.Date >= start.AddMonths(month)
                && session.Date < start.AddMonths(month + 1))
            >= court.RecurringMinSessions);
        var discount = meetsMinimum ? negotiatedDiscount ?? DiscountFor(court, selection.Months) : 0;
        var subtotalTotal = sessions.Sum(x => x.Subtotal);
        var discountAmount = Math.Round(subtotalTotal * discount / 100m, 2, MidpointRounding.AwayFromZero);
        var sessionDiscount = sessions.Count == 0 ? 0 : discountAmount / sessions.Count;
        var allocatedDiscount = 0m;
        var priced = sessions
            .Select((x, index) =>
        {
            var amount = index == sessions.Count - 1 ? discountAmount - allocatedDiscount : Math.Round(sessionDiscount, 2);
            allocatedDiscount += amount;
            return x with { Discount = amount, Total = x.Subtotal - amount };
        })
            .ToArray();
        var revision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            selection,
            priced,
            discount
        }, JsonOptions)))).ToLowerInvariant();
        return new(
            revision,
            end,
            priced,
            subtotalTotal,
            discount,
            discountAmount,
            subtotalTotal - discountAmount,
            minSessions,
            meetsMinimum,
            meetsMinimum
                && priced.Length >= 2
                && priced.All(x => x.Conflict == null)
                && subtotalTotal - discountAmount >= 1000);
    }

    public async Task<RecurringRequestView> SubmitAsync(
        int userId,
        RecurringSelection selection,
        string contact,
        string? note,
        CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(contact) || contact.Count(char.IsDigit) < 7)
        {
            throw new BookingRequestException(400, "So lien he khong hop le.");
        }
        await using var courtLock = await CourtWriteLock.BeginAsync(db, selection.CourtId, userId, lockSport: true);
        var court = await db.Courts
            .Include(x => x.Venue)
            .SingleOrDefaultAsync(x => x.Id == selection.CourtId, token)
            ?? throw new BookingRequestException(404, "Khong tim thay san.");
        var quote = await QuoteAsync(selection, null, token);
        if (quote.Sessions.Count == 0)
        {
            throw new BookingRequestException(409, "Hay chon it nhat mot buoi.");
        }
        var now = clock.GetUtcNow().UtcDateTime;
        if (selection.StartDate.Date < now.AddHours(7).Date.AddDays(3))
        {
            throw new BookingRequestException(400, "Vui lòng đặt lịch cố định trước ít nhất 3 ngày; khuyến nghị trước 5 ngày để có thời gian trao đổi.");
        }
        var responseDeadline = await DeadlineAsync(quote, 48, token);
        var request = new RecurringBookingRequest
        {
            UserId = userId,
            CourtId = court.Id,
            Contact = contact.Trim(),
            CustomerNote = note?.Trim(),
            RequestedSelection = JsonSerializer.Serialize(selection, JsonOptions),
            RequestedQuote = JsonSerializer.Serialize(quote, JsonOptions),
            CreatedAt = now,
            ExpiresAt = responseDeadline,
            Status = "REQUESTED"
        };
        db.RecurringBookingRequests.Add(request);
        await db.SaveChangesAsync(token);
        if (courtLock is not null)
        {
            await courtLock.CommitAsync(token);
        }
        return await ViewAsync(request.Id, token);
    }

    public Task<RecurringRequestPage> CustomerRequestsAsync(
        int userId,
        int skip,
        int take,
        string? status,
        CancellationToken token = default,
        string? search = null) =>
        ListRequestsAsync(
            BuildRequestQuery().Where(request => request.UserId == userId),
            skip,
            take,
            status,
            token,
            search);

    public Task<RecurringRequestPage> OwnerRequestsAsync(
        int ownerId,
        int skip,
        int take,
        string? status,
        CancellationToken token = default) =>
        ListRequestsAsync(
            BuildRequestQuery().Where(request => request.Court.Venue!.OwnerId == ownerId),
            skip,
            take,
            status,
            token);

    public Task<RecurringRequestPage> AdminRequestsAsync(
        int skip,
        int take,
        string? status,
        CancellationToken token = default) =>
        ListRequestsAsync(BuildRequestQuery(), skip, take, status, token);

    private IQueryable<RecurringBookingRequest> BuildRequestQuery() => db.RecurringBookingRequests
        .Include(request => request.Court).ThenInclude(court => court.Venue)
        .Include(request => request.User);

    private async Task<RecurringRequestPage> ListRequestsAsync(
        IQueryable<RecurringBookingRequest> query,
        int skip,
        int take,
        string? status,
        CancellationToken token,
        string? search = null)
    {
        VoucherAdminService.ValidatePage(skip, take);
        var normalizedStatus = status?.Trim().ToUpperInvariant();
        if (normalizedStatus is not null and not ("REQUESTED" or "OFFERED" or "ACCEPTED" or "REJECTED" or "EXPIRED"))
        {
            throw new BookingRequestException(400, "Trang thai yeu cau recurring khong hop le.");
        }
        var term = search?.Trim().ToLowerInvariant();
        if (term?.Length > 100)
        {
            throw new BookingRequestException(400, "Từ khóa tìm kiếm tối đa 100 ký tự.");
        }
        if (!string.IsNullOrEmpty(term))
        {
            var requestId = int.TryParse(term.TrimStart('#'), out var parsed) ? parsed : 0;
            query = query.Where(request => request.Court.Name.ToLower().Contains(term)
                || request.Court.Venue!.Name.ToLower().Contains(term) || request.Id == requestId);
        }
        var now = clock.GetUtcNow().UtcDateTime;
        query = normalizedStatus switch
        {
            "EXPIRED" => query.Where(request => (request.ExpiresAt <= now
                || request.Status == "REQUESTED"
                && request.CreatedAt.AddHours(48) <= now)
                && request.Status != "ACCEPTED"
                && request.Status != "REJECTED"),
            "REQUESTED" or "OFFERED" => query.Where(request => request.Status == normalizedStatus
                && request.ExpiresAt > now
                && (request.Status != "REQUESTED" || request.CreatedAt.AddHours(48) > now)),
            null => query,
            _ => query.Where(request => request.Status == normalizedStatus)
        };
        var total = await query.CountAsync(token);
        var rows = await query
            .OrderByDescending(request => request.CreatedAt)
            .ThenByDescending(request => request.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(token);
        var items = rows.Select(ToListItem).ToArray();
        return new(items, total, skip, take);
    }

    private RecurringRequestListItem ToListItem(RecurringBookingRequest request)
    {
        var requested = JsonSerializer.Deserialize<RecurringQuote>(request.RequestedQuote, JsonOptions)!;
        var offered = request.OfferedQuote == null ? null : JsonSerializer.Deserialize<RecurringQuote>(request.OfferedQuote, JsonOptions);
        var selection = JsonSerializer.Deserialize<RecurringSelection>(request.OfferedSelection ?? request.RequestedSelection, JsonOptions)!;
        var selectedQuote = offered ?? requested;
        return new(
            request.Id,
            EffectiveStatus(request),
            request.CourtId,
            request.Court.Name,
            request.Court.Venue?.Name ?? "",
            request.User.Username,
            DateTime.SpecifyKind(request.CreatedAt, DateTimeKind.Utc),
            DateTime.SpecifyKind(RequestDeadline(request), DateTimeKind.Utc),
            request.OfferVersion,
            requested.TotalAmount,
            offered?.TotalAmount,
            request.BookingGroupId)
        {
            StartDate = selection.StartDate,
            EndDate = selectedQuote.EndDate,
            Months = selection.Months,
            SessionCount = selectedQuote.Sessions.Count,
            Weekdays = selection.Weekdays
        };
    }

    public async Task<RecurringQuote> OfferQuoteAsync(
        int actorId,
        int id,
        RecurringSelection selection,
        int discountPercent,
        int version,
        bool isAdmin,
        CancellationToken token = default)
    {
        var request = await LoadRequestAsync(id, token);
        CheckOfferAccess(request, actorId, isAdmin, selection, version);
        var quote = await QuoteAsync(selection, discountPercent, token);
        await DeadlineAsync(quote, 24, token);
        return quote;
    }

    private void CheckOfferAccess(
        RecurringBookingRequest request,
        int actorId,
        bool isAdmin,
        RecurringSelection selection,
        int version)
    {
        if (!isAdmin && request.Court.Venue?.OwnerId != actorId)
        {
            throw new BookingRequestException(403, "Bạn không quản lý sân này.");
        }
        if (request.Status is not ("REQUESTED" or "OFFERED")
            || RequestDeadline(request) <= clock.GetUtcNow().UtcDateTime
            || request.OfferVersion != version)
        {
            throw new BookingRequestException(409, "Yêu cầu đã thay đổi hoặc hết hạn. Vui lòng tải lại.");
        }
        var original = JsonSerializer.Deserialize<RecurringSelection>(request.RequestedSelection, JsonOptions)!;
        if (selection.CourtId != request.CourtId || selection.Months != original.Months)
        {
            throw new BookingRequestException(400, "Đề nghị phải giữ nguyên sân và gói số tháng khách đã chọn.");
        }
    }

    public async Task<RecurringRequestView> OfferAsync(
        int ownerId,
        int id,
        RecurringSelection selection,
        int discountPercent,
        DateTime? expiresAt,
        string? note,
        int version,
        string revision,
        CancellationToken token = default,
        bool isAdmin = false)
    {
        var request = await LoadRequestAsync(id, token);
        CheckOfferAccess(request, ownerId, isAdmin, selection, version);
        await using var courtLock = await CourtWriteLock.BeginAsync(
            db,
            request.CourtId,
            request.UserId,
            lockSport: true);
        await db.Entry(request).ReloadAsync(token);
        CheckOfferAccess(request, ownerId, isAdmin, selection, version);
        var quote = await QuoteAsync(selection, discountPercent, token);
        if (!quote.CanConfirm || !string.Equals(quote.Revision, revision, StringComparison.OrdinalIgnoreCase))
        {
            throw new BookingRequestException(409, "Lich, gia hoac dieu kien da thay doi.");
        }
        var deadline = await DeadlineAsync(quote, 24, token);
        if (expiresAt.HasValue && (expiresAt <= clock.GetUtcNow().UtcDateTime || expiresAt > deadline))
        {
            throw new BookingRequestException(400, "Hạn phản hồi tối đa 24 giờ và không vượt quá mốc trước buổi đầu 48 giờ.");
        }
        if (note?.Length > 1000)
        {
            throw new BookingRequestException(400, "Ghi chú tối đa 1.000 ký tự.");
        }
        request.OfferedSelection = JsonSerializer.Serialize(selection, JsonOptions);
        request.OfferedQuote = JsonSerializer.Serialize(quote, JsonOptions);
        request.OfferNote = note?.Trim();
        request.OfferVersion++;
        request.Status = "OFFERED";
        request.ExpiresAt = expiresAt ?? deadline;
        await db.SaveChangesAsync(token);
        if (courtLock != null)
        {
            await courtLock.CommitAsync();
        }
        return await ViewAsync(id, token);
    }

    public async Task<RecurringRequestView> AcceptAsync(
        int userId,
        int id,
        int version,
        CancellationToken token = default)
    {
        var request = await LoadRequestAsync(id, token);
        if (request.UserId != userId)
        {
            throw new BookingRequestException(403, "Yeu cau khong thuoc tai khoan nay.");
        }
        if (request.Status == "ACCEPTED")
        {
            return await ViewAsync(id, token);
        }
        if (request.Status != "OFFERED"
            || request.OfferVersion != version
            || request.ExpiresAt <= clock.GetUtcNow().UtcDateTime)
        {
            throw new BookingRequestException(409, "De nghi da het han hoac da thay doi.");
        }
        var selection = JsonSerializer.Deserialize<RecurringSelection>(request.OfferedSelection!, JsonOptions)!;
        var quote = JsonSerializer.Deserialize<RecurringQuote>(request.OfferedQuote!, JsonOptions)!;
        await using var courtLock = await CourtWriteLock.BeginAsync(db, request.CourtId, userId, lockSport: true);
        await db.Entry(request).ReloadAsync(token);
        if (request.UserId != userId
            || request.Status != "OFFERED"
            || request.OfferVersion != version
            || request.ExpiresAt <= clock.GetUtcNow().UtcDateTime)
        {
            throw new BookingRequestException(409, "De nghi da het han hoac da thay doi.");
        }
        var currentQuote = await QuoteAsync(selection, quote.DiscountPercent, token);
        if (!quote.CanConfirm
            || !currentQuote.CanConfirm
            || !string.Equals(
            currentQuote.Revision,
            quote.Revision,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new BookingRequestException(409, "Lich dat khong con hop le.");
        }
        var group = await CreateGroupAsync(request, selection, currentQuote, token);
        request.BookingGroupId = group.Id;
        request.Status = "ACCEPTED";
        await db.SaveChangesAsync(token);
        if (courtLock != null)
        {
            await courtLock.CommitAsync();
        }
        return await ViewAsync(id, token);
    }

    public async Task<RecurringRequestView> ApproveAsync(
        int actorId,
        int id,
        int version,
        bool isAdmin,
        CancellationToken token = default)
    {
        var request = await LoadRequestAsync(id, token);
        if (!isAdmin && request.Court.Venue?.OwnerId != actorId)
        {
            throw new BookingRequestException(403, "Bạn không có quyền duyệt yêu cầu tại cơ sở này.");
        }
        await using var courtLock = await CourtWriteLock.BeginAsync(
            db,
            request.CourtId,
            request.UserId,
            lockSport: true);
        await db.Entry(request).ReloadAsync(token);
        if (request.Status == "ACCEPTED")
        {
            return await ViewAsync(id, token);
        }
        if (request.Status != "REQUESTED"
            || request.OfferVersion != version
            || RequestDeadline(request) <= clock.GetUtcNow().UtcDateTime)
        {
            throw new BookingRequestException(409, "Yêu cầu đã thay đổi hoặc hết hạn. Vui lòng tải lại.");
        }
        var selection = JsonSerializer.Deserialize<RecurringSelection>(request.RequestedSelection, JsonOptions)!;
        var requestedQuote = JsonSerializer.Deserialize<RecurringQuote>(request.RequestedQuote, JsonOptions)!;
        var currentQuote = await QuoteAsync(selection, requestedQuote.DiscountPercent, token);
        if (!currentQuote.CanConfirm
            || !string.Equals(
            currentQuote.Revision,
            requestedQuote.Revision,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new BookingRequestException(409, "Lịch hoặc giá đã thay đổi, không thể duyệt nguyên yêu cầu. Hãy dùng Điều chỉnh lịch để gửi lịch và giá mới cho khách xác nhận.");
        }
        var group = await CreateGroupAsync(request, selection, currentQuote, token);
        request.BookingGroupId = group.Id;
        request.Status = "ACCEPTED";
        await db.SaveChangesAsync(token);
        if (courtLock != null)
        {
            await courtLock.CommitAsync();
        }
        return await ViewAsync(id, token);
    }

    public async Task<RecurringRequestView> RejectAsync(
        int userId,
        int id,
        int version,
        string? reason,
        bool owner,
        CancellationToken token = default,
        bool isAdmin = false)
    {
        var request = await LoadRequestAsync(id, token);
        if (owner ? !isAdmin && request.Court.Venue?.OwnerId != userId : request.UserId != userId)
        {
            throw new BookingRequestException(403, "Khong co quyen xu ly yeu cau.");
        }
        await using var courtLock = await CourtWriteLock.BeginAsync(
            db,
            request.CourtId,
            request.UserId,
            lockSport: true);
        await db.Entry(request).ReloadAsync(token);
        if (request.OfferVersion != version
            || request.Status is not ("REQUESTED" or "OFFERED")
            || RequestDeadline(request) <= clock.GetUtcNow().UtcDateTime)
        {
            throw new BookingRequestException(409, "Yeu cau da thay doi hoac het han.");
        }
        if (owner && string.IsNullOrWhiteSpace(reason))
        {
            throw new BookingRequestException(400, "Owner can nhap ly do tu choi.");
        }
        request.Status = "REJECTED";
        request.RejectionReason = reason?.Trim();
        await db.SaveChangesAsync(token);
        if (courtLock != null)
        {
            await courtLock.CommitAsync();
        }
        return await ViewAsync(id, token);
    }

    public async Task<BookingGroupDetail> CancelGroupAsync(
        int userId,
        int id,
        CancellationToken token = default)
    {
        await using var scope = await BookingMutationLock.BeginAsync(db, 0, id);
        var group = await db.BookingGroups
            .Include(x => x.Bookings)
            .ThenInclude(x => x.BookingDetails)
            .Include(x => x.Court)
            .ThenInclude(x => x.Venue)
            .SingleOrDefaultAsync(x => x.Id == id, token) ?? throw new BookingRequestException(404, "Khong tim thay nhom dat san.");
        if (group.UserId != userId)
        {
            throw new BookingRequestException(403, "Nhom dat san khong thuoc tai khoan nay.");
        }
        if (group.Status == "CONFIRMED")
        {
            throw new BookingRequestException(409, "Nhom da thanh toan, can luong hoan tien rieng.");
        }
        group.Status = "CANCELLED";
        foreach (var booking in group.Bookings)
        {
            booking.Status = BookingStatus.Cancelled;
        }
        await db.SaveChangesAsync(token);
        await scope.CommitAsync();
        return await GroupDetailAsync(group.Id, token);
    }

    public async Task<int> ExpireAsync(CancellationToken token = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var groupIds = await db.BookingGroups.Where(x => x.Status == "PENDING" && x.ExpiresAt <= now)
            .OrderBy(x => x.ExpiresAt).Select(x => x.Id).Take(100).ToListAsync(token);
        var expired = 0;
        foreach (var id in groupIds)
        {
            await using var scope = await BookingMutationLock.BeginAsync(db, 0, id);
            var group = await db.BookingGroups
                .Include(x => x.Bookings)
                .SingleOrDefaultAsync(x => x.Id == id, token);
            if (group?.Status != "PENDING" || group.ExpiresAt > now)
            {
                continue;
            }
            group.Status = "EXPIRED";
            foreach (var booking in group.Bookings)
            {
                booking.Status = BookingStatus.Cancelled;
            }
            await db.SaveChangesAsync(token);
            await scope.CommitAsync();
            expired++;
        }
        return expired;
    }

    public async Task<BookingGroup> LoadGroupAsync(
        int id,
        CancellationToken token = default) =>
        await db.BookingGroups
        .Include(x => x.Court)
        .ThenInclude(x => x.Venue)
        .Include(x => x.Bookings)
        .ThenInclude(x => x.BookingDetails)
        .SingleOrDefaultAsync(x => x.Id == id, token)
        ?? throw new BookingRequestException(404, "Khong tim thay nhom dat san.");

    public async Task<BookingGroupDetail> GroupDetailAsync(int id, CancellationToken token = default)
    {
        var group = await LoadGroupAsync(id, token);
        var bookingIds = group.Bookings.Select(booking => booking.Id).ToArray();
        var reviews = await db.Reviews
            .AsNoTracking()
            .Where(review => bookingIds.Contains(review.BookingId))
            .ToDictionaryAsync(review => review.BookingId, token);
        var courtIds = group.Bookings
            .SelectMany(booking => booking.BookingDetails)
            .Select(detail => detail.CourtId)
            .Distinct()
            .ToArray();
        var courtNames = await db.Courts
            .AsNoTracking()
            .Where(court => courtIds.Contains(court.Id))
            .ToDictionaryAsync(
            court => court.Id,
            court => court.Name,
            token);
        var summaries = group.Bookings
            .OrderBy(x => x.BookingDate)
            .Select(x => new PrivateBookingHistory(
            x.Id,
            x.BookingCode,
            x.Status.ToString().ToUpperInvariant(),
            x.BookingDate,
            x.Subtotal,
            x.Discount,
            x.TotalAmount,
            x.VoucherCode,
            null,
            x.Status == BookingStatus.Completed && !reviews.ContainsKey(x.Id),
            x.Status == BookingStatus.Completed ? null : "Chi danh gia sau khi buoi choi hoan tat.",
            [],
            reviews.TryGetValue(x.Id, out var review) ? new PrivateReviewReceipt(review.Id, review.BookingId,
                review.CourtId, review.UserId, review.Rating, review.Comment, review.CreatedAt,
                courtNames.GetValueOrDefault(review.CourtId), x.BookingCode)
            {
                UpdatedAtUtc = review.UpdatedAtUtc
            } : null)
            {
                HoldExpiresAtUtc = x.HoldExpiresAtUtc,
                ServerNowUtc = policy.UtcNow
            })
            .ToArray();
        return new(GroupSummary(group), summaries);
    }

    public async Task<RecurringRequestView> ViewAsync(int id, CancellationToken token = default)
    {
        var request = await LoadRequestAsync(id, token);
        return ToView(request);
    }

    public async Task<RecurringRequestView> ViewForAsync(
        int id,
        int userId,
        bool isAdmin,
        CancellationToken token = default)
    {
        var request = await LoadRequestAsync(id, token);
        if (!isAdmin && request.UserId != userId && request.Court.Venue?.OwnerId != userId)
        {
            throw new BookingRequestException(403, "Khong co quyen xem yeu cau.");
        }
        return ToView(request);
    }

    private RecurringRequestView ToView(RecurringBookingRequest request)
    {
        var selection = JsonSerializer.Deserialize<RecurringSelection>(request.RequestedSelection, JsonOptions)!;
        var quote = JsonSerializer.Deserialize<RecurringQuote>(request.RequestedQuote, JsonOptions)!;
        return new(
            request.Id,
            EffectiveStatus(request),
            request.CourtId,
            request.Court.Name,
            request.Court.Venue?.Name ?? "",
            request.User.Username,
            request.Contact,
            request.CustomerNote,
            selection,
            quote,
            DiscountFor(request.Court, selection.Months),
            request.OfferVersion,
            request.OfferedSelection == null ? null : JsonSerializer.Deserialize<RecurringSelection>(request.OfferedSelection, JsonOptions),
            request.OfferedQuote == null ? null : JsonSerializer.Deserialize<RecurringQuote>(request.OfferedQuote, JsonOptions),
            request.OfferNote,
            request.RejectionReason,
            DateTime.SpecifyKind(RequestDeadline(request), DateTimeKind.Utc),
            request.BookingGroupId);
    }

    private static DateTime RequestDeadline(RecurringBookingRequest request) =>
        request.Status == "REQUESTED"
        && request.CreatedAt.AddHours(48) < request.ExpiresAt
        ? request.CreatedAt.AddHours(48) : request.ExpiresAt;

    private string EffectiveStatus(RecurringBookingRequest request) =>
        (request.Status is "REQUESTED" or "OFFERED") && RequestDeadline(request) <= clock.GetUtcNow().UtcDateTime
            ? "EXPIRED" : request.Status;

    private async Task<RecurringBookingRequest> LoadRequestAsync(
        int id,
        CancellationToken token) =>
        await db.RecurringBookingRequests
        .Include(x => x.Court)
        .ThenInclude(x => x.Venue)
        .Include(x => x.User)
        .SingleOrDefaultAsync(x => x.Id == id, token) ?? throw new BookingRequestException(404, "Khong tim thay yeu cau dat san co dinh.");

    private async Task<BookingGroup> CreateGroupAsync(
        RecurringBookingRequest request,
        RecurringSelection selection,
        RecurringQuote quote,
        CancellationToken token)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var paymentDeadline = await DeadlineAsync(quote, 24, token);
        var court = await db.Courts.Include(x => x.Venue).Include(x => x.CourtSchedules)
            .Include(x => x.CourtPrices).ThenInclude(x => x.TimeSlot)
            .SingleOrDefaultAsync(x => x.Id == request.CourtId, token)
            ?? throw new BookingRequestException(404, "Khong tim thay san.");
        var pricedSessions = quote.Sessions.Select(session =>
        {
            var available = CourtPricing.GetSlots(court, session.Date) ?? [];
            var prices = session.TimeSlotIds.ToDictionary(slotId => slotId,
                slotId => available.SingleOrDefault(slot => slot.TimeSlotId == slotId)?.Price ?? -1);
            return (Session: session, Prices: prices);
        }).ToArray();
        if (pricedSessions.Any(item => item.Prices.Values.Any(price => price < 0)
            || item.Prices.Values.Sum() != item.Session.Subtotal))
        {
            throw new BookingRequestException(409, "Gia san da thay doi. Hay bao gia lai.");
        }
        var totalMinutes = pricedSessions.Sum(item => item.Prices.Keys.Sum(slotId =>
        {
            var slot = court.CourtPrices
                .Select(price => price.TimeSlot)
                .FirstOrDefault(timeSlot => timeSlot?.Id == slotId);
            return slot == null ? 0 : (int)(slot.EndTime - slot.StartTime).TotalMinutes;
        }));
        var group = new BookingGroup
        {
            UserId = request.UserId,
            CourtId = request.CourtId,
            RequestId = "recurring-" + request.Id,
            RequestFingerprint = quote.Revision,
            StartDate = selection.StartDate.Date,
            EndDate = quote.EndDate.Date,
            Months = selection.Months,
            Weekdays = string.Join(',', selection.Weekdays.Order()),
            FixedSlotIds = string.Join(',', selection.TimeSlotIds.Order()),
            Status = "PENDING",
            Subtotal = quote.Subtotal,
            DiscountPercent = quote.DiscountPercent,
            DiscountAmount = quote.DiscountAmount,
            TotalAmount = quote.TotalAmount,
            TotalMinutes = totalMinutes,
            ExpiresAt = paymentDeadline,
            CreatedAt = now
        };
        db.BookingGroups.Add(group);
        await db.SaveChangesAsync(token);
        foreach (var item in pricedSessions)
        {
            var session = item.Session;
            var booking = new Booking
            {
                UserId = request.UserId,
                BookingGroupId = group.Id,
                BookingCode = "BG-" + group.Id + "-" + session.Date.ToString("yyyyMMdd"),
                ContactPhone = request.Contact,
                Note = request.CustomerNote,
                BookingDate = session.Date,
                Status = BookingStatus.Pending,
                CreatedAtUtc = now,
                HoldExpiresAtUtc = group.ExpiresAt,
                DeadlineSource = "RECURRING",
                Subtotal = session.Subtotal,
                Discount = session.Discount,
                TotalAmount = session.Total
            };
            foreach (var slotId in session.TimeSlotIds)
            {
                booking.BookingDetails.Add(new BookingDetail
                {
                    CourtId = request.CourtId,
                    TimeSlotId = slotId,
                    Date = session.Date,
                    Price = item.Prices[slotId]
                });
            }
            db.Bookings.Add(booking);
        }
        await db.SaveChangesAsync(token);
        return group;
    }

    private async Task<BookingGroupSummary> GroupSummaryAsync(int id, CancellationToken token)
    {
        var group = await LoadGroupAsync(id, token);
        return GroupSummary(group);
    }
    private BookingGroupSummary GroupSummary(BookingGroup group) =>
        new(
        group.Id,
        group.CourtId,
        group.Court.Name,
        group.Court.Venue?.Name ?? "",
        group.User?.Username ?? "",
        group.StartDate,
        group.EndDate,
        group.Months,
        group.Status,
        group.Subtotal,
        group.DiscountPercent,
        group.DiscountAmount,
        group.TotalAmount,
        DateTime.SpecifyKind(group.ExpiresAt, DateTimeKind.Utc),
        group.Bookings.Count)
        {
            ServerNowUtc = clock.GetUtcNow().UtcDateTime,
            HoldExpiresAtUtc = DateTime.SpecifyKind(group.ExpiresAt, DateTimeKind.Utc)
        };
    private async Task<DateTime> DeadlineAsync(RecurringQuote quote, int hours, CancellationToken token)
    {
        var first = quote.Sessions.OrderBy(session => session.Date).FirstOrDefault()
            ?? throw new BookingRequestException(400, "Lịch phải có ít nhất một buổi chơi.");
        var starts = await db.TimeSlots
            .Where(slot => first.TimeSlotIds.Contains(slot.Id))
            .Select(slot => slot.StartTime)
            .ToListAsync(token);
        if (starts.Count != first.TimeSlotIds.Count || starts.Count == 0)
        {
            throw new BookingRequestException(409, "Không xác định được giờ bắt đầu buổi đầu. Hãy tính lại lịch và giá.");
        }
        var firstStartUtc = DateTime.SpecifyKind(first.Date.Date.Add(starts.Min()).AddHours(-7), DateTimeKind.Utc);
        var cutoff = firstStartUtc.AddHours(-48);
        var now = clock.GetUtcNow().UtcDateTime;
        var deadline = now.AddHours(hours) < cutoff ? now.AddHours(hours) : cutoff;
        if (deadline <= now)
        {
            throw new BookingRequestException(409, "Lịch phải hoàn tất thanh toán trước buổi đầu ít nhất 48 giờ. Hãy chọn lịch bắt đầu muộn hơn.");
        }
        return deadline;
    }

    private RecurringPolicy ReadPolicy(Court court) =>
        new(
        court.RecurringEnabled,
        court.RecurringDiscountOne,
        court.RecurringDiscountTwo,
        court.RecurringDiscountThree,
        court.RecurringMinSessions)
        { EarliestStartDate = clock.GetUtcNow().UtcDateTime.AddHours(7).Date.AddDays(3) };
    private static int DiscountFor(Court court, int months) => months switch
    {
        1 => court.RecurringDiscountOne,
        2 => court.RecurringDiscountTwo,
        _ => court.RecurringDiscountThree
    };
    private static int DayOfWeekNumber(DateTime date) => date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek;
    private void ValidateSelection(RecurringSelection selection)
    {
        if (selection.StartDate != selection.StartDate.Date
            || selection.StartDate.Date < clock.GetUtcNow().UtcDateTime.AddHours(7).Date
            || selection.Months is < 1 or > 3
            || selection.Weekdays.Count == 0
            || selection.TimeSlotIds.Count == 0
            || selection.Weekdays
                .Distinct()
                .Count() != selection.Weekdays.Count
            || selection.TimeSlotIds
                .Distinct()
                .Count() != selection.TimeSlotIds.Count
            || selection.Weekdays.Any(x => x is < 1 or > 7)
            || selection.TimeSlotIds.Any(x => x <= 0))
        {
            throw new BookingRequestException(400, "Lich dat co dinh khong hop le.");
        }
    }
}
