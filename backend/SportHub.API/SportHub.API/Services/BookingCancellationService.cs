using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed record BookingRefundReceipt(int Id, int BookingId, int PaymentId, decimal PaidAmount, decimal Amount,
    int Percentage, string PolicyVersion, string Reference, DateTime RefundedAtUtc, bool IsMock)
{
    public static BookingRefundReceipt From(BookingRefund refund) => new(refund.Id, refund.BookingId, refund.PaymentId,
        refund.PaidAmount, refund.Amount, refund.Percentage, refund.PolicyVersion, refund.Reference,
        DateTime.SpecifyKind(refund.RefundedAtUtc, DateTimeKind.Utc), refund.IsMock);
}
public sealed record BookingCancellationQuote(int BookingId, int PaymentId, decimal PaidAmount, int Percentage,
    decimal RefundAmount, decimal RetainedAmount, DateTime StartsAtUtc, DateTime PaidAtUtc, DateTime FreeUntilUtc,
    DateTime QuotedAtUtc, string PolicyVersion, bool MockEnabled, string Reason);

public sealed class BookingCancellationService(AppDbContext context, BookingLifecycleService lifecycle,
    MockPaymentOptions options, TimeProvider clock)
{
    public async Task<BookingCancellationQuote> QuoteAsync(int userId, int bookingId)
    {
        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await RequireOwnerAsync(userId, bookingId);
        return await QuoteLockedAsync(booking);
    }

    public async Task<BookingRefundReceipt> CancelAsync(int userId, int bookingId, Guid requestId,
        decimal expectedRefundAmount, string? policyVersion)
    {
        if (requestId == Guid.Empty) throw new BookingRequestException(400, "RequestId is required.");
        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await RequireOwnerAsync(userId, bookingId);
        var saved = await context.BookingRefunds.AsNoTracking().SingleOrDefaultAsync(refund => refund.BookingId == bookingId);
        if (saved != null) return BookingRefundReceipt.From(saved);
        var quote = await QuoteLockedAsync(booking);
        if (policyVersion != quote.PolicyVersion || expectedRefundAmount != quote.RefundAmount)
            throw new BookingRequestException(409, "So tien/chinh sach hoan da thay doi. Hay lay bao gia moi va xac nhan lai.");
        if (!quote.MockEnabled) throw new BookingRequestException(409, "Chi hoan mo phong khi mock dang bat va giao dich goc la mock.");
        if (await context.BookingRefunds.AnyAsync(refund => refund.RequestId == requestId.ToString("D")))
            throw new BookingRequestException(409, "RequestId da dung cho don khac.");
        var refund = new BookingRefund
        {
            BookingId = bookingId, PaymentId = quote.PaymentId, RequestId = requestId.ToString("D"),
            Reference = "MOCK-REFUND-" + Guid.NewGuid().ToString("N"), PolicyVersion = quote.PolicyVersion,
            PaidAmount = quote.PaidAmount, Amount = quote.RefundAmount, Percentage = quote.Percentage,
            RefundedAtUtc = quote.QuotedAtUtc, IsMock = true
        };
        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAtUtc = quote.QuotedAtUtc;
        booking.CancellationReason = "CUSTOMER_PAID_CANCELLED";
        var pending = await context.Payments.Where(payment => payment.BookingId == bookingId && payment.Status == PaymentStatus.Pending).ToListAsync();
        foreach (var payment in pending) { payment.Status = PaymentStatus.Failed; payment.InvalidationReason = "CUSTOMER_PAID_CANCELLED"; }
        context.BookingRefunds.Add(refund);
        await context.SaveChangesAsync();
        await scope.CommitAsync();
        return BookingRefundReceipt.From(refund);
    }

    private async Task<Booking> RequireOwnerAsync(int userId, int bookingId)
    {
        var booking = await context.Bookings.SingleOrDefaultAsync(booking => booking.Id == bookingId);
        if (booking == null) throw new BookingRequestException(404, "Khong tim thay booking.");
        if (booking.UserId != userId) throw new BookingRequestException(403, "Ban khong so huu booking nay.");
        return booking;
    }

    private async Task<BookingCancellationQuote> QuoteLockedAsync(Booking booking)
    {
        if (booking.Status != BookingStatus.Confirmed)
            throw new BookingRequestException(409, "Chi huy/hoan don CONFIRMED chua su dung; don PENDING dung thao tac huy don cho.");
        var state = await lifecycle.ReadAsync(booking.Id);
        if (!state.IsKnown) throw new BookingRequestException(409, "Khong xac minh duoc san va tat ca khung gio.");
        var detailIds = state.Slots.Select(slot => slot.DetailId).ToList();
        if (await context.CourtUseSessions.AnyAsync(session => detailIds.Contains(session.BookingDetailId))
            || await context.BookingAttendances.AnyAsync(row => detailIds.Contains(row.BookingDetailId) && row.CheckedInAt != null))
            throw new BookingRequestException(409, "Buoi choi da check-in/su dung, khong the huy/hoan truoc gio.");
        var payments = await context.Payments.AsNoTracking().Where(payment => payment.BookingId == booking.Id && payment.Status == PaymentStatus.Success).ToListAsync();
        if (payments.Count != 1 || !payments[0].PaidAt.HasValue)
            throw new BookingRequestException(409, "Can dung mot giao dich SUCCESS co thoi diem thanh toan de doi soat.");
        var successful = payments[0];
        var paidAt = DateTime.SpecifyKind(successful.PaidAt!.Value, DateTimeKind.Utc);
        var startsAt = DateTime.SpecifyKind(state.Slots.Min(slot => slot.StartsAt).AddHours(-7), DateTimeKind.Utc);
        var now = clock.GetUtcNow().UtcDateTime;
        var percentage = BookingRefundPolicy.Percentage(now, startsAt, paidAt);
        var amount = BookingRefundPolicy.Amount(successful.Amount, percentage);
        return new(booking.Id, successful.Id, successful.Amount, percentage, amount, successful.Amount - amount,
            startsAt, paidAt, paidAt.AddMinutes(BookingRefundPolicy.FreeWindowMinutes(paidAt, startsAt)), now,
            BookingRefundPolicy.Version, options.Enabled && successful.IsMock,
            "Hoan tien mo phong theo A-20261110, tinh tren tien thuc tra sau voucher; luot voucher da dung khong duoc hoan lai.");
    }
}
