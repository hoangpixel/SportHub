using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;

namespace SportHub.API.Services;

public record BookingQuote(decimal Subtotal, decimal Discount, decimal TotalAmount, string? VoucherCode, int? VoucherId);

public static class BookingVoucherPricing
{
    public static string? Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        var normalized = code.Trim().ToUpperInvariant();
        if (!Regex.IsMatch(normalized, "^[A-Z0-9_-]{3,50}$"))
            throw new BookingRequestException(400, "Ma voucher phai gom 3-50 chu, so, dau gach ngang hoac gach duoi.");
        return normalized;
    }

    public static async Task<BookingQuote> QuoteAsync(AppDbContext context, decimal subtotal, string? voucherCode)
    {
        if (subtotal is < 0 or > 9999999999.99m)
            throw new BookingRequestException(409, "Gia san khong hop le.");
        var code = Normalize(voucherCode);
        if (code == null) return new(subtotal, 0, subtotal, null, null);
        var matches = await context.Vouchers.AsNoTracking().Where(voucher => voucher.Code.ToUpper() == code).Take(2).ToListAsync();
        if (matches.Count == 0) throw new BookingRequestException(422, "Ma voucher khong ton tai.");
        if (matches.Count != 1) throw new BookingRequestException(503, "Ma voucher bi trung trong du lieu. Can quan tri vien kiem tra.");
        var voucher = matches[0];
        if (!voucher.IsActive) throw new BookingRequestException(422, "Voucher da ngung ap dung cho don/bao gia moi.");
        if (voucher.ExpiryDate <= CourtUsageReader.LocalNow)
            throw new BookingRequestException(422, "Voucher da het han.");
        if (voucher.MinAmount < 0 || voucher.DiscountValue <= 0 || voucher.UsageLimit < 0
            || !Enum.IsDefined(voucher.DiscountType)
            || (voucher.DiscountType == DiscountType.Percent && voucher.DiscountValue > 100))
            throw new BookingRequestException(422, "Cau hinh voucher khong hop le.");
        if (subtotal < voucher.MinAmount)
            throw new BookingRequestException(422, "Don chua dat gia tri toi thieu cua voucher.");
        if (await context.VoucherUsages.CountAsync(usage => usage.VoucherId == voucher.Id) >= voucher.UsageLimit)
            throw new BookingRequestException(422, "Voucher da het luot su dung.");
        var rawDiscount = voucher.DiscountType == DiscountType.Percent ? subtotal * voucher.DiscountValue / 100 : voucher.DiscountValue;
        var discount = Math.Round(Math.Min(subtotal, rawDiscount), 2, MidpointRounding.AwayFromZero);
        return new(subtotal, discount, subtotal - discount, code, voucher.Id);
    }
}

