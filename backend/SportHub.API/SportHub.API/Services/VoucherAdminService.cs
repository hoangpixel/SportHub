using System.Data;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;

namespace SportHub.API.Services;

public sealed record VoucherWriteRequest(
    string? Code,
    string? DiscountType,
    decimal DiscountValue,
    decimal MinAmount,
    DateTime ExpiryDate,
    int UsageLimit,
    bool IsActive = true,
    DateTime? StartDate = null,
    decimal? MaxDiscount = null,
    int? PerUserLimit = null,
    string? Revision = null);
public sealed record VoucherAdminReceipt(
    int Id,
    string Code,
    string DiscountType,
    decimal DiscountValue,
    decimal MinAmount,
    DateTime ExpiryDate,
    int UsageLimit,
    bool IsActive,
    int Used,
    DateTime? StartDate = null,
    decimal? MaxDiscount = null,
    int? PerUserLimit = null,
    string? Revision = null);
public sealed record VoucherUsageReceipt(
    int Id,
    int BookingId,
    string? BookingCode,
    int? UserId,
    decimal Discount,
    DateTime UsedAt,
    string? DisplayName = null);
public sealed record ResultPage<T>(IReadOnlyList<T> Items, int Total, int Skip, int Take);

public sealed class VoucherAdminService(AppDbContext context)
{
    private static readonly SemaphoreSlim MemoryGate = new(1, 1);
    public async Task<ResultPage<VoucherAdminReceipt>> ListAsync(int skip, int take, string? search = null,
        string? status = null, string? discountType = null)
    {
        ValidatePage(skip, take);
        var query = context.Vouchers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var keyword = search.Trim().ToUpperInvariant();
            query = query.Where(voucher => voucher.Code.ToUpper().Contains(keyword));
        }
        var now = CourtUsageReader.LocalNow;
        query = status?.Trim().ToLowerInvariant() switch
        {
            null or "" or "all" => query,
            "stopped" => query.Where(voucher => !voucher.IsActive),
            "expired" => query.Where(voucher => voucher.IsActive && voucher.ExpiryDate <= now),
            "exhausted" => query.Where(voucher => voucher.IsActive && voucher.ExpiryDate > now
                && voucher.VoucherUsages.Count >= voucher.UsageLimit),
            "scheduled" => query.Where(voucher => voucher.IsActive && voucher.ExpiryDate > now
                && voucher.VoucherUsages.Count < voucher.UsageLimit && voucher.StartDate > now),
            "active" => query.Where(voucher => voucher.IsActive && voucher.ExpiryDate > now
                && voucher.VoucherUsages.Count < voucher.UsageLimit
                && (voucher.StartDate == null
                    || voucher.StartDate <= now)),
            _ => throw new BookingRequestException(400, "Trang thai voucher khong hop le.")
        };
        query = discountType?.Trim().ToUpperInvariant() switch
        {
            null or "" or "ALL" => query,
            "PERCENT" => query.Where(voucher => voucher.DiscountType == DiscountType.Percent),
            "FIXED_AMOUNT" => query.Where(voucher => voucher.DiscountType == DiscountType.FixedAmount),
            _ => throw new BookingRequestException(400, "Loai giam khong hop le.")
        };
        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(voucher => voucher.Id)
            .Skip(skip)
            .Take(take)
            .Select(voucher => new VoucherAdminReceipt(
            voucher.Id,
            voucher.Code,
            voucher.DiscountType == DiscountType.Percent ? "PERCENT" : "FIXED_AMOUNT",
            voucher.DiscountValue,
            voucher.MinAmount,
            voucher.ExpiryDate,
            voucher.UsageLimit,
            voucher.IsActive,
            voucher.VoucherUsages.Count,
            voucher.StartDate,
            voucher.MaxDiscount,
            voucher.PerUserLimit,
            voucher.Revision))
            .ToListAsync();
        return new(items, total, skip, take);
    }

    public async Task<ResultPage<VoucherUsageReceipt>> UsagesAsync(
        int voucherId,
        int skip,
        int take,
        bool includeDisplayNames = false)
    {
        ValidatePage(skip, take);
        if (!await context.Vouchers.AnyAsync(voucher => voucher.Id == voucherId))
        {
            throw new BookingRequestException(404, "Khong tim thay voucher.");
        }
        var query = context.VoucherUsages.AsNoTracking().Where(usage => usage.VoucherId == voucherId);
        var total = await query.CountAsync();
        var items = await query
            .OrderByDescending(usage => usage.Id)
            .Skip(skip)
            .Take(take)
            .Select(usage => new VoucherUsageReceipt(
                usage.Id,
                usage.BookingId,
                usage.Booking.BookingCode,
                usage.UserId,
                usage.Booking.Discount,
                usage.UsedAt,
                includeDisplayNames
                    ? (usage.UserId.HasValue
                        ? context.Users
                            .Where(user => user.Id == usage.UserId.Value)
                            .Select(user => user.Profile == null
                                || user.Profile.FullName == null ? null : user.Profile.FullName.Trim())
                            .FirstOrDefault()
                        : usage.Booking.GuestName)
                    : null))
            .ToListAsync();
        return new(items, total, skip, take);
    }

    public Task<VoucherAdminReceipt> SaveAsync(
        int? id,
        VoucherWriteRequest request) =>
        MutateAsync(id, async voucher =>
    {
        var code = BookingVoucherPricing.Normalize(request.Code) ?? throw new BookingRequestException(400, "Ma voucher la bat buoc.");
        var type = request.DiscountType?.ToUpperInvariant() switch
        {
            "PERCENT" => DiscountType.Percent,
            "FIXED_AMOUNT" => DiscountType.FixedAmount,
            _ => throw new BookingRequestException(400, "Loai giam khong hop le.")
        };
        if (request.DiscountValue <= 0
            || request.DiscountValue > 9999999999.99m
            || decimal.Round(request.DiscountValue, 2) != request.DiscountValue
            || type == DiscountType.Percent
                && request.DiscountValue > 100
            || request.MinAmount < 0
            || request.MinAmount > 9999999999.99m
            || decimal.Round(request.MinAmount, 2) != request.MinAmount
            || request.UsageLimit < 0
            || request.PerUserLimit is < 1
            || request.MaxDiscount is < 0
            || request.StartDate.HasValue && request.StartDate.Value >= request.ExpiryDate
            || request.ExpiryDate <= CourtUsageReader.LocalNow
            || request.Revision != null
                && id.HasValue
                && await context.Vouchers
                .Where(x => x.Id == id)
                .Select(x => x.Revision)
                .SingleOrDefaultAsync() != request.Revision)
        {
            throw new BookingRequestException(400, "Kiem tra gia tri giam (percent <=100), minimum, quota va han dung tuong lai (gio Viet Nam).");
        }
        if (await context.Vouchers.AnyAsync(other => other.Id != voucher.Id && other.Code.ToUpper() == code))
        {
            throw new BookingRequestException(409, "Ma voucher da ton tai.");
        }
        var used = id.HasValue ? await context.VoucherUsages.CountAsync(usage => usage.VoucherId == id) : 0;
        if (request.UsageLimit < used)
        {
            throw new BookingRequestException(409, "Quota khong duoc nho hon so luot da dung.");
        }
        voucher.Code = code;
        voucher.DiscountType = type;
        voucher.DiscountValue = request.DiscountValue;
        voucher.MinAmount = request.MinAmount;
        voucher.StartDate = request.StartDate.HasValue ? DateTime.SpecifyKind(request.StartDate.Value, DateTimeKind.Unspecified) : null;
        voucher.ExpiryDate = DateTime.SpecifyKind(request.ExpiryDate, DateTimeKind.Unspecified);
        voucher.MaxDiscount = request.MaxDiscount;
        voucher.PerUserLimit = request.PerUserLimit;
        voucher.Revision = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{code}|{request.DiscountValue}|{request.ExpiryDate:O}|{DateTime.UtcNow.Ticks}"))).ToLowerInvariant();
        voucher.UsageLimit = request.UsageLimit;
        voucher.IsActive = request.IsActive;
    });

    public Task<VoucherAdminReceipt> SetActiveAsync(int id, bool active) => MutateAsync(id, voucher =>
    {
        voucher.IsActive = active;
        return Task.CompletedTask;
    });

    private async Task<VoucherAdminReceipt> MutateAsync(int? id, Func<Voucher, Task> operation)
    {
        var memory = !context.Database.IsRelational();
        if (memory)
        {
            await MemoryGate.WaitAsync();
        }
        try
        {
            await using var transaction = memory ? null : await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            Voucher? voucher;
            if (!id.HasValue)
            {
                voucher = new Voucher();
                context.Vouchers.Add(voucher);
            }
            else if (memory)
            {
                voucher = await context.Vouchers.SingleOrDefaultAsync(voucher => voucher.Id == id);
            }
            else
            {
                voucher = (await context.Vouchers
                    .FromSqlInterpolated($"SELECT * FROM Vouchers WHERE Id = {id.Value} FOR UPDATE")
                    .ToListAsync()).SingleOrDefault();
            }
            if (voucher == null)
            {
                throw new BookingRequestException(404, "Khong tim thay voucher.");
            }
            await operation(voucher);
            await context.SaveChangesAsync();
            if (transaction != null)
            {
                await transaction.CommitAsync();
            }
            var used = await context.VoucherUsages.CountAsync(usage => usage.VoucherId == voucher.Id);
            return new(
                voucher.Id,
                voucher.Code,
                voucher.DiscountType == DiscountType.Percent ? "PERCENT" : "FIXED_AMOUNT",
                voucher.DiscountValue,
                voucher.MinAmount,
                voucher.ExpiryDate,
                voucher.UsageLimit,
                voucher.IsActive,
                used,
                voucher.StartDate,
                voucher.MaxDiscount,
                voucher.PerUserLimit,
                voucher.Revision);
        }
        finally
        {
            if (memory)
            {
                MemoryGate.Release();
            }
        }
    }

    public static void ValidatePage(int skip, int take)
    {
        if (skip < 0 || take is < 1 or > 100)
        {
            throw new BookingRequestException(400, "Phan trang: skip >=0, take 1-100.");
        }
    }
}
