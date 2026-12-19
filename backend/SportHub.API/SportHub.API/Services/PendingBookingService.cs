using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed record PendingBookingReceipt(
    int BookingId,
    string Status,
    DateTime? HoldExpiresAtUtc,
    string? DeadlineSource,
    int PriceRevision,
    decimal Subtotal,
    decimal Discount,
    decimal TotalAmount,
    string? VoucherCode,
    string? CancellationReason,
    DateTime ServerNowUtc);
public sealed record PendingVoucherQuote(
    int BookingId,
    int PriceRevision,
    decimal Subtotal,
    decimal Discount,
    decimal TotalAmount,
    string? VoucherCode,
    DateTime? HoldExpiresAtUtc);

public sealed class PendingBookingService(AppDbContext context, PendingBookingPolicy policy)
{
    public static void RequireOwner(Booking? booking, int userId)
    {
        if (booking == null)
        {
            throw new BookingRequestException(404, "Khong tim thay booking.");
        }
        if (booking.UserId != userId)
        {
            throw new BookingRequestException(403, "Ban khong so huu booking nay.");
        }
    }
    private Task<bool> HasSuccess(int bookingId) =>
        context.Payments.AnyAsync(payment => payment.BookingId == bookingId
        && payment.Status == PaymentStatus.Success);
    private async Task<Booking> OwnedAsync(int userId, int bookingId)
    {
        var booking = await context.Bookings.SingleOrDefaultAsync(item => item.Id == bookingId);
        RequireOwner(booking, userId);
        return booking!;
    }
    public async Task<PendingBookingReceipt> CancelAsync(int userId, int bookingId)
    {
        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await OwnedAsync(userId, bookingId);
        if (booking.BookingGroupId.HasValue)
        {
            throw new BookingRequestException(409, "Hay huy ca nhom dat san co dinh.");
        }
        if (string.Equals(
            booking.BookingType,
            "OPEN_PLAY",
            StringComparison.OrdinalIgnoreCase)
            && booking.Status == BookingStatus.Confirmed)
        {
            throw new BookingRequestException(
                403,
                "Chủ kèo không thể hủy buổi Open Play đã xác nhận thanh toán. Vui lòng liên hệ quản trị viên.",
                code: "HOST_CANNOT_CANCEL_OPEN_PLAY");
        }
        if (await HasSuccess(bookingId))
        {
            throw new BookingRequestException(409, "Don da thanh toan; can luong huy/hoan tien rieng.");
        }
        if (booking.Status == BookingStatus.Cancelled)
        {
            await ReleaseVoucherReservationAsync(context, booking.Id);
            await context.SaveChangesAsync();
            await scope.CommitAsync();
            return Receipt(booking);
        }
        if (booking.Status != BookingStatus.Pending)
        {
            throw new BookingRequestException(409, "Chi huy don PENDING chua thanh toan.");
        }
        await CloseAsync(booking, policy.IsExpired(booking) ? "HOLD_EXPIRED" : "CUSTOMER_CANCELLED");
        await context.SaveChangesAsync();
        await scope.CommitAsync();
        return Receipt(booking);
    }
    public async Task<int> SweepAsync(CancellationToken cancellationToken = default)
    {
        var now = policy.UtcNow;
        var ids = await context.Bookings
            .AsNoTracking()
            .Where(booking => booking.BookingGroupId == null
                && booking.Status == BookingStatus.Pending
                && booking.HoldExpiresAtUtc <= now
                && !booking.Payments.Any(payment => payment.Status == PaymentStatus.Success))
            .OrderBy(booking => booking.HoldExpiresAtUtc)
            .Select(booking => booking.Id)
            .Take(100)
            .ToListAsync(cancellationToken);
        var completed = 0;
        foreach (var bookingId in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
            var booking = await context.Bookings.SingleAsync(item => item.Id == bookingId, cancellationToken);
            if (booking.Status != BookingStatus.Pending || !policy.IsExpired(booking) || await HasSuccess(bookingId))
            {
                continue;
            }
            await CloseAsync(booking, "HOLD_EXPIRED");
            await context.SaveChangesAsync(cancellationToken);
            await scope.CommitAsync();
            completed++;
        }
        return completed;
    }
    private async Task CloseAsync(Booking booking, string reason)
    {
        booking.Status = BookingStatus.Cancelled;
        booking.CancellationReason = reason;
        booking.CancelledAtUtc = policy.UtcNow;
        await InvalidateAttemptsAsync(context, booking.Id, reason);
        await ReleaseVoucherReservationAsync(context, booking.Id);
    }
    public static async Task InvalidateAttemptsAsync(AppDbContext context, int bookingId, string reason)
    {
        var attempts = await context.Payments
            .Where(payment => payment.BookingId == bookingId
                && payment.Status == PaymentStatus.Pending)
            .ToListAsync();
        foreach (var attempt in attempts)
        {
            attempt.Status = PaymentStatus.Failed;
            attempt.InvalidationReason = reason;
        }
    }
    public static async Task ReleaseVoucherReservationAsync(AppDbContext context, int bookingId)
    {
        var reservations = context.VoucherReservations.Where(reservation => reservation.BookingId == bookingId);
        if (context.Database.IsRelational())
        {
            await reservations.ExecuteDeleteAsync();
        }
        else
        {
            context.VoucherReservations.RemoveRange(await reservations.ToListAsync());
        }
    }
    public async Task<PendingVoucherQuote> QuoteAsync(int userId, int bookingId, string? code)
    {
        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await OwnedAsync(userId, bookingId);
        await RequireEditableAsync(booking);
        var quote = await PriceAsync(userId, booking, code);
        return new(
            booking.Id,
            booking.PriceRevision,
            quote.Subtotal,
            quote.Discount,
            quote.TotalAmount,
            quote.VoucherCode,
            booking.HoldExpiresAtUtc);
    }
    public async Task<PendingBookingReceipt> ChangeVoucherAsync(
        int userId,
        int bookingId,
        string? code,
        int revision,
        decimal expectedTotal)
    {
        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await OwnedAsync(userId, bookingId);
        await RequireEditableAsync(booking);
        var normalized = BookingVoucherPricing.Normalize(code);
        if (revision != booking.PriceRevision)
        {
            if (revision == booking.PriceRevision - 1
                && normalized == booking.VoucherCode
                && expectedTotal == booking.TotalAmount)
            {
                return Receipt(booking);
            }
            throw new BookingRequestException(409, "Phien ban gia da thay doi. Hay bao gia va xac nhan lai.");
        }
        var quote = await PriceAsync(userId, booking, normalized);
        if (quote.TotalAmount != expectedTotal)
        {
            throw new BookingRequestException(409, "Tong moi da thay doi, can xac nhan lai.", quote.TotalAmount);
        }
        policy.RequireLive(booking);
        if (quote.VoucherId == booking.VoucherId
            && quote.VoucherCode == booking.VoucherCode
            && quote.TotalAmount == booking.TotalAmount
            && quote.Discount == booking.Discount)
        {
            return Receipt(booking);
        }
        await InvalidateAttemptsAsync(context, booking.Id, "PRICE_CHANGED");
        await ReleaseVoucherReservationAsync(context, booking.Id);
        booking.Subtotal = quote.Subtotal;
        booking.Discount = quote.Discount;
        booking.TotalAmount = quote.TotalAmount;
        booking.VoucherId = quote.VoucherId;
        booking.VoucherCode = quote.VoucherCode;
        booking.PriceRevision++;
        await BookingVoucherPricing.ReserveAsync(context, booking, policy.UtcNow);
        await context.SaveChangesAsync();
        await scope.CommitAsync();
        return Receipt(booking);
    }
    private async Task RequireEditableAsync(Booking booking)
    {
        if (await HasSuccess(booking.Id))
        {
            throw new BookingRequestException(409, "Don da thanh toan, khong the sua voucher.");
        }
        policy.RequireLive(booking);
    }
    private async Task<BookingQuote> PriceAsync(int userId, Booking booking, string? code)
    {
        var prices = await context.BookingDetails
            .Where(detail => detail.BookingId == booking.Id)
            .Select(detail => detail.Price)
            .ToListAsync();
        if (prices.Count == 0 || prices.Any(price => price < 0))
        {
            throw new BookingRequestException(409, "Chi tiet gia goc khong hop le.");
        }
        var normalized = BookingVoucherPricing.Normalize(code);
        if (normalized != null && context.Database.IsRelational())
        {
            var ids = await context.Vouchers
                .Where(voucher => voucher.Code.ToUpper() == normalized)
                .Select(voucher => voucher.Id).Order().ToListAsync();
            foreach (var id in ids)
            {
                await context.Vouchers
                    .FromSqlInterpolated($"SELECT * FROM Vouchers WHERE Id = {id} FOR UPDATE")
                    .AsNoTracking()
                    .ToListAsync();
            }
        }
        return await BookingVoucherPricing.QuoteAsync(context, prices.Sum(), normalized, userId, booking.Id);
    }
    private PendingBookingReceipt Receipt(Booking booking) =>
        new(
        booking.Id,
        policy.Status(booking),
        booking.HoldExpiresAtUtc.HasValue ? DateTime.SpecifyKind(booking.HoldExpiresAtUtc.Value, DateTimeKind.Utc) : null,
        booking.DeadlineSource,
        booking.PriceRevision,
        booking.Subtotal,
        booking.Discount,
        booking.TotalAmount,
        booking.VoucherCode,
        booking.CancellationReason,
        policy.UtcNow);
}
