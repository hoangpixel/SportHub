using SportHub.API.Data;
using SportHub.API.DTOs.Booking;

namespace SportHub.API.Services;

public class BookingService(
    AppDbContext context,
    CourtUsageReader usage,
    PrivateBookingWriter writer) : IBookingService
{
    public async Task<BookingResponse> CreateBookingAsync(int userId, CreateBookingRequest request)
    {
        var result = await writer.CreateAsync(userId, request);
        var receipt = result.Receipt;
        return new BookingResponse
        {
            Id = receipt.Id,
            BookingCode = receipt.BookingCode,
            UserId = userId,
            BookingDate = request.Date,
            Status = receipt.Status,
            Subtotal = receipt.Subtotal,
            Discount = receipt.Discount,
            TotalAmount = receipt.TotalAmount,
            VoucherCode = receipt.VoucherCode,
            HoldExpiresAtUtc = receipt.HoldExpiresAtUtc,
            PriceRevision = receipt.PriceRevision,
            ContactPhone = receipt.ContactPhone
        };
    }

    public async Task<AvailabilityResponse> GetAvailabilityAsync(int courtId, DateTime date)
    {
        if (date.TimeOfDay != TimeSpan.Zero || date.Date < CourtUsageReader.LocalNow.Date || date.Year >= 9999)
        {
            throw new BookingRequestException(400, "Ngay tra cuu khong hop le.");
        }
        var slots = await CourtPricing.GetSlotsAsync(context, courtId, date);
        if (slots == null)
        {
            throw new BookingRequestException(404, "Khong tim thay san.");
        }
        var occupancy = await usage.ReadAsync(courtId, date, date.AddDays(1));
        if (!occupancy.IsKnown)
        {
            throw new BookingRequestException(503, CourtUsageReader.UnavailableMessage);
        }
        return new AvailabilityResponse
        {
            CourtId = courtId,
            Date = date,
            Slots = slots
                .Select(slot => new AvailabilitySlotResponse
                {
                    TimeSlotId = slot.TimeSlotId,
                    Price = slot.Price,
                    IsAvailable = date + slot.StartTime > CourtUsageReader.LocalNow
                    && !occupancy.Reservations.Any(reservation => date + slot.StartTime < reservation.End
                        && date + slot.EndTime > reservation.Start)
                })
                .ToList()
        };
    }
}
