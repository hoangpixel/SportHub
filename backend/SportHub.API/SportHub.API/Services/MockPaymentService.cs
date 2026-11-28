
using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed record MockPaymentOptions(bool Enabled);
public sealed record PaymentAttemptReceipt(int Id, string Status, decimal Amount, bool IsMock, DateTime? PaidAt)
{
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
    bool MockEnabled, PaymentAttemptReceipt? Payment)
{
    public bool PayOSEnabled { get; init; }
    public BookingRefundReceipt? Refund { get; init; }
    public DateTime? HoldExpiresAtUtc { get; init; }
    public DateTime ServerNowUtc { get; init; }
    public string? DeadlineSource { get; init; }
    public string? CancellationReason { get; init; }
    public int PriceRevision { get; init; }
}

public sealed class MockPaymentService(AppDbContext context, MockPaymentOptions options, PendingBookingPolicy? pendingPolicy = null, PayOSPaymentOptions? payOSOptions = null)
{
    private readonly PendingBookingPolicy policy = pendingPolicy ?? PendingBookingPolicy.Default;

    public async Task<BookingPaymentReceipt> GetAsync(int userId, int bookingId)
    {
        await using var snapshot = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead) : null;
        var booking = await context.Bookings.AsNoTracking().Include(booking => booking.Payments).AsSingleQuery()
            .SingleOrDefaultAsync(booking => booking.Id == bookingId);
        RequireOwner(booking, userId);
        var payment = booking!.Payments.OrderByDescending(payment => payment.Status == PaymentStatus.Success)
            .ThenByDescending(payment => payment.Id).FirstOrDefault();
        var refund = await context.BookingRefunds.AsNoTracking().SingleOrDefaultAsync(refund => refund.BookingId == bookingId);
        var receipt = Receipt(booking, payment) with { Refund = refund == null ? null : BookingRefundReceipt.From(refund) };
        if (snapshot != null) await snapshot.CommitAsync();
        return receipt;
    }

    public Task<BookingPaymentReceipt> StartAsync(int userId, int bookingId, Guid requestId, int? priceRevision = null, decimal? expectedTotal = null)
    {
        RequireMock();
        if (requestId == Guid.Empty) throw new BookingRequestException(400, "Ma yeu cau thanh toan khong hop le.");
        return WriteAsync(userId, bookingId, async booking =>
        {
            var key = requestId.ToString("D");
            var existing = await context.Payments.SingleOrDefaultAsync(payment => payment.BookingId == bookingId && payment.RequestId == key);
            if (existing != null)
            {
                RequireCurrentAttempt(booking, existing);
                if (existing.Status != PaymentStatus.Success) await RequirePayableAsync(booking);
                return existing;
            }
            var success = await context.Payments.SingleOrDefaultAsync(payment => payment.BookingId == bookingId && payment.Status == PaymentStatus.Success);
            if (success != null) return success;
            await RequirePayableAsync(booking);
            if ((priceRevision.HasValue && priceRevision != booking.PriceRevision) || (expectedTotal.HasValue && expectedTotal != booking.TotalAmount))
                throw new BookingRequestException(409, "Gia/phien ban da thay doi. Hay tai lai va xac nhan tong moi.");
            var pending = await context.Payments.FirstOrDefaultAsync(payment => payment.BookingId == bookingId && payment.Status == PaymentStatus.Pending);
            if (pending != null)
            {
                RequireCurrentAttempt(booking, pending);
                if (!pending.IsMock) throw new BookingRequestException(409, "Don dang co giao dich khong phai mo phong.");
                return pending;
            }
            var attempt = new Payment
            {
                BookingId = bookingId, Amount = booking.TotalAmount, RequestId = key, IsMock = true, PriceRevision = booking.PriceRevision,
                PaymentMethod = PaymentMethod.BankTransfer, Status = PaymentStatus.Pending
            };
            context.Payments.Add(attempt);
            return attempt;
        });
    }

    public Task<BookingPaymentReceipt> CompleteAsync(int userId, int bookingId, int paymentId, string? result)
    {
        RequireMock();
        if (result is not ("SUCCESS" or "FAILED")) throw new BookingRequestException(400, "Chi chap nhan SUCCESS hoac FAILED mo phong.");
        return WriteAsync(userId, bookingId, async booking =>
        {
            var payment = await context.Payments.SingleOrDefaultAsync(payment => payment.Id == paymentId && payment.BookingId == bookingId);
            if (payment == null) throw new BookingRequestException(404, "Khong tim thay lan thanh toan.");
            if (!payment.IsMock) throw new BookingRequestException(409, "Khong duoc mo phong ket qua giao dich that.");
            RequireCurrentAttempt(booking, payment);
            var success = await context.Payments.SingleOrDefaultAsync(attempt => attempt.BookingId == bookingId && attempt.Status == PaymentStatus.Success);
            if (success != null) return success;
            if (payment.Status == PaymentStatus.Failed) return payment;
            await RequirePayableAsync(booking);
            if (payment.Amount != booking.TotalAmount) throw new BookingRequestException(409, "So tien giao dich khong khop snapshot don.");
            if (result == "FAILED")
            {
                payment.Status = PaymentStatus.Failed;
                return payment;
            }
            if (booking.VoucherId.HasValue)
            {
                var voucherId = booking.VoucherId.Value;
                Voucher? voucher;
                if (context.Database.IsRelational())
                    voucher = await context.Vouchers.FromSqlInterpolated($"SELECT * FROM Vouchers WHERE Id = {voucherId} FOR UPDATE").SingleOrDefaultAsync();
                else
                    voucher = await context.Vouchers.SingleOrDefaultAsync(voucher => voucher.Id == voucherId);
                if (voucher == null) throw new BookingRequestException(409, "Voucher cua don khong con ton tai.");
                if (await context.VoucherUsages.AnyAsync(usage => usage.BookingId == bookingId))
                    throw new BookingRequestException(409, "Don da co usage nhung chua co thanh toan thanh cong; can doi soat.");
                var used = await context.VoucherUsages.CountAsync(usage => usage.VoucherId == voucherId);
                if (voucher.UsageLimit <= used)
                    throw new BookingRequestException(409, "Voucher da het luot su dung. Chua hoan tat thanh toan; don van PENDING.");
                context.VoucherUsages.Add(new VoucherUsage
                {
                    BookingId = bookingId, VoucherId = voucherId, UserId = userId, UsedAt = CourtUsageReader.LocalNow
                });
            }
            await RequirePayableAsync(booking);
            payment.Status = PaymentStatus.Success;
            var paidAt = DateTime.UtcNow;
            payment.PaidAt = new DateTime(paidAt.Ticks - paidAt.Ticks % 10, DateTimeKind.Utc);
            booking.Status = BookingStatus.Confirmed;
            return payment;
        });
    }

    private async Task<BookingPaymentReceipt> WriteAsync(int userId, int bookingId, Func<Booking, Task<Payment>> action)
    {
        await using var scope = await BookingMutationLock.BeginAsync(context, bookingId);
        var booking = await context.Bookings.SingleOrDefaultAsync(booking => booking.Id == bookingId);
        RequireOwner(booking, userId);
        if (booking!.Status is BookingStatus.Cancelled or BookingStatus.Rejected)
            throw new BookingRequestException(409, "Don da huy/het han/bi tu choi, khong the thanh toan.");
        if (booking.TotalAmount < 0 || booking.Discount < 0 || booking.Subtotal - booking.Discount != booking.TotalAmount)
            throw new BookingRequestException(409, "Snapshot tien cua don khong hop le.");
        if (booking.Status == BookingStatus.Pending) policy.RequireLive(booking);
        var payment = await action(booking);
        await context.SaveChangesAsync(); await scope.CommitAsync();
        return Receipt(booking, payment);
    }

    private static void RequireCurrentAttempt(Booking booking, Payment payment)
    {
        if (payment.PriceRevision != booking.PriceRevision || payment.InvalidationReason != null)
            throw new BookingRequestException(409, "Lan thanh toan da bi vo hieu do don/gia thay doi. Hay tai lai va tao lan moi.");
    }

    private BookingPaymentReceipt Receipt(Booking booking, Payment? payment)
    {
        return new(booking.Id, booking.BookingCode, policy.Status(booking, payment?.Status == PaymentStatus.Success), booking.BookingDate,
            booking.Subtotal, booking.Discount, booking.TotalAmount, booking.VoucherCode, options.Enabled,
            payment == null ? null : new(payment.Id, payment.Status.ToString().ToUpperInvariant(), payment.Amount, payment.IsMock,
                payment.PaidAt.HasValue ? DateTime.SpecifyKind(payment.PaidAt.Value, DateTimeKind.Utc) : null)
                { PriceRevision = payment.PriceRevision, InvalidationReason = payment.InvalidationReason,
                    OrderCode = payment.OrderCode, PaymentLinkId = payment.PaymentLinkId, CheckoutUrl = payment.CheckoutUrl,
                    QrCode = payment.QrCode, ExpiresAtUtc = payment.PaymentExpiresAtUtc.HasValue ? DateTime.SpecifyKind(payment.PaymentExpiresAtUtc.Value, DateTimeKind.Utc) : null,
                    IsDemo = payment.IsDemo, ReceivedAmount = payment.ReceivedAmount, ReconciliationReason = payment.ReconciliationReason })
        {
            PayOSEnabled = payOSOptions?.Enabled ?? false,
            HoldExpiresAtUtc = booking.HoldExpiresAtUtc.HasValue ? DateTime.SpecifyKind(booking.HoldExpiresAtUtc.Value, DateTimeKind.Utc) : null,
            DeadlineSource = booking.DeadlineSource, ServerNowUtc = policy.UtcNow, PriceRevision = booking.PriceRevision, CancellationReason = booking.CancellationReason
        };
    }

    private static void RequireOwner(Booking? booking, int userId)
    {
        if (booking == null) throw new BookingRequestException(404, "Khong tim thay don.");
        if (booking.UserId != userId) throw new BookingRequestException(403, "Ban khong so huu don nay.");
    }

    internal async Task RequirePayableAsync(Booking booking)
    {
        policy.RequireLive(booking);
        var details = await context.BookingDetails.AsNoTracking().Where(detail => detail.BookingId == booking.Id).ToListAsync();
        var slotIds = details.Select(detail => detail.TimeSlotId).ToList();
        var slots = await context.TimeSlots.AsNoTracking().Where(slot => slotIds.Contains(slot.Id)).ToDictionaryAsync(slot => slot.Id);
        if (details.Count == 0 || details.Any(detail => !slots.ContainsKey(detail.TimeSlotId)
                || detail.Date + slots[detail.TimeSlotId].StartTime <= CourtUsageReader.LocalNow))
            throw new BookingRequestException(409, "Don khong con khung gio hop le de thanh toan.");
    }

    private void RequireMock()
    {
        if (!options.Enabled) throw new BookingRequestException(404, "Thanh toan mo phong da tat.");
    }
}

