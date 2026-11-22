using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SportHub.API.Data;
using SportHub.API.DTOs;

namespace SportHub.API.Services;

public record CourtBookingReceipt(int Id, string BookingCode, string Status, decimal TotalAmount);
public record ExistingCourtBooking(CourtBookingReceipt Receipt, int UserId, DateTime Date, string? Note, IReadOnlyList<int> Slots, int CourtId);

public class CourtBookingStore(AppDbContext context)
{
    private DbCommand Command(string sql, params (string Name, object? Value)[] parameters)
    {
        if (context.Database.CurrentTransaction == null) throw new InvalidOperationException("Booking operations require an active transaction.");
        var command = context.Database.GetDbConnection().CreateCommand();
        command.Transaction = context.Database.CurrentTransaction.GetDbTransaction();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }
        return command;
    }

    public virtual async Task<ExistingCourtBooking?> FindAsync(string code)
    {
        await using var command = Command("""
            SELECT booking.id, booking.user_id, booking.booking_date, booking.status, booking.total_amount, booking.note,
                detail.court_id, detail.time_slot_id
            FROM bookings booking JOIN booking_details detail ON detail.booking_id = booking.id
            WHERE booking.booking_code = @code ORDER BY detail.time_slot_id
            """, ("@code", code));
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync()) return null;
        var receipt = new CourtBookingReceipt(reader.GetInt32(0), code, reader.GetString(3), reader.GetDecimal(4));
        var userId = reader.GetInt32(1);
        var date = reader.GetDateTime(2);
        var note = reader.IsDBNull(5) ? null : reader.GetString(5);
        var courtId = reader.GetInt32(6);
        var slots = new List<int> { reader.GetInt32(7) };
        while (await reader.ReadAsync())
        {
            if (reader.GetInt32(6) != courtId) courtId = -1;
            slots.Add(reader.GetInt32(7));
        }
        return new(receipt, userId, date, note, slots, courtId);
    }

    public virtual async Task<CourtBookingReceipt> CreateAsync(int userId, int courtId, DateTime date, string code, string? note, IReadOnlyList<CourtBaseSlotDto> slots)
    {
        var total = slots.Sum(slot => slot.Price);
        await using (var insert = Command("""
            INSERT INTO bookings (user_id, booking_code, booking_date, subtotal, discount_amount, total_amount, status, booking_type, note, created_at)
            VALUES (@userId, @code, @date, @total, 0, @total, 'PENDING', 'PRIVATE', @note, UTC_TIMESTAMP())
            """, ("@userId", userId), ("@code", code), ("@date", date), ("@total", total), ("@note", note)))
            await insert.ExecuteNonQueryAsync();
        await using var identity = Command("SELECT LAST_INSERT_ID()");
        var bookingId = Convert.ToInt32(await identity.ExecuteScalarAsync());
        foreach (var slot in slots)
        {
            await using var detail = Command("""
                INSERT INTO booking_details (booking_id, court_id, time_slot_id, booking_date, unit_price, created_at)
                VALUES (@bookingId, @courtId, @slotId, @date, @price, UTC_TIMESTAMP())
                """, ("@bookingId", bookingId), ("@courtId", courtId), ("@slotId", slot.TimeSlotId), ("@date", date), ("@price", slot.Price));
            await detail.ExecuteNonQueryAsync();
        }
        return new(bookingId, code, "PENDING", total);
    }

    public virtual async Task<bool> TransitionAsync(int id, string status)
    {
        await using var command = Command("UPDATE bookings SET status = @status, updated_at = UTC_TIMESTAMP() WHERE id = @id AND status = 'PENDING'", ("@status", status), ("@id", id));
        return await command.ExecuteNonQueryAsync() == 1;
    }
}
