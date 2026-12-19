using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;

namespace SportHub.API.Services;

public record BookingQuote(
    decimal Subtotal,
    decimal Discount,
    decimal TotalAmount,
    string? VoucherCode,
    int? VoucherId);

public static class BookingVoucherPricing
{
    public static string? Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }
        var normalized = code.Trim().ToUpperInvariant();
        if (!Regex.IsMatch(normalized, "^[A-Z0-9_-]{3,50}$"))
        {
            throw new BookingRequestException(400, "Ma voucher phai gom 3-50 chu, so, dau gach ngang hoac gach duoi.");
        }
        return normalized;
    }

    public static Task<BookingQuote> QuoteAsync(
        AppDbContext context,
        decimal subtotal,
        string? voucherCode) =>
        QuoteAsync(context, subtotal, voucherCode, null, null, null);
    public static Task<BookingQuote> QuoteAsync(
        AppDbContext context,
        decimal subtotal,
        string? voucherCode,
        int? userId) =>
        QuoteAsync(context, subtotal, voucherCode, userId, null, null);
    public static Task<BookingQuote> QuoteAsync(
        AppDbContext context,
        decimal subtotal,
        string? voucherCode,
        int? userId,
        int? ignoreBookingId) =>
        QuoteAsync(context, subtotal, voucherCode, userId, ignoreBookingId, null);

    public static async Task<BookingQuote> QuoteAsync(
        AppDbContext context,
        decimal subtotal,
        string? voucherCode,
        int? userId,
        int? ignoreBookingId,
        string? guestPhone)
    {
        if (subtotal is < 0 or > 9999999999.99m)
        {
            throw new BookingRequestException(409, "Gia san khong hop le.");
        }
        var code = Normalize(voucherCode);
        if (code == null)
        {
            return new(subtotal, 0, subtotal, null, null);
        }
        var matches = await context.Vouchers
            .AsNoTracking()
            .Where(voucher => voucher.Code.ToUpper() == code)
            .Take(2)
            .ToListAsync();
        if (matches.Count == 0)
        {
            throw new BookingRequestException(422, "Ma voucher khong ton tai.");
        }
        if (matches.Count != 1)
        {
            throw new BookingRequestException(503, "Ma voucher bi trung trong du lieu. Can quan tri vien kiem tra.");
        }
        var voucher = matches[0];
        if (!voucher.IsActive)
        {
            throw new BookingRequestException(422, "Voucher da ngung ap dung cho don/bao gia moi.");
        }
        var now = VenueClock.System.LocalNow;
        if (voucher.StartDate.HasValue && voucher.StartDate.Value > now || voucher.ExpiryDate <= now)
        {
            throw new BookingRequestException(422, "Voucher da het han.");
        }
        if (voucher.MinAmount < 0 || voucher.DiscountValue <= 0 || voucher.UsageLimit < 0
            || !Enum.IsDefined(voucher.DiscountType)
            || (voucher.DiscountType == DiscountType.Percent && voucher.DiscountValue > 100))
        {
            throw new BookingRequestException(422, "Cau hinh voucher khong hop le.");
        }
        if (subtotal < voucher.MinAmount)
        {
            throw new BookingRequestException(422, "Don chua dat gia tri toi thieu cua voucher.");
        }
        var nowUtc = DateTime.UtcNow;
        if (voucher.PerUserLimit.HasValue)
        {
            if (userId.HasValue)
            {
                var userUsed = await context.VoucherUsages.CountAsync(usage => usage.VoucherId == voucher.Id
                    && usage.UserId == userId);
                var userReserved = await context.VoucherReservations.CountAsync(reservation => reservation.VoucherId == voucher.Id
                    && reservation.UserId == userId
                    && reservation.ExpiresAtUtc > nowUtc
                    && (!ignoreBookingId.HasValue
                        || reservation.BookingId != ignoreBookingId.Value));
                if (userUsed + userReserved >= voucher.PerUserLimit.Value)
                {
                    throw new BookingRequestException(422, "Ban da dat gioi han su dung voucher.");
                }
            }
            else if (!string.IsNullOrWhiteSpace(guestPhone))
            {
                var phoneUsed = await context.VoucherUsages.CountAsync(usage => usage.VoucherId == voucher.Id
                    && usage.GuestPhone == guestPhone);
                var phoneReserved = await context.VoucherReservations.CountAsync(reservation => reservation.VoucherId == voucher.Id
                    && reservation.GuestPhone == guestPhone
                    && reservation.ExpiresAtUtc > nowUtc
                    && (!ignoreBookingId.HasValue
                        || reservation.BookingId != ignoreBookingId.Value));
                if (phoneUsed + phoneReserved >= voucher.PerUserLimit.Value)
                {
                    throw new BookingRequestException(422, "So dien thoai nay da dat gioi han su dung voucher.");
                }
            }
        }
        var reserved = await context.VoucherReservations.CountAsync(reservation => reservation.VoucherId == voucher.Id
            && reservation.ExpiresAtUtc > nowUtc
            && (!ignoreBookingId.HasValue || reservation.BookingId != ignoreBookingId.Value));
        if (await context.VoucherUsages.CountAsync(usage => usage.VoucherId == voucher.Id) + reserved >= voucher.UsageLimit)
        {
            throw new BookingRequestException(422, "Voucher da het luot su dung.");
        }
        var rawDiscount = voucher.DiscountType == DiscountType.Percent ? subtotal * voucher.DiscountValue / 100 : voucher.DiscountValue;
        var capped = voucher.MaxDiscount.HasValue ? Math.Min(rawDiscount, voucher.MaxDiscount.Value) : rawDiscount;
        var discount = Math.Round(Math.Min(subtotal, capped), 2, MidpointRounding.AwayFromZero);
        return new(subtotal, discount, subtotal - discount, code, voucher.Id);
    }

    public static async Task ReserveAsync(AppDbContext context, Booking booking, DateTime nowUtc)
    {
        if (!booking.VoucherId.HasValue || booking.HoldExpiresAtUtc is not DateTime expiresAt)
        {
            return;
        }
        var voucher = context.Database.IsRelational()
            ? await context.Vouchers
                .FromSqlInterpolated($"SELECT * FROM Vouchers WHERE Id = {booking.VoucherId.Value} FOR UPDATE")
                .SingleOrDefaultAsync()
            : await context.Vouchers.SingleOrDefaultAsync(item => item.Id == booking.VoucherId.Value);
        if (voucher == null)
        {
            throw new BookingRequestException(422, "Voucher khong con ton tai.");
        }
        var activeReservations = await context.VoucherReservations
            .Where(item => item.VoucherId == voucher.Id
                && item.ExpiresAtUtc > nowUtc)
            .ToListAsync();
        var used = await context.VoucherUsages.CountAsync(item => item.VoucherId == voucher.Id);
        if (used + activeReservations.Count >= voucher.UsageLimit)
        {
            throw new BookingRequestException(409, "Voucher vua het luot su dung.");
        }
        if (voucher.PerUserLimit.HasValue)
        {
            if (booking.UserId.HasValue)
            {
                var userUsed = await context.VoucherUsages.CountAsync(item => item.VoucherId == voucher.Id
                    && item.UserId == booking.UserId);
                if (userUsed + activeReservations.Count(item => item.UserId == booking.UserId) >= voucher.PerUserLimit.Value)
                {
                    throw new BookingRequestException(409, "Voucher vua het luot su dung.");
                }
            }
            else if (!string.IsNullOrWhiteSpace(booking.GuestPhone))
            {
                var phoneUsed = await context.VoucherUsages.CountAsync(item => item.VoucherId == voucher.Id
                    && item.GuestPhone == booking.GuestPhone);
                if (phoneUsed + activeReservations.Count(item => item.GuestPhone == booking.GuestPhone) >= voucher.PerUserLimit.Value)
                {
                    throw new BookingRequestException(409, "Voucher vua het luot su dung.");
                }
            }
        }

        context.VoucherReservations.Add(new VoucherReservation
        {
            VoucherId = voucher.Id,
            UserId = booking.UserId,
            GuestPhone = booking.UserId.HasValue ? null : booking.GuestPhone,
            BookingId = booking.Id,
            ReservedAtUtc = nowUtc,
            ExpiresAtUtc = expiresAt
        });
    }

    public static async Task<string> ConsumeAsync(AppDbContext context, Booking booking, DateTime utcNow)
    {
        if (!booking.VoucherId.HasValue)
        {
            return "";
        }
        var id = booking.VoucherId.Value;
        var voucher = context.Database.IsRelational()
            ? await context.Vouchers
                .FromSqlInterpolated($"SELECT * FROM Vouchers WHERE Id = {id} FOR UPDATE")
                .SingleOrDefaultAsync()
            : await context.Vouchers.SingleOrDefaultAsync(v => v.Id == id);
        if (voucher == null || await context.VoucherUsages.AnyAsync(u => u.BookingId == booking.Id))
        {
            return "VOUCHER_UNAVAILABLE";
        }
        var totalUsed = await context.VoucherUsages.CountAsync(u => u.VoucherId == id);
        var otherReserved = await context.VoucherReservations.CountAsync(r => r.VoucherId == id
            && r.BookingId != booking.Id
            && r.ExpiresAtUtc > utcNow);
        if (totalUsed + otherReserved >= voucher.UsageLimit)
        {
            return "VOUCHER_UNAVAILABLE";
        }
        if (voucher.PerUserLimit.HasValue)
        {
            if (booking.UserId.HasValue)
            {
                var userUsed = await context.VoucherUsages.CountAsync(u => u.VoucherId == id
                    && u.UserId == booking.UserId);
                var userReserved = await context.VoucherReservations.CountAsync(r => r.VoucherId == id
                    && r.UserId == booking.UserId
                    && r.BookingId != booking.Id
                    && r.ExpiresAtUtc > utcNow);
                if (userUsed + userReserved >= voucher.PerUserLimit.Value)
                {
                    return "VOUCHER_UNAVAILABLE";
                }
            }
            else if (!string.IsNullOrWhiteSpace(booking.GuestPhone))
            {
                var phoneUsed = await context.VoucherUsages.CountAsync(u => u.VoucherId == id
                    && u.GuestPhone == booking.GuestPhone);
                var phoneReserved = await context.VoucherReservations.CountAsync(r => r.VoucherId == id
                    && r.GuestPhone == booking.GuestPhone
                    && r.BookingId != booking.Id
                    && r.ExpiresAtUtc > utcNow);
                if (phoneUsed + phoneReserved >= voucher.PerUserLimit.Value)
                {
                    return "VOUCHER_UNAVAILABLE";
                }
            }
        }

        var reservation = await context.VoucherReservations.SingleOrDefaultAsync(r => r.BookingId == booking.Id
            && r.VoucherId == id);
        if (reservation != null)
        {
            context.VoucherReservations.Remove(reservation);
        }
        context.VoucherUsages.Add(new VoucherUsage
        {
            BookingId = booking.Id,
            UserId = booking.UserId,
            GuestPhone = booking.UserId.HasValue ? null : booking.GuestPhone,
            VoucherId = id,
            UsedAt = VenueClock.ToVenueLocal(utcNow)
        });
        return "";
    }
}
