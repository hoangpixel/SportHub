using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.DTOs.Booking;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed class BookingRequestException(int statusCode, string message, decimal? currentTotal = null) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public decimal? CurrentTotal { get; } = currentTotal;
}

public record PrivateBookingResult(CourtBookingReceipt Receipt, bool Replayed);

public class PrivateBookingWriter(AppDbContext context, CourtUsageReader usage, CourtBookingStore store)
{
    private static readonly SemaphoreSlim[] CourtGates = Enumerable.Range(0, 256).Select(index => new SemaphoreSlim(1, 1)).ToArray();

    public async Task<BookingQuote> QuoteAsync(int userId, CreateBookingRequest request)
    {
        await ValidateAsync(userId, request);
        var slots = await ReadSlotsAsync(request);
        return await BookingVoucherPricing.QuoteAsync(context, slots.Sum(slot => slot.Price), request.VoucherCode);
    }

    private async Task ValidateAsync(int userId, CreateBookingRequest request)
    {
        if (!await context.Users.AnyAsync(user => user.Id == userId && user.Status == UserStatus.Active))
            throw new BookingRequestException(403, "Tai khoan khong hoat dong.");
        if (request.CourtId <= 0 || request.Date.TimeOfDay != TimeSpan.Zero || request.Date.Year >= 9999
            || request.RequestId == Guid.Empty || request.TimeSlotIds == null || request.TimeSlotIds.Count is < 1 or > 24
            || request.TimeSlotIds.Any(id => id <= 0) || request.TimeSlotIds.Distinct().Count() != request.TimeSlotIds.Count
            || request.Note?.Length > 500 || request.ExpectedTotal is < 0 or > 9999999999.99m)
            throw new BookingRequestException(400, "Ngay, khung gio, ghi chu hoac ma yeu cau khong hop le.");
    }

    private async Task<List<SportHub.API.DTOs.CourtBaseSlotDto>> ReadSlotsAsync(CreateBookingRequest request)
    {
        var baseSlots = await CourtPricing.GetSlotsAsync(context, request.CourtId, request.Date);
        if (baseSlots == null) throw new BookingRequestException(404, "Khong tim thay san hoat dong.");
        var configuredSlots = await context.TimeSlots.Where(slot => request.TimeSlotIds.Contains(slot.Id))
            .OrderBy(slot => slot.StartTime).ThenBy(slot => slot.EndTime).ToListAsync();
        if (configuredSlots.Count != request.TimeSlotIds.Count || configuredSlots.Any(slot => slot.Status != "ACTIVE"
            || slot.StartTime < TimeSpan.Zero || slot.StartTime >= slot.EndTime || slot.EndTime > TimeSpan.FromDays(1)))
            throw new BookingRequestException(409, "Khung gio khong hoat dong hoac co khoang thoi gian khong hop le.");
        if (configuredSlots.Skip(1).Where((slot, index) => slot.StartTime < configuredSlots[index].EndTime).Any())
            throw new BookingRequestException(409, "Cac khung gio duoc chon khong duoc chong lan. Co the chon cac khung gio lien nhau.");
        var slots = baseSlots.Where(slot => request.TimeSlotIds.Contains(slot.TimeSlotId)).OrderBy(slot => slot.StartTime).ToList();
        if (slots.Count != request.TimeSlotIds.Count || slots.Any(slot => request.Date + slot.StartTime <= CourtUsageReader.LocalNow))
            throw new BookingRequestException(409, "Khung gio khong con hop le hoac da qua.");
        var occupancy = await usage.ReadAsync(request.CourtId, request.Date, request.Date.AddDays(1));
        if (!occupancy.IsKnown) throw new BookingRequestException(503, CourtUsageReader.UnavailableMessage);
        if (slots.Any(slot => occupancy.Reservations.Any(reservation => request.Date + slot.StartTime < reservation.End && request.Date + slot.EndTime > reservation.Start)))
            throw new BookingRequestException(409, "San da co Booking/Match trong khung gio nay.");
        if (slots.Any(slot => slot.Price < 0)) throw new BookingRequestException(409, "Gia san khong hop le.");
        return slots;
    }

    public async Task<PrivateBookingResult> CreateAsync(int userId, CreateBookingRequest request, int? createdByUserId = null)
    {
        await ValidateAsync(userId, request);
        if (createdByUserId.HasValue && !await context.Users.AnyAsync(user => user.Id == createdByUserId && user.Status == UserStatus.Active))
            throw new BookingRequestException(403, "Tai khoan lap phieu khong hoat dong.");
        var voucherCode = BookingVoucherPricing.Normalize(request.VoucherCode);
        var gate = context.Database.IsRelational() ? null : CourtGates[request.CourtId % CourtGates.Length];
        if (gate != null) await gate.WaitAsync();
        try
        {
            await using var transaction = await CourtWriteLock.BeginAsync(context, request.CourtId);
            var code = "SH" + request.RequestId.ToString("N");
            var existing = await store.FindAsync(code);
            if (existing != null)
            {
                if (existing.UserId != userId || (existing.CreatedByUserId ?? existing.UserId) != (createdByUserId ?? userId)
                    || existing.CourtId != request.CourtId || existing.Date != request.Date
                    || existing.Note != request.Note || existing.RequestVoucherCode != voucherCode
                    || (request.ExpectedTotal.HasValue && existing.RequestTotalAmount != request.ExpectedTotal)
                    || !existing.Slots.Order().SequenceEqual(request.TimeSlotIds.Order()))
                    throw new BookingRequestException(409, "Ma yeu cau da duoc dung cho noi dung khac.");
                return new(existing.Receipt, true);
            }
            var slots = await ReadSlotsAsync(request);
            var quote = await BookingVoucherPricing.QuoteAsync(context, slots.Sum(slot => slot.Price), voucherCode);
            if (request.ExpectedTotal.HasValue && quote.TotalAmount != request.ExpectedTotal)
                throw new BookingRequestException(409, "Gia da thay doi. Hay tai lai va xac nhan gia moi.", quote.TotalAmount);
            var receipt = createdByUserId.HasValue
                ? await store.CreateForCustomerAsync(userId, createdByUserId.Value, request.CourtId, request.Date, code, request.Note, slots, quote)
                : await store.CreateAsync(userId, request.CourtId, request.Date, code, request.Note, slots, quote);
            if (transaction != null) await transaction.CommitAsync();
            return new(receipt, false);
        }
        finally
        {
            gate?.Release();
        }
    }
}

