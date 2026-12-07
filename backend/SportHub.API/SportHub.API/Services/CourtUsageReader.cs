using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public record CourtReservation(DateTime Start, DateTime End, int? MatchId = null);
public record CourtUsageResult(bool IsKnown, IReadOnlyList<CourtReservation> Reservations);
public record CurrentBooking(int DetailId, DateTime End);
public record CurrentBookingResult(bool IsKnown, CurrentBooking? Booking);

public class CourtUsageReader(
    AppDbContext context,
    ILogger<CourtUsageReader> logger,
    PendingBookingPolicy? pendingPolicy = null)
{
    public const string UnavailableMessage = "Chưa xác minh được lượt đặt sân, lịch thi đấu và phiên sử dụng sân. Vui lòng thử lại hoặc liên hệ quản trị viên.";
    public static DateTime LocalNow => VenueClock.System.LocalNow;

    public virtual async Task<CourtUsageResult> ReadAsync(int courtId, DateTime from, DateTime? until = null)
    {
        try
        {
            var now = (pendingPolicy ?? PendingBookingPolicy.Default).UtcNow;
            var details = context.BookingDetails
                .AsNoTracking()
                .Where(detail => detail.CourtId == courtId
                    && detail.Booking.Status != BookingStatus.Cancelled && detail.Booking.Status != BookingStatus.Rejected
                    && (detail.Booking.Status != BookingStatus.Pending || detail.Booking.HoldExpiresAtUtc == null
                        || detail.Booking.HoldExpiresAtUtc > now
                        || detail.Booking.Payments.Any(payment => payment.Status == PaymentStatus.Success))
                    && detail.Date >= from.Date.AddDays(-1));
            if (until.HasValue)
            {
                details = details.Where(detail => detail.Date <= until.Value.Date);
            }
            var rows = await (from detail in details
                              join slot in context.TimeSlots on detail.TimeSlotId equals slot.Id into slots
                              from slot in slots.DefaultIfEmpty()
                              select new
                              {
                                  detail.Date,
                                  Start = (TimeSpan?)slot.StartTime,
                                  End = (TimeSpan?)slot.EndTime
                              }).ToListAsync();
            var windows = rows.Select(row => row.Start.HasValue && row.End.HasValue
                ? BookingTimeRange.From(row.Date, row.Start.Value, row.End.Value) : null).ToList();
            if (windows.Any(window => window == null))
            {
                return new(false, []);
            }
            var external = await ReadExternalAsync(courtId, from, until);
            if (!external.IsKnown)
            {
                return external;
            }
            var reservations = windows.Select(window => new CourtReservation(window!.Start, window.End))
                .Where(row => row.End > from && (!until.HasValue || row.Start < until.Value));
            return new(true, reservations.Concat(external.Reservations).ToList());
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Cannot verify booking occupancy for court {CourtId}", courtId);
            return new(false, []);
        }
    }

    protected virtual async Task<CourtUsageResult> ReadExternalAsync(
        int courtId,
        DateTime from,
        DateTime? until)
    {
        if (!context.Database.IsRelational())
        {
            return new(false, []);
        }
        var connection = context.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        try
        {
            if (openedHere)
            {
                await connection.OpenAsync();
            }
            await using var command = connection.CreateCommand();
            command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = """
                SELECT scheduled_start_at, scheduled_end_at, id FROM matches
                WHERE court_id = @courtId AND UPPER(status) NOT IN ('CANCELLED', 'CANCELED')
                  AND scheduled_end_at > @from AND (@until IS NULL OR scheduled_start_at < @until)
                UNION ALL
                SELECT scheduled_start_at, scheduled_end_at, NULL FROM booking_match_occupancy
                WHERE court_id = @courtId AND UPPER(status) NOT IN ('CANCELLED', 'CANCELED')
                  AND scheduled_end_at > @from AND (@until IS NULL OR scheduled_start_at < @until)
                UNION ALL
                SELECT DATE_ADD(StartedAt, INTERVAL 7 HOUR),
                    CASE WHEN ScheduledEndAt > UTC_TIMESTAMP() THEN DATE_ADD(ScheduledEndAt, INTERVAL 7 HOUR) ELSE '9999-12-31 23:59:59' END, NULL
                FROM court_use_sessions WHERE ActiveCourtId = @courtId AND EndedAt IS NULL
                  AND (@until IS NULL OR DATE_ADD(StartedAt, INTERVAL 7 HOUR) < @until)
                """;
            AddParameter(command, "@courtId", courtId);
            AddParameter(command, "@from", from);
            AddParameter(command, "@until", until);
            var reservations = new List<CourtReservation>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (reader.IsDBNull(0) || reader.IsDBNull(1))
                {
                    return new(false, []);
                }
                var start = reader.GetDateTime(0);
                var end = reader.GetDateTime(1);
                if (end <= start)
                {
                    return new(false, []);
                }
                reservations.Add(new(start, end, reader.IsDBNull(2) ? null : reader.GetInt32(2)));
            }
            return new(true, reservations);
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Cannot verify match/session occupancy for court {CourtId}", courtId);
            return new(false, []);
        }
        finally
        {
            if (openedHere && connection.State == ConnectionState.Open)
            {
                await connection.CloseAsync();
            }
        }
    }

    public virtual async Task<bool?> HasSlotHistoryAsync(int slotId)
    {
        try
        {
            return await context.BookingDetails.AnyAsync(detail => detail.TimeSlotId == slotId);
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Cannot verify time slot history for {SlotId}", slotId);
            return null;
        }
    }

    public virtual async Task<bool?> HasCourtHistoryAsync(int courtId)
    {
        try
        {
            if (await context.BookingDetails.AnyAsync(detail => detail.CourtId == courtId))
            {
                return true;
            }
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Cannot verify booking history for {CourtId}", courtId);
            return null;
        }
        if (!context.Database.IsRelational())
        {
            return null;
        }
        var connection = context.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        try
        {
            if (openedHere)
            {
                await connection.OpenAsync();
            }
            await using var command = connection.CreateCommand();
            command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = """
                SELECT EXISTS(SELECT 1 FROM matches WHERE court_id = @courtId)
                    OR EXISTS(SELECT 1 FROM booking_match_occupancy WHERE court_id = @courtId)
                    OR EXISTS(SELECT 1 FROM court_use_sessions WHERE CourtId = @courtId)
                """;
            AddParameter(command, "@courtId", courtId);
            return Convert.ToInt32(await command.ExecuteScalarAsync()) != 0;
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Cannot verify match history for {CourtId}", courtId);
            return null;
        }
        finally
        {
            if (openedHere && connection.State == ConnectionState.Open)
            {
                await connection.CloseAsync();
            }
        }
    }

    public virtual async Task<CurrentBookingResult> FindCurrentBookingAsync(int courtId, string bookingCode)
    {
        try
        {
            var now = VenueClock.ToVenueLocal((pendingPolicy ?? PendingBookingPolicy.Default).UtcNow);
            var rows = await (from detail in context.BookingDetails.AsNoTracking()
                              join slot in context.TimeSlots on detail.TimeSlotId equals slot.Id
                              where detail.CourtId == courtId && detail.Booking.BookingCode == bookingCode
                                && detail.Booking.Status == BookingStatus.Confirmed
                                  && detail.Date >= now.Date.AddDays(-1)
                                  && detail.Date <= now.Date
                              select new
                              {
                                  detail.Id,
                                  detail.Date,
                                  slot.StartTime,
                                  slot.EndTime
                              }).ToListAsync();
            var windows = rows.Select(row => new
            {
                row.Id,
                Window = BookingTimeRange.From(row.Date, row.StartTime, row.EndTime)
            }).ToList();
            if (windows.Any(row => row.Window == null))
            {
                return new(false, null);
            }
            var current = windows
                .Where(row => row.Window!.Start <= now && row.Window.End > now)
                .ToList();
            return current.Count > 1 ? new(false, null) : new(true, current
                .Select(row => new CurrentBooking(row.Id, row.Window!.End))
                .SingleOrDefault());
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Cannot verify current booking for {CourtId}", courtId);
            return new(false, null);
        }
    }

    private static void AddParameter(DbCommand command, string name, object? value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        command.Parameters.Add(parameter);
    }
}
