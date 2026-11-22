using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;

namespace SportHub.API.Services;

public record CourtReservation(DateTime Start, DateTime End);
public record CourtUsageResult(bool IsKnown, IReadOnlyList<CourtReservation> Reservations);
public record CurrentBooking(int DetailId, DateTime End);
public record CurrentBookingResult(bool IsKnown, CurrentBooking? Booking);

public class CourtUsageReader(AppDbContext context, ILogger<CourtUsageReader> logger)
{
    public const string UnavailableMessage = "Chưa xác minh được lượt đặt sân, lịch thi đấu và phiên sử dụng sân. Vui lòng thử lại hoặc liên hệ quản trị viên.";
    public static DateTime LocalNow => DateTime.UtcNow.AddHours(7);
    public static bool Overlaps(DateTime firstStart, DateTime firstEnd, DateTime secondStart, DateTime secondEnd) =>
        firstStart < secondEnd && firstEnd > secondStart;

    public virtual async Task<CourtUsageResult> ReadAsync(int courtId, DateTime from, DateTime? until = null)
    {
        var connection = context.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        try
        {
            if (openedHere) await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = """
                SELECT TIMESTAMP(detail.booking_date, slot.start_time), TIMESTAMP(detail.booking_date, slot.end_time)
                FROM booking_details detail
                JOIN bookings booking ON booking.id = detail.booking_id
                JOIN time_slots slot ON slot.id = detail.time_slot_id
                WHERE detail.court_id = @courtId AND UPPER(booking.status) NOT IN ('CANCELLED', 'CANCELED', 'EXPIRED', 'REJECTED')
                  AND TIMESTAMP(detail.booking_date, slot.end_time) > @from
                  AND (@until IS NULL OR TIMESTAMP(detail.booking_date, slot.start_time) < @until)
                UNION ALL
                SELECT scheduled_start_at, scheduled_end_at FROM matches
                WHERE court_id = @courtId AND UPPER(status) NOT IN ('CANCELLED', 'CANCELED')
                  AND scheduled_end_at > @from AND (@until IS NULL OR scheduled_start_at < @until)
                UNION ALL
                SELECT DATE_ADD(StartedAt, INTERVAL 7 HOUR),
                    CASE WHEN ScheduledEndAt > UTC_TIMESTAMP() THEN DATE_ADD(ScheduledEndAt, INTERVAL 7 HOUR) ELSE '9999-12-31 23:59:59' END
                FROM court_use_sessions WHERE ActiveCourtId = @courtId AND EndedAt IS NULL
                  AND (@until IS NULL OR DATE_ADD(StartedAt, INTERVAL 7 HOUR) < @until)
                """;
            AddParameter(command, "@courtId", courtId);
            AddParameter(command, "@from", from);
            AddParameter(command, "@until", until);
            var reservations = new List<CourtReservation>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                reservations.Add(new CourtReservation(reader.GetDateTime(0), reader.GetDateTime(1)));
            return new(true, reservations);
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Cannot verify booking/match occupancy for court {CourtId}", courtId);
            return new(false, Array.Empty<CourtReservation>());
        }
        finally
        {
            if (openedHere && connection.State == ConnectionState.Open) await connection.CloseAsync();
        }
    }

    public virtual async Task<bool?> HasSlotHistoryAsync(int slotId)
    {
        var connection = context.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        try
        {
            if (openedHere) await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = "SELECT EXISTS(SELECT 1 FROM booking_details WHERE time_slot_id = @slotId)";
            AddParameter(command, "@slotId", slotId);
            return Convert.ToInt32(await command.ExecuteScalarAsync()) != 0;
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Cannot verify time slot history for {SlotId}", slotId);
            return null;
        }
        finally
        {
            if (openedHere && connection.State == ConnectionState.Open) await connection.CloseAsync();
        }
    }

    public virtual async Task<bool?> HasCourtHistoryAsync(int courtId)
    {
        var connection = context.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        try
        {
            if (openedHere) await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = "SELECT EXISTS(SELECT 1 FROM booking_details WHERE court_id = @courtId) OR EXISTS(SELECT 1 FROM matches WHERE court_id = @courtId)";
            AddParameter(command, "@courtId", courtId);
            return Convert.ToInt32(await command.ExecuteScalarAsync()) != 0;
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Cannot verify court history for {CourtId}", courtId);
            return null;
        }
        finally
        {
            if (openedHere && connection.State == ConnectionState.Open) await connection.CloseAsync();
        }
    }

    public virtual async Task<CurrentBookingResult> FindCurrentBookingAsync(int courtId, string bookingCode)
    {
        var connection = context.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        try
        {
            if (openedHere) await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.Transaction = context.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = """
                SELECT detail.id, TIMESTAMP(detail.booking_date, slot.end_time)
                FROM booking_details detail JOIN bookings booking ON booking.id = detail.booking_id
                JOIN time_slots slot ON slot.id = detail.time_slot_id
                WHERE detail.court_id = @courtId AND booking.booking_code = @bookingCode
                  AND UPPER(booking.status) = 'CONFIRMED'
                  AND TIMESTAMP(detail.booking_date, slot.start_time) <= @now
                  AND TIMESTAMP(detail.booking_date, slot.end_time) > @now
                ORDER BY detail.id LIMIT 2
                """;
            AddParameter(command, "@courtId", courtId);
            AddParameter(command, "@bookingCode", bookingCode);
            AddParameter(command, "@now", LocalNow);
            await using var reader = await command.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return new(true, null);
            var booking = new CurrentBooking(reader.GetInt32(0), reader.GetDateTime(1));
            if (await reader.ReadAsync()) return new(false, null);
            return new(true, booking);
        }
        catch (DbException exception)
        {
            logger.LogWarning(exception, "Cannot verify current booking for {CourtId}", courtId);
            return new(false, null);
        }
        finally
        {
            if (openedHere && connection.State == ConnectionState.Open) await connection.CloseAsync();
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
