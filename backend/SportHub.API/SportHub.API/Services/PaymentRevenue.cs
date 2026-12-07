using SportHub.API.Entities;
using SportHub.API.Enums;
using Microsoft.EntityFrameworkCore;

namespace SportHub.API.Services;

public static class PaymentRevenue
{
    // Revenue consumers must use collected money, excluding mock/demo and unresolved receipts.
    public static IQueryable<Payment> RealRevenue(this IQueryable<Payment> payments) =>
        payments.Where(p =>
        p.Status == PaymentStatus.Success
            && p.OrderCode != null
            && !p.IsMock
            && !p.IsDemo
            && p.ReconciliationReason == null);

    public static Task<decimal> RealRevenueAmountAsync(
        this IQueryable<Payment> payments,
        CancellationToken cancellationToken = default) =>
        payments.RealRevenue().SumAsync(p => p.ReceivedAmount, cancellationToken);
}
