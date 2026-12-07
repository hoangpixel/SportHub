using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PayOS.Models.Webhooks;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Services;

public sealed class PayOSPaymentService(
    AppDbContext context,
    PayOSPaymentOptions options,
    IPayOSGateway gateway,
    PendingBookingPolicy policy,
    BookingPaymentReader receipts,
    ILogger<PayOSPaymentService> logger)
{
    public async Task<GroupPaymentReceipt> StartGroupAsync(int userId, int groupId)
    {
        if (!options.Enabled)
        {
            throw new BookingRequestException(404, "payOS chua duoc cau hinh.");
        }
        BookingGroup bookingGroup;
        Payment? payment;
        await using (var scope = await BookingMutationLock.BeginAsync(context, 0, groupId))
        {
            bookingGroup = await context.BookingGroups
                .Include(x => x.Bookings)
                .SingleOrDefaultAsync(x => x.Id == groupId)
                ?? throw new BookingRequestException(404, "Khong tim thay nhom dat san.");
            if (bookingGroup.UserId != userId)
            {
                throw new BookingRequestException(403, "Nhom dat san khong thuoc tai khoan nay.");
            }
            if (bookingGroup.Status != "PENDING" || bookingGroup.ExpiresAt <= policy.UtcNow)
            {
                throw new BookingRequestException(409, "Nhom dat san da het han thanh toan.");
            }
            if (bookingGroup.TotalAmount < 1000
                || bookingGroup.TotalAmount != decimal.Truncate(bookingGroup.TotalAmount)
                || bookingGroup.TotalAmount > int.MaxValue)
            {
                throw new BookingRequestException(409, "So tien payOS phai la so nguyen VND tu 1.000d.");
            }
            payment = await context.Payments.SingleOrDefaultAsync(x => x.BookingGroupId == groupId);
            if (payment == null)
            {
                var order = RandomNumberGenerator.GetInt32(100000, 1000000) * 1000000000L + RandomNumberGenerator.GetInt32(1000000000);
                while (await context.Payments.AnyAsync(x => x.OrderCode == order))
                {
                    order = RandomNumberGenerator.GetInt32(100000, 1000000) * 1000000000L + RandomNumberGenerator.GetInt32(1000000000);
                }
                var deadline = DateTime.SpecifyKind(bookingGroup.ExpiresAt, DateTimeKind.Utc);
                deadline = DateTimeOffset.FromUnixTimeSeconds(new DateTimeOffset(deadline).ToUnixTimeSeconds()).UtcDateTime;
                payment = new Payment
                {
                    BookingGroupId = groupId,
                    Amount = bookingGroup.TotalAmount,
                    OrderCode = order,
                    PaymentExpiresAtUtc = deadline,
                    PaymentMethod = PaymentMethod.BankTransfer,
                    RequestId = Guid.NewGuid().ToString("D")
                };
                context.Payments.Add(payment);
                var details = await (from detail in context.BookingDetails
                                     join court in context.Courts on detail.CourtId equals court.Id
                                     join venue in context.Venues on court.VenueId equals venue.Id
                                     where bookingGroup.Bookings.Select(x => x.Id).Contains(detail.BookingId)
                                     orderby detail.Id
                                     select new
                                     {
                                         Detail = detail,
                                         venue.OwnerId,
                                         VenueId = venue.Id
                                     }).ToListAsync();
                decimal allocated = 0;
                var total = details.Sum(x => x.Detail.Price);
                if (details.Count == 0 || total <= 0)
                {
                    throw new BookingRequestException(409, "Khong xac dinh duoc chi tiet gia cua nhom dat san.");
                }
                for (var i = 0; i < details.Count; i++)
                {
                    var row = details[i];
                    var share = i == details.Count - 1 ? bookingGroup.TotalAmount - allocated : decimal.Floor(bookingGroup.TotalAmount * row.Detail.Price / total);
                    context.PaymentAllocations.Add(new PaymentAllocation
                    {
                        Payment = payment,
                        BookingDetailId = row.Detail.Id,
                        OwnerId = row.OwnerId,
                        VenueId = row.VenueId,
                        CourtId = row.Detail.CourtId,
                        Amount = share
                    });
                    allocated += share;
                }
                await context.SaveChangesAsync();
            }
            await scope.CommitAsync();
        }

        await using var linkScope = await BookingMutationLock.BeginAsync(context, 0, groupId);
        await context.Entry(bookingGroup).ReloadAsync();
        await context.Entry(payment).ReloadAsync();
        if (bookingGroup.Status != "PENDING"
            || payment.Status != PaymentStatus.Pending
            || payment.ReconciliationReason != null
            || bookingGroup.ExpiresAt <= policy.UtcNow
            || payment.PaymentExpiresAtUtc <= policy.UtcNow)
        {
            throw new BookingRequestException(409, "Nhom dat san khong con thanh toan duoc.");
        }
        if (payment.PaymentLinkId == null)
        {
            PayOSLink link;
            try
            {
                link = await gateway.CreateGroupAsync(
                    payment.OrderCode!.Value,
                    (long)payment.Amount,
                    payment.PaymentExpiresAtUtc!.Value,
                    groupId);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(
                    "payOS link unavailable for group payment {PaymentId}; exception type {Type}",
                    payment.Id,
                    exception.GetType().Name);
                throw new BookingRequestException(502, "Chua nhan duoc link payOS. Bam lai de dung cung ma giao dich.");
            }
            if (link.OrderCode != payment.OrderCode
                || link.Amount != payment.Amount
                || string.IsNullOrWhiteSpace(link.Id)
                || link.ExpiresAtUtc > payment.PaymentExpiresAtUtc)
            {
                throw new BookingRequestException(502, "Link payOS khong khop yeu cau; can doi soat.");
            }
            payment.PaymentLinkId = link.Id;
            payment.CheckoutUrl = link.CheckoutUrl;
            payment.QrCode = link.QrCode;
            payment.PaymentExpiresAtUtc = link.ExpiresAtUtc;
            await context.SaveChangesAsync();
        }
        await linkScope.CommitAsync();
        return GroupReceipt(bookingGroup, payment);
    }

    public async Task<GroupPaymentReceipt?> GetGroupPaymentAsync(int userId, int groupId)
    {
        var group = await context.BookingGroups
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == groupId);
        if (group == null)
        {
            throw new BookingRequestException(404, "Khong tim thay nhom dat san.");
        }
        if (group.UserId != userId)
        {
            throw new BookingRequestException(403, "Khong co quyen xem thanh toan.");
        }
        var payment = await context.Payments
            .AsNoTracking()
            .SingleOrDefaultAsync(x => x.BookingGroupId == groupId);
        return payment == null ? null : GroupReceipt(group, payment);
    }

    private GroupPaymentReceipt GroupReceipt(
        BookingGroup group,
        Payment payment) =>
        new(
        group.Id,
        group.Status,
        group.TotalAmount,
        payment.Status.ToString().ToUpperInvariant(),
        payment.OrderCode,
        payment.PaymentLinkId,
        payment.CheckoutUrl,
        payment.QrCode,
        payment.PaymentExpiresAtUtc.HasValue ? DateTime.SpecifyKind(payment.PaymentExpiresAtUtc.Value, DateTimeKind.Utc) : null,
        payment.ReceivedAmount,
        payment.ReconciliationReason)
        {
            ServerNowUtc = DateTime.SpecifyKind(policy.UtcNow, DateTimeKind.Utc),
            HoldExpiresAtUtc = DateTime.SpecifyKind(group.ExpiresAt, DateTimeKind.Utc)
        };
    public async Task<int> ReconcilePendingAsync(CancellationToken token = default)
    {
        if (!options.Enabled)
        {
            return 0;
        }
        var now = policy.UtcNow;
        var payments = await context.Payments
            .AsNoTracking()
            .Where(payment => (payment.Status == PaymentStatus.Pending
                    || payment.BookingId != null
                    && payment.Status == PaymentStatus.Failed
                    && payment.InvalidationReason != null)
                && payment.OrderCode != null
                && payment.PaymentLinkId != null
                && payment.PaymentExpiresAtUtc != null
                && !payment.IsMock
                && !payment.IsDemo
                && payment.ReconciliationReason == null
                && payment.PaymentExpiresAtUtc >= now.AddDays(-1))
            .OrderBy(payment => payment.Id)
            .Take(100)
            .Select(payment => payment.Id)
            .ToListAsync(token);
        var completed = 0;
        foreach (var id in payments)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (await ReconcileOneAsync(id, token))
                {
                    completed++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogDebug(exception, "payOS reconciliation skipped payment {PaymentId}", id);
            }
        }
        return completed;
    }

    private async Task<bool> ReconcileOneAsync(int paymentId, CancellationToken token)
    {
        var intent = await context.Payments
            .AsNoTracking()
            .SingleOrDefaultAsync(payment => payment.Id == paymentId, token);
        if (intent?.OrderCode is not long order || intent.PaymentLinkId is null)
        {
            return false;
        }
        var link = await gateway.LookupAsync(order);
        if (ReadLong(link, "orderCode") != order
            || !string.Equals(
            ReadString(link, "id") ?? ReadString(link, "paymentLinkId"),
            intent.PaymentLinkId,
            StringComparison.Ordinal))
        {
            return false;
        }
        var amount = ReadDecimal(link, "amount");
        var transactions = link.TryGetProperty("transactions", out var txs) ? txs : default;
        if (transactions.ValueKind != JsonValueKind.Array || transactions.GetArrayLength() != 1)
        {
            return false;
        }
        var transfer = transactions[0];
        var received = ReadDecimal(transfer, "amount");
        var reference = ReadString(transfer, "reference");
        if (received <= 0 || string.IsNullOrWhiteSpace(reference))
        {
            return false;
        }
        var reason = amount != intent.Amount || received != intent.Amount ? "AMOUNT_MISMATCH" : null;
        if (reason == null && !string.Equals(ReadString(link, "status"), "PAID", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        var committed = false;
        await using var scope = await BookingMutationLock.BeginAsync(
            context,
            intent.BookingId.GetValueOrDefault(),
            intent.BookingGroupId);
        if (context.Database.IsRelational())
        {
            await context.Payments
                .FromSqlInterpolated($"SELECT * FROM Payments WHERE Id = {paymentId} FOR UPDATE")
                .AsNoTracking()
                .ToListAsync(token);
        }
        var payment = await context.Payments
            .Include(x => x.Booking)
            .Include(x => x.BookingGroup)
            .SingleOrDefaultAsync(x => x.Id == paymentId, token);
        if (payment == null || payment.ReconciliationReason != null
            || (payment.Status != PaymentStatus.Pending && (payment.BookingId == null
                || payment.Status != PaymentStatus.Failed || payment.InvalidationReason == null)))
        {
            return false;
        }
        if (await context.PayOSWebhookEvents.AnyAsync(x => x.PaymentId == paymentId && x.Reference == reference, token))
        {
            return false;
        }
        var eventKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("lookup:" + order + ":" + payment.PaymentLinkId + ":" + reference)));
        var entry = new PayOSWebhookEvent
        {
            PaymentId = paymentId,
            EventKey = eventKey,
            OrderCode = order,
            PaymentLinkId = intent.PaymentLinkId,
            Reference = reference,
            Amount = received,
            Code = "00",
            Currency = "VND",
            ReceivedAtUtc = policy.UtcNow,
            ProviderTransactionTime = ReadString(transfer, "transactionDateTime") ?? ""
        };
        context.PayOSWebhookEvents.Add(entry);
        payment.ReceivedAmount += received;
        if (reason == null && payment.ReceivedAmount == payment.Amount)
        {
            if (payment.BookingGroup != null)
            {
                var group = await context.BookingGroups
                    .Include(x => x.Bookings)
                    .SingleAsync(x => x.Id == payment.BookingGroupId, token);
                if (group.Status != "PENDING"
                    || group.ExpiresAt <= policy.UtcNow
                    || payment.PaymentExpiresAtUtc <= policy.UtcNow)
                {
                    reason = "LATE_PAYMENT";
                }
                else
                {
                    payment.Status = PaymentStatus.Success;
                    payment.PaidAt = policy.UtcNow;
                    group.Status = "CONFIRMED";
                    foreach (var child in group.Bookings)
                    {
                        child.Status = BookingStatus.Confirmed;
                    }
                    committed = true;
                }
            }
            else if (payment.Booking != null)
            {
                var booking = payment.Booking;
                if (policy.IsExpired(booking) || payment.PaymentExpiresAtUtc <= policy.UtcNow)
                {
                    reason = "LATE_PAYMENT";
                }
                else if (payment.InvalidationReason == "ADMIN_CASH_CONFIRMED")
                {
                    reason = "PAID_AFTER_CASH";
                    MarkPaidAfterCashRefund(booking, received);
                }
                else if (payment.Status != PaymentStatus.Pending
                    || payment.InvalidationReason != null
                    || payment.PriceRevision != booking.PriceRevision)
                {
                    reason = "ATTEMPT_INVALIDATED";
                }
                else if (booking.Status != BookingStatus.Pending
                    || await context.Payments.AnyAsync(candidate =>
                                    candidate.BookingId == booking.Id
                                        && candidate.Status == PaymentStatus.Success, token))
                {
                    reason = "BOOKING_NOT_PAYABLE";
                }
                else
                {
                    reason = await ConsumeVoucherAsync(booking);
                    if (reason == "")
                    {
                        payment.Status = PaymentStatus.Success;
                        payment.PaidAt = policy.UtcNow;
                        booking.Status = BookingStatus.Confirmed;
                        committed = true;
                    }
                }
            }
        }
        entry.Outcome = committed ? "CONFIRMED" : reason ?? "BOOKING_NOT_PAYABLE";
        if (!committed)
        {
            payment.ReconciliationReason = entry.Outcome;
        }
        await context.SaveChangesAsync(token);
        await scope.CommitAsync();
        return committed;
    }

    private static string? ReadString(
        JsonElement element,
        string name) =>
        element.TryGetProperty(name, out var value) ? value.GetString() : element.TryGetProperty(char.ToUpperInvariant(name[0]) + name[1..], out value) ? value.GetString() : null;
    private static long? ReadLong(
        JsonElement element,
        string name) =>
        element.TryGetProperty(name, out var value)
        && value.TryGetInt64(out var result) ? result : element.TryGetProperty(char.ToUpperInvariant(name[0]) + name[1..], out value)
        && value.TryGetInt64(out result) ? result : null;
    private static decimal ReadDecimal(
        JsonElement element,
        string name) =>
        element.TryGetProperty(name, out var value)
        && value.TryGetDecimal(out var result) ? result : element.TryGetProperty(char.ToUpperInvariant(name[0]) + name[1..], out value)
        && value.TryGetDecimal(out result) ? result : 0;
    public Task<BookingPaymentReceipt> StartAsync(
        int userId,
        int bookingId,
        int? revision,
        decimal? expectedTotal) =>
        StartCoreAsync(userId, bookingId, revision, expectedTotal);

    public Task<BookingPaymentReceipt> StartForAdminAsync(int bookingId) =>
        StartCoreAsync(null, bookingId, null, null);

    private async Task<BookingPaymentReceipt> StartCoreAsync(
        int? ownerUserId,
        int bookingId,
        int? revision,
        decimal? expectedTotal)
    {
        if (!options.Enabled)
        {
            throw new BookingRequestException(404, "payOS chua duoc cau hinh.");
        }
        int paymentId;
        // Persist intent before contacting payOS, so a timeout/crash reuses the same orderCode.
        await using (var scope = await BookingMutationLock.BeginAsync(context, bookingId))
        {
            var booking = await context.Bookings.SingleOrDefaultAsync(b => b.Id == bookingId);
            if (ownerUserId.HasValue)
            {
                PendingBookingService.RequireOwner(booking, ownerUserId.Value);
            }
            else if (booking == null)
            {
                throw new BookingRequestException(404, "Không tìm thấy đơn đặt sân.");
            }
            if (await context.Payments.AnyAsync(p => p.BookingId == bookingId && p.Status == PaymentStatus.Success))
            {
                throw new BookingRequestException(409, "Don da thanh toan.");
            }
            if (await context.Payments.AnyAsync(p => p.BookingId == bookingId && p.OrderCode != null
                && p.ReceivedAmount > 0 && p.ReconciliationReason != null))
            {
                throw new BookingRequestException(409, "Don da nhan tien can doi soat. Khong chuyen them; vui long lien he SportHub.");
            }
            await receipts.RequirePayableAsync(booking!);
            if (booking!.Subtotal < 0 || booking.Discount < 0 || booking.TotalAmount < 0
                || booking.Subtotal - booking.Discount != booking.TotalAmount
                || (revision.HasValue
                    && revision != booking.PriceRevision)
                || (expectedTotal.HasValue
                    && expectedTotal != booking.TotalAmount))
            {
                throw new BookingRequestException(409, "Gia don da thay doi hoac khong hop le. Hay tai lai.");
            }
            var attempt = await context.Payments
                .Where(p => p.BookingId == bookingId
                    && p.Status == PaymentStatus.Pending)
                .OrderByDescending(p => p.Id)
                .FirstOrDefaultAsync();
            if (attempt != null && (attempt.IsMock || !attempt.OrderCode.HasValue))
            {
                throw new BookingRequestException(409, "Đơn đang có giao dịch thuộc phương thức lịch sử. Cần đối soát phương thức lịch sử trước khi tạo thanh toán payOS.");
            }
            if (attempt != null && (attempt.PriceRevision != booking.PriceRevision || attempt.InvalidationReason != null
                || attempt.PaymentExpiresAtUtc <= policy.UtcNow))
            {
                attempt.Status = PaymentStatus.Failed;
                attempt.InvalidationReason ??= "LINK_EXPIRED";
                attempt = null;
            }
            if (attempt == null)
            {
                var amount = booking.TotalAmount;
                if (amount < 1000 || amount != decimal.Truncate(amount) || amount > int.MaxValue)
                {
                    throw new BookingRequestException(409, "So tien payOS phai la so nguyen VND tu 1.000d. Đơn miễn phí không hỗ trợ chuyển khoản online.");
                }
                long orderCode;
                do
                {
                    orderCode = RandomNumberGenerator.GetInt32(100000, 1000000) * 1000000000L + RandomNumberGenerator.GetInt32(1000000000);
                }
                while (await context.Payments.AnyAsync(p => p.OrderCode == orderCode));
                var deadline = DateTime.SpecifyKind(booking.HoldExpiresAtUtc!.Value, DateTimeKind.Utc);
                deadline = DateTimeOffset.FromUnixTimeSeconds(new DateTimeOffset(deadline).ToUnixTimeSeconds()).UtcDateTime;
                if (deadline <= policy.UtcNow)
                {
                    throw new BookingRequestException(409, "Da het han thanh toan.");
                }
                attempt = new Payment
                {
                    BookingId = bookingId,
                    Amount = amount,
                    OrderCode = orderCode,
                    PaymentExpiresAtUtc = deadline,
                    PriceRevision = booking.PriceRevision,
                    PaymentMethod = PaymentMethod.BankTransfer,
                    RequestId = Guid.NewGuid().ToString("D")
                };
                context.Payments.Add(attempt);
                var details = await (from detail in context.BookingDetails
                                     join court in context.Courts on detail.CourtId equals court.Id
                                     join venue in context.Venues on court.VenueId equals venue.Id
                                     where detail.BookingId == bookingId
                                     orderby detail.Id
                                     select new
                                     {
                                         Detail = detail,
                                         venue.OwnerId,
                                         VenueId = venue.Id
                                     }).ToListAsync();
                if (details.Count == 0
                    || details
                    .Select(x => x.OwnerId)
                    .Distinct()
                    .Count() != 1
                    || details.Sum(x => x.Detail.Price) <= 0)
                {
                    throw new BookingRequestException(409, "Không xác định được chủ sân và giá của booking.");
                }
                decimal allocated = 0;
                for (var i = 0; i < details.Count; i++)
                {
                    var detail = details[i];
                    var share = i == details.Count - 1 ? amount - allocated : decimal.Floor(amount * detail.Detail.Price / details.Sum(x => x.Detail.Price));
                    context.PaymentAllocations.Add(new()
                    {
                        Payment = attempt,
                        BookingDetailId = detail.Detail.Id,
                        OwnerId = detail.OwnerId,
                        VenueId = detail.VenueId,
                        CourtId = detail.Detail.CourtId,
                        Amount = share
                    });
                    allocated += share;
                }
            }
            await context.SaveChangesAsync();
            paymentId = attempt.Id;
            await scope.CommitAsync();
        }
        await using (var scope = await BookingMutationLock.BeginAsync(context, bookingId))
        {
            var booking = await context.Bookings.SingleAsync(b => b.Id == bookingId);
            await context.Entry(booking).ReloadAsync();
            var attempt = await context.Payments.SingleAsync(p => p.Id == paymentId);
            await context.Entry(attempt).ReloadAsync();
            await receipts.RequirePayableAsync(booking);
            if (attempt.Status != PaymentStatus.Pending
                || attempt.PriceRevision != booking.PriceRevision
                || attempt.InvalidationReason != null)
            {
                throw new BookingRequestException(409, "Lan thanh toan da thay doi. Hay tai lai.");
            }
            if (attempt.PaymentLinkId == null)
            {
                PayOSLink link;
                try
                {
                    link = await gateway.CreateAsync(
                        attempt.OrderCode!.Value,
                        (long)attempt.Amount,
                        attempt.PaymentExpiresAtUtc!.Value,
                        bookingId);
                }
                catch (Exception exception)
                {
                    logger.LogWarning(
                        "payOS link unavailable for payment {PaymentId}; exception type {Type}",
                        attempt.Id,
                        exception.GetType().Name);
                    throw new BookingRequestException(502, "Chua nhan duoc link payOS. Bam lai de dung cung ma giao dich.");
                }
                if (link.OrderCode != attempt.OrderCode
                    || link.Amount != attempt.Amount
                    || string.IsNullOrWhiteSpace(link.Id)
                    || link.ExpiresAtUtc > attempt.PaymentExpiresAtUtc)
                {
                    throw new BookingRequestException(502, "Link payOS khong khop yeu cau; can doi soat.");
                }
                attempt.PaymentLinkId = link.Id;
                attempt.CheckoutUrl = link.CheckoutUrl;
                attempt.QrCode = link.QrCode;
                attempt.PaymentExpiresAtUtc = link.ExpiresAtUtc;
                await context.SaveChangesAsync();
            }
            await scope.CommitAsync();
        }
        return ownerUserId.HasValue
            ? await receipts.GetAsync(ownerUserId.Value, bookingId)
            : await receipts.GetForAdminAsync(bookingId);
    }

    public async Task HandleWebhookAsync(Webhook webhook)
    {
        if (!options.Enabled)
        {
            throw new BookingRequestException(404, "payOS disabled.");
        }
        WebhookData data;
        try
        {
            data = await gateway.VerifyAsync(webhook);
        }
        catch
        {
            throw new BookingRequestException(400, "Invalid payOS webhook signature.");
        }
        // SDK authenticates data.Code; unsigned outer success/code cannot confirm payment.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
        {
            data.OrderCode,
            data.PaymentLinkId,
            data.Reference,
            data.Amount,
            data.Code,
            data.Currency
        }))));
        var found = await context.Payments
            .AsNoTracking()
            .SingleOrDefaultAsync(p => p.OrderCode == data.OrderCode);
        await using var scope = await BookingMutationLock.BeginAsync(
            context,
            found?.BookingId ?? 0,
            found?.BookingGroupId);
        if (found != null && context.Database.IsRelational())
        {
            await context.Payments
                .FromSqlInterpolated($"SELECT * FROM Payments WHERE Id = {found.Id} FOR UPDATE")
                .AsNoTracking()
                .ToListAsync();
        }
        if (await context.PayOSWebhookEvents.AnyAsync(e => e.EventKey == key))
        {
            return;
        }
        var entry = new PayOSWebhookEvent
        {
            EventKey = key,
            OrderCode = data.OrderCode,
            PaymentLinkId = data.PaymentLinkId ?? "",
            Reference = data.Reference ?? "",
            Amount = data.Amount,
            Currency = data.Currency ?? "",
            Code = data.Code ?? "",
            ProviderTransactionTime = data.TransactionDateTime ?? "",
            ReceivedAtUtc = policy.UtcNow,
            Outcome = "UNKNOWN_ORDER"
        };
        context.PayOSWebhookEvents.Add(entry);
        if (found != null)
        {
            var payment = await context.Payments.SingleAsync(p => p.Id == found.Id);
            await context.Entry(payment).ReloadAsync();
            if (payment.IsMock
                || string.IsNullOrWhiteSpace(payment.PaymentLinkId)
                || payment.PaymentLinkId != data.PaymentLinkId)
            {
                // A shared channel can deliver another database's webhook here.
                entry.Outcome = "LINK_MISMATCH";
                await context.SaveChangesAsync();
                await scope.CommitAsync();
                return;
            }
            entry.PaymentId = payment.Id;
            if (payment.BookingGroupId.HasValue)
            {
                var group = await context.BookingGroups
                    .Include(x => x.Bookings)
                    .SingleAsync(x => x.Id == payment.BookingGroupId.Value);
                var groupReason = data.Code != "00" || data.Currency != "VND" ? "PROVIDER_NOT_SUCCESS"
                    : string.IsNullOrWhiteSpace(data.Reference) || data.Amount <= 0 ? "INVALID_RECEIPT" : "";
                if (groupReason == "")
                {
                    if (await context.PayOSWebhookEvents.AnyAsync(e => e.PaymentId == payment.Id
                        && e.Reference == data.Reference
                        && e.Code == "00"
                        && e.Currency == "VND"
                        && e.PaymentLinkId == payment.PaymentLinkId))
                    {
                        groupReason = "REFERENCE_REPLAY";
                    }
                    else
                    {
                        payment.ReceivedAmount += data.Amount;
                        if (payment.ReceivedAmount != payment.Amount)
                        {
                            groupReason = "AMOUNT_MISMATCH";
                        }
                        else if (group.Status != "PENDING"
                            || group.ExpiresAt <= policy.UtcNow
                            || payment.PaymentExpiresAtUtc <= policy.UtcNow)
                        {
                            groupReason = "LATE_PAYMENT";
                        }
                    }
                }
                if (groupReason == "")
                {
                    payment.Status = PaymentStatus.Success;
                    payment.PaidAt = policy.UtcNow;
                    payment.ReconciliationReason = null;
                    group.Status = "CONFIRMED";
                    foreach (var childBooking in group.Bookings)
                    {
                        childBooking.Status = BookingStatus.Confirmed;
                    }
                    entry.Outcome = "CONFIRMED";
                }
                if (groupReason != "")
                {
                    entry.Outcome = groupReason;
                    if (groupReason != "REFERENCE_REPLAY")
                    {
                        payment.ReconciliationReason = groupReason;
                    }
                }
                await context.SaveChangesAsync();
                await scope.CommitAsync();
                return;
            }
            var singleBooking = await context.Bookings.SingleAsync(b => b.Id == payment.BookingId);
            await context.Entry(singleBooking).ReloadAsync();
            var reason = "";
            if (data.Code != "00" || data.Currency != "VND")
            {
                reason = "PROVIDER_NOT_SUCCESS";
            }
            else if (string.IsNullOrWhiteSpace(data.Reference) || data.Amount <= 0)
            {
                reason = "INVALID_RECEIPT";
            }
            else
            {
                var alreadyReceived = await context.PayOSWebhookEvents.AnyAsync(e => e.PaymentId == payment.Id
                    && e.Reference == data.Reference
                    && e.Code == "00"
                    && e.Currency == "VND"
                    && e.PaymentLinkId == payment.PaymentLinkId);
                if (alreadyReceived)
                {
                    reason = "REFERENCE_REPLAY";
                }
                else
                {
                    payment.ReceivedAmount += data.Amount;
                    if (data.Amount != payment.Amount || payment.ReceivedAmount != payment.Amount)
                    {
                        reason = "AMOUNT_MISMATCH";
                    }
                    else if (payment.Status == PaymentStatus.Success)
                    {
                        reason = "EXTRA_TRANSFER";
                    }
                    else if (payment.PaymentExpiresAtUtc <= policy.UtcNow || policy.IsExpired(singleBooking))
                    {
                        reason = "LATE_PAYMENT";
                    }
                    else if (payment.InvalidationReason == "ADMIN_CASH_CONFIRMED")
                    {
                        reason = "PAID_AFTER_CASH";
                        MarkPaidAfterCashRefund(singleBooking, data.Amount);
                    }
                    else if (payment.Status != PaymentStatus.Pending || payment.InvalidationReason != null
                        || payment.PriceRevision != singleBooking.PriceRevision)
                    {
                        reason = "ATTEMPT_INVALIDATED";
                    }
                    else if (singleBooking.Status != BookingStatus.Pending || await context.Payments.AnyAsync(p =>
                                            p.BookingId == singleBooking.Id && p.Status == PaymentStatus.Success))
                    {
                        reason = "BOOKING_NOT_PAYABLE";
                    }
                    else
                    {
                        try
                        {
                            await receipts.RequirePayableAsync(singleBooking);
                        }
                        catch (BookingRequestException)
                        {
                            reason = "BOOKING_NOT_PAYABLE";
                        }
                        if (reason == "")
                        {
                            reason = await ConsumeVoucherAsync(singleBooking);
                        }                        // Waiting for voucher lock may cross the deadline.
                        if (reason == ""
                            && (policy.IsExpired(singleBooking)
                            || payment.PaymentExpiresAtUtc <= policy.UtcNow))
                        {
                            reason = "LATE_PAYMENT";
                        }
                        if (reason == "")
                        {
                            payment.Status = PaymentStatus.Success;
                            payment.PaidAt = policy.UtcNow;
                            payment.ReconciliationReason = null;
                            singleBooking.Status = BookingStatus.Confirmed;
                            entry.Outcome = "CONFIRMED";
                        }
                    }
                }
            }
            if (reason != "")
            {
                entry.Outcome = reason;
                if (reason != "REFERENCE_REPLAY")
                {
                    payment.ReconciliationReason = reason;
                }
                foreach (var usage in context.ChangeTracker.Entries<VoucherUsage>()
                    .Where(e => e.State == EntityState.Added)
                    .ToList())
                {
                    usage.State = EntityState.Detached;
                }
            }
        }
        await context.SaveChangesAsync();
        await scope.CommitAsync();
    }

    private void MarkPaidAfterCashRefund(Booking booking, decimal extraAmount)
    {
        booking.RefundStatus = "REFUND_PENDING";
        booking.RefundAmount = (booking.RefundAmount ?? 0m) + extraAmount;
        booking.RefundDueAtUtc ??= policy.UtcNow.AddDays(3);
    }

    private Task<string> ConsumeVoucherAsync(Booking booking) =>
        BookingVoucherPricing.ConsumeAsync(context, booking, policy.UtcNow);
}

public sealed record GroupPaymentReceipt(
    int BookingGroupId,
    string GroupStatus,
    decimal Amount,
    string Status,
    long? OrderCode,
    string? PaymentLinkId,
    string? CheckoutUrl,
    string? QrCode,
    DateTime? ExpiresAtUtc,
    decimal ReceivedAmount,
    string? ReconciliationReason)
{
    public DateTime ServerNowUtc { get; init; }
    public DateTime HoldExpiresAtUtc { get; init; }
}
