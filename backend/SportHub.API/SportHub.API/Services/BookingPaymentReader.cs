using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
namespace SportHub.API.Services;

public sealed record PaymentAttemptReceipt(
    int Id,
    string Status,
    decimal Amount,
    bool IsMock,
    DateTime? PaidAt)
{
    public string? Provider { get; init; }
    public long? OrderCode { get; init; }
    public string? PaymentLinkId { get; init; }
    public string? CheckoutUrl { get; init; }
    public string? QrCode { get; init; }
    public DateTime? ExpiresAtUtc { get; init; }
    public bool IsDemo { get; init; }
    public decimal ReceivedAmount { get; init; }
    public string? ReconciliationReason { get; init; }
    public int PriceRevision { get; init; }
    public string? InvalidationReason { get; init; }
}
public sealed record BookingPaymentReceipt(int BookingId, string? BookingCode, string BookingStatus,
    DateTime BookingDate, decimal Subtotal, decimal Discount, decimal TotalAmount, string? VoucherCode,
    PaymentAttemptReceipt? Payment)
{
    public bool PayOSEnabled { get; init; }
    public string? OnlinePaymentUnavailableReason { get; init; }
    public BookingRefundReceipt? Refund { get; init; }
    public DateTime? HoldExpiresAtUtc { get; init; }
    public DateTime ServerNowUtc { get; init; }
    public string? DeadlineSource { get; init; }
    public string? CancellationReason { get; init; }
    public int PriceRevision { get; init; }
}


public sealed class BookingPaymentReader(
    AppDbContext context,
    PendingBookingPolicy? pendingPolicy = null,
    PayOSPaymentOptions? payOSOptions = null,
    CourtUsageReader? usage = null)
{
    private readonly PendingBookingPolicy policy = pendingPolicy ?? PendingBookingPolicy.Default;
    public async Task<BookingPaymentReceipt> GetAsync(int userId, int bookingId)
    {
        var booking = await context.Bookings
            .AsNoTracking()
            .Include(x => x.Payments)
            .SingleOrDefaultAsync(x => x.Id == bookingId);
        RequireOwner(booking, userId);
        return await BuildReceiptAsync(booking!);
    }

    internal async Task<BookingPaymentReceipt> GetForAdminAsync(int bookingId)
    {
        var booking = await context.Bookings
            .AsNoTracking()
            .Include(x => x.Payments)
            .SingleOrDefaultAsync(x => x.Id == bookingId)
            ?? throw new BookingRequestException(404, "Khong tim thay don.");
        return await BuildReceiptAsync(booking);
    }

    private async Task<BookingPaymentReceipt> BuildReceiptAsync(Booking booking)
    {
        var payment = booking.Payments
            .OrderByDescending(x => x.Status == PaymentStatus.Success)
            .ThenByDescending(x => x.Id)
            .FirstOrDefault();
        var refund = await context.BookingRefunds
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.BookingId == booking.Id);
        var receipt = Receipt(booking, payment) with { Refund = refund == null ? null : BookingRefundReceipt.From(refund) };
        return receipt with { Payment = receipt.Payment == null ? null : receipt.Payment with { Provider = payment!.OrderCode.HasValue ? "PAYOS" : "HISTORICAL", QrCode = payment.OrderCode.HasValue ? receipt.Payment.QrCode : null, CheckoutUrl = payment.OrderCode.HasValue ? receipt.Payment.CheckoutUrl : null } };
    }
    private BookingPaymentReceipt Receipt(Booking booking, Payment? payment)
    {
        return new(
            booking.Id,
            booking.BookingCode,
            policy.Status(booking, payment?.Status == PaymentStatus.Success),
            booking.BookingDate,
            booking.Subtotal,
            booking.Discount,
            booking.TotalAmount,
            booking.VoucherCode,
            payment == null ? null : new(
                payment.Id,
                payment.Status.ToString().ToUpperInvariant(),
                payment.Amount,
                payment.IsMock,
                payment.PaidAt.HasValue ? DateTime.SpecifyKind(payment.PaidAt.Value, DateTimeKind.Utc) : null)
            {
                PriceRevision = payment.PriceRevision,
                InvalidationReason = payment.InvalidationReason,
                OrderCode = payment.OrderCode,
                PaymentLinkId = payment.PaymentLinkId,
                CheckoutUrl = payment.CheckoutUrl,
                QrCode = payment.QrCode,
                ExpiresAtUtc = payment.PaymentExpiresAtUtc.HasValue ? DateTime.SpecifyKind(payment.PaymentExpiresAtUtc.Value, DateTimeKind.Utc) : null,
                IsDemo = payment.IsDemo,
                ReceivedAmount = payment.ReceivedAmount,
                ReconciliationReason = payment.ReconciliationReason
            })
        {
            PayOSEnabled = payOSOptions?.Enabled ?? false,
            OnlinePaymentUnavailableReason = payOSOptions?.Enabled == true ? null : "Thanh toán online chưa được cấu hình. Vui lòng liên hệ SportHub.",
            HoldExpiresAtUtc = booking.HoldExpiresAtUtc.HasValue ? DateTime.SpecifyKind(booking.HoldExpiresAtUtc.Value, DateTimeKind.Utc) : null,
            DeadlineSource = booking.DeadlineSource,
            ServerNowUtc = policy.UtcNow,
            PriceRevision = booking.PriceRevision,
            CancellationReason = booking.CancellationReason
        };
    }

    private static void RequireOwner(Booking? booking, int userId)
    {
        if (booking == null)
        {
            throw new BookingRequestException(404, "Khong tim thay don.");
        }
        if (booking.UserId != userId)
        {
            throw new BookingRequestException(403, "Ban khong so huu don nay.");
        }
    }

    internal async Task RequirePayableAsync(Booking booking)
    {
        policy.RequireLive(booking);
        var details = await context.BookingDetails
            .AsNoTracking()
            .Where(detail => detail.BookingId == booking.Id)
            .ToListAsync();
        var slotIds = details.Select(detail => detail.TimeSlotId).ToList();
        var slots = await context.TimeSlots
            .AsNoTracking()
            .Where(slot => slotIds.Contains(slot.Id))
            .ToDictionaryAsync(slot => slot.Id);
        if (details.Count == 0 || details.Any(detail => !slots.ContainsKey(detail.TimeSlotId)
            || detail.Date + slots[detail.TimeSlotId].StartTime <= CourtUsageReader.LocalNow))
        {
            throw new BookingRequestException(409, "Don khong con khung gio hop le de thanh toan.");
        }
        if (usage != null)
        {
            foreach (var detail in details)
            {
                var start = detail.Date.Date + slots[detail.TimeSlotId].StartTime;
                var end = detail.Date.Date + slots[detail.TimeSlotId].EndTime;
                var occupancy = await usage.ReadAsync(detail.CourtId, start, end);
                if (!occupancy.IsKnown)
                {
                    throw new BookingRequestException(503, CourtUsageReader.UnavailableMessage);
                }                // The live booking itself occupies one interval. Any other overlapping
                // booking/match/session must prevent accepting money for this slot.
                if (occupancy.Reservations.Count(x => x.Start < end && x.End > start) > 1)
                {
                    throw new BookingRequestException(409, "Khung giờ có giao dịch hoặc lượt sử dụng khác; cần đối soát.");
                }
            }
        }
    }


}
