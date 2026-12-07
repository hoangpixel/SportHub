using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Services;

public sealed record AttendanceSession(int Id, int BookingId, string? BookingCode, string CustomerName,
    int CourtId, string CourtName, DateOnly Day, DateTime StartsAt, DateTime EndsAt, DateTime? CheckedInAt,
    DateTime? CheckedOutAt, DateTime? NoShowAt, string Status, string? Action);

public sealed class BookingAttendanceService(AppDbContext db, IContractVenueScope contracts,
    BookingCheckInCode codes, TimeProvider clock)
{
    internal const string CheckIn = "CHECK_IN";
    internal const string CheckOut = "CHECK_OUT";
    internal const string NoShow = "NO_SHOW";

    public async Task<CheckInCode> CustomerCode(int bookingId, int customerId, CancellationToken token)
    {
        if (!await db.Bookings.AnyAsync(booking => booking.Id == bookingId && booking.UserId == customerId
            && booking.Status == BookingStatus.Confirmed, token))
        {
            throw new BookingRequestException(404, "Không tìm thấy booking đã xác nhận của bạn.");
        }
        return codes.Issue(bookingId);
    }

    public async Task<IReadOnlyList<AttendanceSession>> List(
        ClaimsPrincipal actor,
        int venueId,
        DateOnly? day,
        CancellationToken token)
    {
        await RequireVenue(actor, venueId, token);
        var now = Local(clock.GetUtcNow().UtcDateTime);
        var date = day ?? DateOnly.FromDateTime(now);
        if (date.Year is < 1000 or >= 9999)
        {
            throw new BookingRequestException(400, "Ngày vận hành không hợp lệ.");
        }
        return (await ReadGroups(venueId, date, date, null, token))
            .Select(group => group.Session(now))
            .ToArray();
    }

    public async Task<IReadOnlyList<AttendanceSession>> Scan(
        ClaimsPrincipal actor,
        int venueId,
        string code,
        CancellationToken token)
    {
        await RequireVenue(actor, venueId, token);
        var bookingId = codes.Read(code);
        var now = Local(clock.GetUtcNow().UtcDateTime);
        var date = DateOnly.FromDateTime(now);
        var cutoff = now.AddMinutes(15);
        var matches = (await ReadGroups(venueId, date.AddDays(-1), DateOnly.FromDateTime(cutoff), bookingId, token))
            .Select(group => group.Session(now))
            .Where(session => session.StartsAt <= cutoff &&
                (session.Day >= date || session.Action == CheckOut || session.EndsAt > now))
            .ToArray();
        return matches.Length != 0 ? matches : throw Missing();
    }

    public async Task<AttendanceSession> Record(
        ClaimsPrincipal actor,
        int venueId,
        int bookingId,
        int sessionId,
        DateOnly day,
        string action,
        CancellationToken token)
    {
        var actorId = await RequireVenue(actor, venueId, token);
        if (day.Year is < 1000 or >= 9999)
        {
            throw new BookingRequestException(400, "Ngày vận hành không hợp lệ.");
        }
        var date = day.ToDateTime(TimeOnly.MinValue);
        var courtId = await (from detail in db.BookingDetails
                             join court in db.Courts on detail.CourtId equals court.Id
                             where detail.Id == sessionId && detail.BookingId == bookingId
                                 && detail.Date >= date && detail.Date < date.AddDays(1) && court.VenueId == venueId
                             select (int?)court.Id).SingleOrDefaultAsync(token);
        if (!courtId.HasValue)
        {
            throw Missing();
        }
        // Use the same lock order as the booking lifecycle and status writers.
        await using var transaction = await CourtWriteLock.BeginAsync(
            db,
            courtId.Value,
            isolation: System.Data.IsolationLevel.ReadCommitted);
        if (transaction != null)
        {
            await db.Bookings
                .FromSqlInterpolated($"SELECT * FROM Bookings WHERE Id = {bookingId} FOR UPDATE")
                .AsNoTracking()
                .SingleOrDefaultAsync(token);
        }
        await RequireVenue(actor, venueId, token);
        var group = (await ReadGroups(
            venueId,
            day,
            day,
            bookingId,
            token)).SingleOrDefault(group => group.First.Id == sessionId
            && group.First.CourtId == courtId.Value) ?? throw Missing();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var now = Local(nowUtc);
        var session = group.Session(now);
        var recorded = action switch
        {
            CheckIn => session.CheckedInAt.HasValue,
            CheckOut => session.CheckedOutAt.HasValue,
            NoShow => session.NoShowAt.HasValue,
            _ => false
        };
        if (recorded)
        {
            return session;
        }
        if (session.Action == null || session.Action != action)
        {
            throw new BookingRequestException(409, "Lượt đặt đã đổi trạng thái hoặc chưa đến giờ thao tác. Hãy tải lại.");
        }
        var row = await db.BookingAttendances.FindAsync([sessionId], token);
        if (row == null)
        {
            row = new BookingAttendance { BookingDetailId = sessionId };
            db.BookingAttendances.Add(row);
        }
        if (action == CheckIn)
        {
            row.CheckedInAt = now;
            row.CheckedInBy = actorId;
        }
        else if (action == CheckOut)
        {
            row.CheckedInAt ??= session.CheckedInAt;
            row.CheckedInBy ??= group.LegacyArrival?.StartedByUserId;
            row.CheckedOutAt = now;
            row.CheckedOutBy = actorId;
            var legacyIds = group.Slots.Where(slot => slot.Legacy?.ActiveCourtId.HasValue == true)
                .Select(slot => slot.Legacy!.Id).ToList();
            foreach (var legacy in await db.CourtUseSessions
                .Where(item => legacyIds.Contains(item.Id))
                .ToListAsync(token))
            {
                legacy.EndedAt = nowUtc;
                legacy.EndedByUserId = actorId;
                legacy.ActiveCourtId = null;
            }
        }
        else
        {
            row.NoShowAt = now;
            row.NoShowBy = actorId;
        }
        await db.SaveChangesAsync(token);
        if (transaction != null)
        {
            await transaction.CommitAsync(token);
        }
        return session with
        {
            CheckedInAt = row.CheckedInAt,
            CheckedOutAt = row.CheckedOutAt,
            NoShowAt = row.NoShowAt,
            Status = action == CheckIn ? "IN_USE" : action == CheckOut ? "CHECKED_OUT" : NoShow,
            Action = action == CheckIn ? CheckOut : null
        };
    }

    private async Task<int> RequireVenue(ClaimsPrincipal actor, int venueId, CancellationToken token)
    {
        if (VenueAccess.UserId(actor) is not int id)
        {
            throw Denied();
        }
        var venue = await db.Venues
            .AsNoTracking()
            .SingleOrDefaultAsync(venue => venue.Id == venueId
                && venue.Status == "ACTIVE", token);
        if (venue == null
            || !await VenueAccess.MayOperateVenue(
            actor,
            contracts,
            venue.Id,
            venue.OwnerId,
            clock.GetUtcNow().UtcDateTime,
            token))
        {
            throw Denied();
        }
        return id;
    }

    private async Task<IReadOnlyList<AttendanceGroup>> ReadGroups(
        int venueId,
        DateOnly from,
        DateOnly through,
        int? bookingId,
        CancellationToken token)
    {
        var start = from.ToDateTime(TimeOnly.MinValue);
        var end = through.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var details = db.BookingDetails
            .AsNoTracking()
            .Where(detail => detail.Date >= start && detail.Date < end);
        if (bookingId.HasValue)
        {
            details = details.Where(detail => detail.BookingId == bookingId);
        }
        var rows = await (from detail in details
                          join court in db.Courts on detail.CourtId equals court.Id
                          join slot in db.TimeSlots on detail.TimeSlotId equals slot.Id
                          join row in db.BookingAttendances on detail.Id equals row.BookingDetailId into attendance
                          from row in attendance.DefaultIfEmpty()
                          join old in db.CourtUseSessions on detail.Id equals old.BookingDetailId into legacy
                          from old in legacy.DefaultIfEmpty()
                          where court.VenueId == venueId
                          select new
                          {
                              detail.Id,
                              detail.BookingId,
                              detail.Booking.BookingCode,
                              detail.Booking.Status,
                              Name = detail.Booking.User != null && detail.Booking.User.Profile != null
                                  ? detail.Booking.User.Profile.FullName
                                  : detail.Booking.GuestName,
                              Username = detail.Booking.User != null ? detail.Booking.User.Username : detail.Booking.GuestPhone,
                              detail.CourtId,
                              CourtName = court.Name,
                              detail.Date,
                              slot.StartTime,
                              slot.EndTime,
                              Attendance = row,
                              Legacy = old
                          }).ToListAsync(token);
        var slots = new List<AttendanceSlot>();
        foreach (var row in rows)
        {
            var window = BookingTimeRange.From(row.Date.Date, row.StartTime, row.EndTime);
            if (window == null)
            {
                continue;
            }
            slots.Add(new(
                row.Id,
                row.BookingId,
                row.BookingCode,
                string.IsNullOrWhiteSpace(row.Name) ? row.Username! : row.Name,
                row.Status,
                row.CourtId,
                row.CourtName,
                DateOnly.FromDateTime(row.Date),
                window,
                row.Attendance,
                row.Legacy));
        }
        return slots
            .GroupBy(slot => (slot.BookingId, slot.CourtId, slot.Day))
            .SelectMany(group => Partition(group, slot => slot.Window, slot => slot.Id))
            .Select(group => new AttendanceGroup(group))
            .Where(group => group.Visible)
            .OrderBy(group => group.First.Window.Start)
            .ThenBy(group => group.First.CourtName)
            .ThenBy(group => group.First.Id)
            .ToArray();
    }

    internal static IEnumerable<IReadOnlyList<T>> Partition<T>(
        IEnumerable<T> slots,
        Func<T, BookingTimeRange> window,
        Func<T, int> id)
    {
        var group = new List<T>();
        DateTime? previousEnd = null;
        foreach (var slot in slots.OrderBy(item => window(item).Start).ThenBy(id))
        {
            var time = window(slot);
            if (group.Count != 0 && previousEnd != time.Start)
            {
                yield return group;
                group = [];
            }
            group.Add(slot);
            previousEnd = time.End;
        }
        if (group.Count != 0)
        {
            yield return group;
        }
    }

    internal static (string Status, string? Action) State(
        bool confirmed,
        DateTime starts,
        DateTime ends,
        DateTime now,
        DateTime? checkedIn,
        DateTime? checkedOut,
        DateTime? noShow)
    {
        if (noShow.HasValue)
        {
            return (NoShow, null);
        }
        if (checkedOut.HasValue)
        {
            return ("CHECKED_OUT", null);
        }
        if (checkedIn.HasValue)
        {
            return ("IN_USE", CheckOut);
        }
        if (!confirmed)
        {
            return ("CLOSED", null);
        }
        if (now >= ends)
        {
            return ("NOT_CHECKED_IN", NoShow);
        }
        if (now < starts.AddMinutes(-15))
        {
            return ("UPCOMING", null);
        }
        return (now < starts.AddMinutes(15) ? "READY" : "LATE", CheckIn);
    }

    private static DateTime Local(DateTime utc) => DateTime.SpecifyKind(utc.AddHours(7), DateTimeKind.Unspecified);
    private static BookingRequestException Denied() => new(403, "Bạn không có quyền check-in tại cơ sở này.");
    private static BookingRequestException Missing() => new(404, "Không tìm thấy lượt đặt sân tại cơ sở này.");

    private sealed record AttendanceSlot(int Id, int BookingId, string? BookingCode, string CustomerName,
        BookingStatus BookingStatus, int CourtId, string CourtName, DateOnly Day, BookingTimeRange Window,
        BookingAttendance? Attendance, CourtUseSession? Legacy);

    private sealed record AttendanceGroup(IReadOnlyList<AttendanceSlot> Slots)
    {
        public AttendanceSlot First => Slots[0];
        public bool Visible => First.BookingStatus is BookingStatus.Confirmed or BookingStatus.Completed ||
            First.Attendance != null || LegacyArrival != null;
        public CourtUseSession? LegacyArrival => Slots.Where(slot => slot.Legacy != null)
            .Select(slot => slot.Legacy!).MinBy(item => item.StartedAt);

        public AttendanceSession Session(DateTime now)
        {
            var start = First.Window.Start;
            var end = Slots[^1].Window.End;
            var history = First.Attendance;
            var legacy = Slots.Where(slot => slot.Legacy != null).Select(slot => slot.Legacy!).ToArray();
            var checkedIn = history?.CheckedInAt ?? (LegacyArrival is { } arrival ? Local(arrival.StartedAt) : null);
            var checkedOut = history?.CheckedOutAt ?? (legacy.Length > 0 && legacy.All(row => row.EndedAt.HasValue)
                ? Local(legacy.Max(row => row.EndedAt!.Value)) : null);
            var noShow = history?.NoShowAt;
            var state = State(
                First.BookingStatus == BookingStatus.Confirmed,
                start,
                end,
                now,
                checkedIn,
                checkedOut,
                noShow);
            return new(First.Id, First.BookingId, First.BookingCode, First.CustomerName, First.CourtId, First.CourtName,
                First.Day, start, end, checkedIn, checkedOut, noShow, state.Status, state.Action);
        }
    }
}
