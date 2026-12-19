using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed record BookingRefundReceipt(
    int Id,
    int BookingId,
    int PaymentId,
    decimal PaidAmount,
    decimal Amount,
    int Percentage,
    string PolicyVersion,
    string Reference,
    DateTime RefundedAtUtc,
    bool IsMock)
{
    public static BookingRefundReceipt From(BookingRefund refund) => new(refund.Id, refund.BookingId, refund.PaymentId,
        refund.PaidAmount, refund.Amount, refund.Percentage, refund.PolicyVersion, refund.Reference,
        DateTime.SpecifyKind(refund.RefundedAtUtc, DateTimeKind.Utc), refund.IsMock);
}
public sealed record BookingCancellationQuote(
    int BookingId,
    int PaymentId,
    decimal PaidAmount,
    int Percentage,
    decimal RefundAmount,
    decimal RetainedAmount,
    DateTime StartsAtUtc,
    DateTime PaidAtUtc,
    DateTime FreeUntilUtc,
    DateTime QuotedAtUtc,
    string PolicyVersion,
    bool CanRefund,
    string Reason);

public sealed class BookingCancellationService(AppDbContext context, BookingLifecycleService lifecycle,
    TimeProvider clock)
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
        if (requestId == Guid.Empty)
        {
            throw new BookingRequestException(400, "RequestId is required.");
        }
        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await RequireOwnerAsync(userId, bookingId);
        var saved = await context.BookingRefunds
            .AsNoTracking()
            .SingleOrDefaultAsync(refund => refund.BookingId == bookingId);
        if (saved != null)
        {
            return BookingRefundReceipt.From(saved);
        }
        var quote = await QuoteLockedAsync(booking);
        if (policyVersion != quote.PolicyVersion || expectedRefundAmount != quote.RefundAmount)
        {
            throw new BookingRequestException(409, "So tien/chinh sach hoan da thay doi. Hay lay bao gia moi va xac nhan lai.");
        }
        throw new BookingRequestException(409, "Thanh toán payOS không có hoàn tiền tự động. Vui lòng liên hệ quản trị để đối soát; chưa có khoản hoàn được xác nhận.");
    }

    private async Task<Booking> RequireOwnerAsync(int userId, int bookingId)
    {
        var booking = await context.Bookings.SingleOrDefaultAsync(booking => booking.Id == bookingId);
        if (booking == null)
        {
            throw new BookingRequestException(404, "Khong tim thay booking.");
        }
        if (booking.UserId != userId)
        {
            throw new BookingRequestException(403, "Ban khong so huu booking nay.");
        }
        return booking;
    }

    private async Task<BookingCancellationQuote> QuoteLockedAsync(Booking booking)
    {
        if (string.Equals(booking.BookingType, "OPEN_PLAY", StringComparison.OrdinalIgnoreCase))
        {
            throw new BookingRequestException(
                403,
                "Chủ kèo không thể hủy buổi Open Play đã xác nhận thanh toán. Vui lòng liên hệ quản trị viên.",
                code: "HOST_CANNOT_CANCEL_OPEN_PLAY");
        }
        if (booking.Status != BookingStatus.Confirmed)
        {
            throw new BookingRequestException(409, "Chi huy/hoan don CONFIRMED chua su dung; don PENDING dung thao tac huy don cho.");
        }
        var state = await lifecycle.ReadAsync(booking.Id);
        if (!state.IsKnown)
        {
            throw new BookingRequestException(409, "Khong xac minh duoc san va tat ca khung gio.");
        }
        var detailIds = state.Slots.Select(slot => slot.DetailId).ToList();
        if (await context.CourtUseSessions.AnyAsync(session => detailIds.Contains(session.BookingDetailId))
            || await context.BookingAttendances.AnyAsync(row => detailIds.Contains(row.BookingDetailId)
                && row.CheckedInAt != null))
        {
            throw new BookingRequestException(409, "Buoi choi da check-in/su dung, khong the huy/hoan truoc gio.");
        }
        var payments = await context.Payments
            .AsNoTracking()
            .Where(payment => payment.BookingId == booking.Id
                && payment.Status == PaymentStatus.Success)
            .ToListAsync();
        if (payments.Count != 1 || !payments[0].PaidAt.HasValue)
        {
            throw new BookingRequestException(409, "Can dung mot giao dich SUCCESS co thoi diem thanh toan de doi soat.");
        }
        var successful = payments[0];
        var paidAt = DateTime.SpecifyKind(successful.PaidAt!.Value, DateTimeKind.Utc);
        var startsAt = VenueClock.ToUtc(state.Slots.Min(slot => slot.StartsAt));
        var now = clock.GetUtcNow().UtcDateTime;
        var percentage = BookingRefundPolicy.Percentage(now, startsAt, paidAt);
        var amount = BookingRefundPolicy.Amount(successful.Amount, percentage);
        return new(booking.Id, successful.Id, successful.Amount, percentage, amount, successful.Amount - amount,
            startsAt, paidAt, paidAt.AddMinutes(BookingRefundPolicy.FreeWindowMinutes(paidAt, startsAt)), now,
            BookingRefundPolicy.Version, false,
            "Báo giá tham khảo; yêu cầu quản trị đối soát. Chưa có bằng chứng hoàn tiền thực tế.");
    }
}
