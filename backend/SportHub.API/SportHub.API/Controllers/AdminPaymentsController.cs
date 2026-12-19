using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Controllers;

[ApiController]
[Authorize(Policy = Permissions.ViewPayments)]
[Route("api/admin/payments")]
public sealed class AdminPaymentsController(AppDbContext context) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        int page = 1,
        int size = 20,
        CancellationToken cancellationToken = default)
    {
        var isAdmin = VenueAccess.IsAdmin(User);
        if (!VenueAccess.UserId(User).HasValue
            || (!isAdmin && !VenueAccess.HasRole(User, "OWNER") && !VenueAccess.HasRole(User, "STAFF")))
        {
            return Forbid();
        }
        if (size is < 1 or > 100 || page < 1 || (long)(page - 1) * size > int.MaxValue)
        {
            return BadRequest(new { message = "Thông số phân trang không hợp lệ." });
        }
        await using var snapshot = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken) : null;
        var payments = context.Payments.AsNoTracking();
        if (!isAdmin)
        {
            var venueIds = VenueAccess.OperationalVenues(context, User).Select(venue => venue.Id);
            var courtIds = context.Courts
                .Where(court => venueIds.Contains(court.VenueId))
                .Select(court => court.Id);
            payments = payments.Where(payment => payment.Booking != null && payment.Booking.BookingDetails.Any()
                && payment.Booking.BookingDetails.All(detail => courtIds.Contains(detail.CourtId)));
        }

        var totalItems = await payments.CountAsync(cancellationToken);
        var realPayments = payments.Where(payment => !payment.IsMock && !payment.IsDemo);
        var paymentStats = await realPayments
            .GroupBy(payment => new
            {
                payment.Status,
                payment.PaymentMethod
            })
            .Select(group => new
            {
                group.Key.Status,
                group.Key.PaymentMethod,
                Count = group.Count(),
                Amount = group.Sum(payment => payment.ReceivedAmount > 0 ? payment.ReceivedAmount : payment.Amount)
            })
            .ToListAsync(cancellationToken);
        var manuallyRefunded = context.Bookings.AsNoTracking()
            .Where(booking => booking.RefundStatus == "REFUNDED" && booking.RefundAmount > 0
                && realPayments.Any(payment => payment.BookingId == booking.Id
                    && (payment.Status == PaymentStatus.Success || payment.ReceivedAmount > 0)));
        var manualRefundTotal = await manuallyRefunded.SumAsync(booking => booking.RefundAmount, cancellationToken) ?? 0;
        // A completed manual refund already records the amount for the whole booking.
        var legacyRefundTotal = await context.BookingRefunds
            .AsNoTracking()
            .Where(refund => !refund.IsMock && !manuallyRefunded.Any(booking => booking.Id == refund.BookingId)
                && realPayments.Any(payment => payment.Id == refund.PaymentId && payment.BookingId == refund.BookingId))
            .SumAsync(refund => (decimal?)refund.Amount, cancellationToken) ?? 0;

        var rows = await payments
            .OrderByDescending(payment => payment.Id)
            .Skip((page - 1) * size)
            .Take(size)
            .Select(payment => new
            {
                payment.Id,
                payment.BookingId,
                payment.BookingGroupId,
                BookingCode = payment.Booking != null ? payment.Booking.BookingCode : null,
                CustomerName = payment.Booking == null ? null
                    : payment.Booking.User != null
                        ? (payment.Booking.User.Profile != null
                            && !string.IsNullOrEmpty(payment.Booking.User.Profile.FullName)
                            ? payment.Booking.User.Profile.FullName : payment.Booking.User.Username)
                        : payment.Booking.GuestName,
                payment.Amount,
                payment.ReceivedAmount,
                payment.PaidAt,
                payment.Status,
                payment.PaymentMethod,
                payment.OrderCode,
                payment.IsMock,
                payment.IsDemo,
                payment.ReconciliationReason,
                BookingRefundStatus = payment.Booking != null ? payment.Booking.RefundStatus : null
            })
            .ToListAsync(cancellationToken);
        if (snapshot != null)
        {
            await snapshot.CommitAsync(cancellationToken);
        }
        var successful = paymentStats.Where(group => group.Status == PaymentStatus.Success).ToArray();

        return Ok(new
        {
            TotalItems = totalItems,
            TotalReceived = successful.Sum(group => group.Amount),
            SuccessfulCount = successful.Sum(group => group.Count),
            FailedCount = paymentStats.Where(group => group.Status == PaymentStatus.Failed).Sum(group => group.Count),
            RefundTotal = manualRefundTotal + legacyRefundTotal,
            Methods = paymentStats.GroupBy(group => group.PaymentMethod)
                .Select(group => new
                {
                    Method = group.Key.ToString(),
                    Count = group.Sum(row => row.Count)
                }),
            Items = rows.Select(row => new
            {
                row.Id,
                row.BookingId,
                row.BookingGroupId,
                row.BookingCode,
                row.CustomerName,
                row.Amount,
                row.ReceivedAmount,
                PaidAt = row.PaidAt.HasValue ? DateTime.SpecifyKind(row.PaidAt.Value, DateTimeKind.Utc) : (DateTime?)null,
                Status = row.Status.ToString(),
                Method = row.PaymentMethod.ToString(),
                row.OrderCode,
                row.IsMock,
                row.IsDemo,
                row.ReconciliationReason,
                row.BookingRefundStatus
            })
        });
    }
}
