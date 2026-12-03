using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PayOS.Models.Webhooks;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed class PayOSPaymentService(AppDbContext context, PayOSPaymentOptions options, IPayOSGateway gateway,
    PendingBookingPolicy policy, BookingPaymentReader receipts, ILogger<PayOSPaymentService> logger)
{
    public async Task<BookingPaymentReceipt> StartAsync(int userId, int bookingId, int? revision, decimal? expectedTotal)
    {
        if (!options.Enabled) throw new BookingRequestException(404, "payOS chua duoc cau hinh.");
        int paymentId;
        // Persist intent before contacting payOS, so a timeout/crash reuses the same orderCode.
        await using (var scope = await BookingMutationLock.BeginAsync(context, bookingId))
        {
            var booking = await context.Bookings.SingleOrDefaultAsync(b => b.Id == bookingId);
            PendingBookingService.RequireOwner(booking, userId);
            if (await context.Payments.AnyAsync(p => p.BookingId == bookingId && p.Status == PaymentStatus.Success))
                throw new BookingRequestException(409, "Don da thanh toan.");
            if (await context.Payments.AnyAsync(p => p.BookingId == bookingId && p.OrderCode != null
                && p.ReceivedAmount > 0 && p.ReconciliationReason != null))
                throw new BookingRequestException(409, "Don da nhan tien can doi soat. Khong chuyen them; vui long lien he SportHub.");
            await receipts.RequirePayableAsync(booking!);
            if (booking!.Subtotal < 0 || booking.Discount < 0 || booking.TotalAmount < 0
                || booking.Subtotal - booking.Discount != booking.TotalAmount
                || (revision.HasValue && revision != booking.PriceRevision) || (expectedTotal.HasValue && expectedTotal != booking.TotalAmount))
                throw new BookingRequestException(409, "Gia don da thay doi hoac khong hop le. Hay tai lai.");
            var attempt = await context.Payments.Where(p => p.BookingId == bookingId && p.Status == PaymentStatus.Pending)
                .OrderByDescending(p => p.Id).FirstOrDefaultAsync();
            if (attempt != null && (attempt.IsMock || !attempt.OrderCode.HasValue))
                throw new BookingRequestException(409, "Đơn đang có giao dịch thuộc phương thức lịch sử. Cần đối soát phương thức lịch sử trước khi tạo thanh toán payOS.");
            if (attempt != null && (attempt.PriceRevision != booking.PriceRevision || attempt.InvalidationReason != null
                || attempt.PaymentExpiresAtUtc <= policy.UtcNow))
            {
                attempt.Status = PaymentStatus.Failed; attempt.InvalidationReason ??= "LINK_EXPIRED"; attempt = null;
            }
            if (attempt == null)
            {
                var amount = booking.TotalAmount;
                if (amount < 1000 || amount != decimal.Truncate(amount) || amount > int.MaxValue)
                    throw new BookingRequestException(409, "So tien payOS phai la so nguyen VND tu 1.000d. Đơn miễn phí không hỗ trợ chuyển khoản online.");
                long orderCode;
                do { orderCode = RandomNumberGenerator.GetInt32(100000, 1000000) * 1000000000L + RandomNumberGenerator.GetInt32(1000000000); }
                while (await context.Payments.AnyAsync(p => p.OrderCode == orderCode));
                var deadline = DateTime.SpecifyKind(booking.HoldExpiresAtUtc!.Value, DateTimeKind.Utc);
                deadline = DateTimeOffset.FromUnixTimeSeconds(new DateTimeOffset(deadline).ToUnixTimeSeconds()).UtcDateTime;
                if (deadline <= policy.UtcNow) throw new BookingRequestException(409, "Da het han thanh toan.");
                attempt = new Payment { BookingId = bookingId, Amount = amount,
                    OrderCode = orderCode, PaymentExpiresAtUtc = deadline, PriceRevision = booking.PriceRevision,
                    PaymentMethod = PaymentMethod.BankTransfer, RequestId = Guid.NewGuid().ToString("D") };
                context.Payments.Add(attempt);
                var details = await (from detail in context.BookingDetails join court in context.Courts on detail.CourtId equals court.Id
                    join venue in context.Venues on court.VenueId equals venue.Id where detail.BookingId == bookingId
                    orderby detail.Id select new { Detail = detail, venue.OwnerId, VenueId = venue.Id }).ToListAsync();
                if (details.Count == 0 || details.Select(x => x.OwnerId).Distinct().Count() != 1 || details.Sum(x => x.Detail.Price) <= 0)
                    throw new BookingRequestException(409, "Không xác định được chủ sân và giá của booking.");
                decimal allocated = 0;
                for (var i = 0; i < details.Count; i++)
                {
                    var detail = details[i];
                    var share = i == details.Count - 1 ? amount - allocated : decimal.Floor(amount * detail.Detail.Price / details.Sum(x => x.Detail.Price));
                    context.PaymentAllocations.Add(new() { Payment = attempt, BookingDetailId = detail.Detail.Id,
                        OwnerId = detail.OwnerId, VenueId = detail.VenueId, CourtId = detail.Detail.CourtId, Amount = share });
                    allocated += share;
                }
            }
            await context.SaveChangesAsync(); paymentId = attempt.Id; await scope.CommitAsync();
        }
        await using (var scope = await BookingMutationLock.BeginAsync(context, bookingId))
        {
            var booking = await context.Bookings.SingleAsync(b => b.Id == bookingId);
            await context.Entry(booking).ReloadAsync();
            var attempt = await context.Payments.SingleAsync(p => p.Id == paymentId);
            await context.Entry(attempt).ReloadAsync();
            await receipts.RequirePayableAsync(booking);
            if (attempt.Status != PaymentStatus.Pending || attempt.PriceRevision != booking.PriceRevision || attempt.InvalidationReason != null)
                throw new BookingRequestException(409, "Lan thanh toan da thay doi. Hay tai lai.");
            if (attempt.PaymentLinkId == null)
            {
                PayOSLink link;
                try { link = await gateway.CreateAsync(attempt.OrderCode!.Value, (long)attempt.Amount, attempt.PaymentExpiresAtUtc!.Value, bookingId); }
                catch (Exception exception)
                {
                    logger.LogWarning("payOS link unavailable for payment {PaymentId}; exception type {Type}", attempt.Id, exception.GetType().Name);
                    throw new BookingRequestException(502, "Chua nhan duoc link payOS. Bam lai de dung cung ma giao dich.");
                }
                if (link.OrderCode != attempt.OrderCode || link.Amount != attempt.Amount || string.IsNullOrWhiteSpace(link.Id)
                    || link.ExpiresAtUtc > attempt.PaymentExpiresAtUtc)
                    throw new BookingRequestException(502, "Link payOS khong khop yeu cau; can doi soat.");
                attempt.PaymentLinkId = link.Id; attempt.CheckoutUrl = link.CheckoutUrl; attempt.QrCode = link.QrCode;
                attempt.PaymentExpiresAtUtc = link.ExpiresAtUtc;
                await context.SaveChangesAsync();
            }
            await scope.CommitAsync();
        }
        return await receipts.GetAsync(userId, bookingId);
    }

    public async Task HandleWebhookAsync(Webhook webhook)
    {
        if (!options.Enabled) throw new BookingRequestException(404, "payOS disabled.");
        WebhookData data;
        try { data = await gateway.VerifyAsync(webhook); }
        catch { throw new BookingRequestException(400, "Invalid payOS webhook signature."); }
        // SDK authenticates data.Code; unsigned outer success/code cannot confirm payment.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
            { data.OrderCode, data.PaymentLinkId, data.Reference, data.Amount, data.Code, data.Currency }))));
        var found = await context.Payments.AsNoTracking().SingleOrDefaultAsync(p => p.OrderCode == data.OrderCode);
        await using var scope = await BookingMutationLock.BeginAsync(context, found?.BookingId ?? 0);
        if (await context.PayOSWebhookEvents.AnyAsync(e => e.EventKey == key)) return;
        var entry = new PayOSWebhookEvent { EventKey = key, PaymentId = found?.Id, OrderCode = data.OrderCode,
            PaymentLinkId = data.PaymentLinkId ?? "", Reference = data.Reference ?? "", Amount = data.Amount, Currency = data.Currency ?? "",
            Code = data.Code ?? "", ProviderTransactionTime = data.TransactionDateTime ?? "", ReceivedAtUtc = policy.UtcNow, Outcome = "UNKNOWN_ORDER" };
        context.PayOSWebhookEvents.Add(entry);
        if (found != null)
        {
            var payment = await context.Payments.SingleAsync(p => p.Id == found.Id);
            await context.Entry(payment).ReloadAsync();
            var booking = await context.Bookings.SingleAsync(b => b.Id == payment.BookingId);
            await context.Entry(booking).ReloadAsync();
            var reason = "";
            if (payment.IsMock || payment.PaymentLinkId != data.PaymentLinkId) reason = "LINK_MISMATCH";
            else if (data.Code != "00" || data.Currency != "VND") reason = "PROVIDER_NOT_SUCCESS";
            else if (string.IsNullOrWhiteSpace(data.Reference) || data.Amount <= 0) reason = "INVALID_RECEIPT";
            else
            {
                var alreadyReceived = await context.PayOSWebhookEvents.AnyAsync(e => e.PaymentId == payment.Id
                    && e.Reference == data.Reference && e.Code == "00" && e.Currency == "VND" && e.PaymentLinkId == payment.PaymentLinkId);
                if (alreadyReceived) reason = "REFERENCE_REPLAY";
                else
                {
                    payment.ReceivedAmount += data.Amount;
                    if (data.Amount != payment.Amount || payment.ReceivedAmount != payment.Amount) reason = "AMOUNT_MISMATCH";
                    else if (payment.Status == PaymentStatus.Success) reason = "EXTRA_TRANSFER";
                    else if (payment.PaymentExpiresAtUtc <= policy.UtcNow || policy.IsExpired(booking)) reason = "LATE_PAYMENT";
                    else if (payment.Status != PaymentStatus.Pending || payment.InvalidationReason != null
                        || payment.PriceRevision != booking.PriceRevision) reason = "ATTEMPT_INVALIDATED";
                    else if (booking.Status != BookingStatus.Pending || await context.Payments.AnyAsync(p =>
                        p.BookingId == booking.Id && p.Status == PaymentStatus.Success)) reason = "BOOKING_NOT_PAYABLE";
                    else
                    {
                        try { await receipts.RequirePayableAsync(booking); }
                        catch (BookingRequestException) { reason = "BOOKING_NOT_PAYABLE"; }
                        if (reason == "") reason = await ConsumeVoucherAsync(booking);
                        // Waiting for voucher lock may cross the deadline.
                        if (reason == "" && (policy.IsExpired(booking) || payment.PaymentExpiresAtUtc <= policy.UtcNow)) reason = "LATE_PAYMENT";
                        if (reason == "")
                        {
                            payment.Status = PaymentStatus.Success; payment.PaidAt = policy.UtcNow; payment.ReconciliationReason = null;
                            booking.Status = BookingStatus.Confirmed; entry.Outcome = "CONFIRMED";
                        }
                    }
                }
            }
            if (reason != "")
            {
                entry.Outcome = reason;
                if (reason != "REFERENCE_REPLAY") payment.ReconciliationReason = reason;
                foreach (var usage in context.ChangeTracker.Entries<VoucherUsage>().Where(e => e.State == EntityState.Added).ToList())
                    usage.State = EntityState.Detached;
            }
        }
        await context.SaveChangesAsync(); await scope.CommitAsync();
    }

    private async Task<string> ConsumeVoucherAsync(Booking booking)
    {
        if (!booking.VoucherId.HasValue) return "";
        var id = booking.VoucherId.Value;
        var voucher = context.Database.IsRelational()
            ? await context.Vouchers.FromSqlInterpolated($"SELECT * FROM Vouchers WHERE Id = {id} FOR UPDATE").SingleOrDefaultAsync()
            : await context.Vouchers.SingleOrDefaultAsync(v => v.Id == id);
        if (voucher == null || await context.VoucherUsages.AnyAsync(u => u.BookingId == booking.Id)
            || await context.VoucherUsages.CountAsync(u => u.VoucherId == id) >= voucher.UsageLimit) return "VOUCHER_UNAVAILABLE";
        context.VoucherUsages.Add(new VoucherUsage { BookingId = booking.Id, UserId = booking.UserId,
            VoucherId = id, UsedAt = CourtUsageReader.LocalNow });
        return "";
    }
}
