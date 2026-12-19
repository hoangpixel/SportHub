using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

[ApiController, Authorize(Policy = PaymentManagementController.AccessPolicy), Route("api/payments")]
public sealed class PaymentManagementController(AppDbContext db, TimeProvider clock) : ControllerBase
{
    public const string AccessPolicy = "BOOKING_PAYMENT_REPORT_ACCESS";
    public static bool CanRead(System.Security.Claims.ClaimsPrincipal user) =>
        user.HasClaim("permission", Permissions.ViewPayments)
        || (VenueAccess.HasRole(user, "OWNER") && user.HasClaim("permission", Permissions.ViewOwnerBookings));
    private IQueryable<PaymentAllocation> Scope()
    {
        var id = VenueAccess.UserId(User);
        var query = db.PaymentAllocations.AsNoTracking();
        if (!id.HasValue)
        {
            return query.Where(x => false);
        }
        if (VenueAccess.IsAdmin(User))
        {
            return query;
        }
        if (VenueAccess.HasRole(User, "OWNER"))
        {
            return query.Where(x => x.OwnerId == id);
        }
        if (VenueAccess.HasRole(User, "STAFF"))
        {
            var venues = ContractVenueScope.StaffVenues(db, id, clock.GetUtcNow().UtcDateTime);
            return query.Where(x => venues.Contains(x.VenueId));
        }
        return query.Where(x => false);
    }
    [HttpGet]
    public async Task<IActionResult> List(
        int page = 1,
        int? ownerId = null,
        int? venueId = null,
        int? courtId = null)
    {
        if (!VenueAccess.HasRole(User, "ADMIN")
            && !VenueAccess.HasRole(User, "OWNER")
            && !VenueAccess.HasRole(User, "STAFF"))
        {
            return Forbid();
        }
        if (page < 1 || page > 10000)
        {
            return BadRequest(new { message = "Trang không hợp lệ." });
        }
        var query = Scope();
        // Filters only narrow an already authorized scope; browser IDs never grant access.
        if (ownerId.HasValue)
        {
            query = query.Where(x => x.OwnerId == ownerId);
        }
        if (venueId.HasValue)
        {
            query = query.Where(x => x.VenueId == venueId);
        }
        if (courtId.HasValue)
        {
            query = query.Where(x => x.CourtId == courtId);
        }
        var revenue = query.Where(x => x.Payment.Status == PaymentStatus.Success && x.Payment.OrderCode != null
            && !x.Payment.IsDemo && !x.Payment.IsMock && x.Payment.ReconciliationReason == null);
        var total = await revenue.SumAsync(x => (decimal?)x.Amount) ?? 0;
        var ids = query.Select(x => x.PaymentId).Distinct();
        var records = await db.Payments
            .AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .OrderByDescending(x => x.Id)
            .Skip((page - 1) * 50)
            .Take(50)
            .Select(x => new
            {
                x.Id,
                x.BookingId,
                x.BookingGroupId,
                BookingCode = x.Booking != null ? x.Booking.BookingCode : null,
                x.OrderCode,
                Status = x.Status.ToString(),
                x.Amount,
                x.ReceivedAmount,
                x.PaidAt,
                x.IsDemo,
                x.ReconciliationReason
            })
            .ToListAsync();
        var paymentIds = records.Select(x => x.Id).ToArray();
        var allocations = await query.Where(x => paymentIds.Contains(x.PaymentId)).Select(x => new
        {
            x.PaymentId,
            x.OwnerId,
            x.VenueId,
            x.CourtId,
            x.Amount
        }).ToListAsync();
        var unattributed = VenueAccess.IsAdmin(User) ? await db.Payments.RealRevenue().Where(x => !db.PaymentAllocations.Any(a => a.PaymentId == x.Id))
            .SumAsync(x => (decimal?)x.Amount) ?? 0 : 0;
        var reviewNotes = VenueAccess.IsAdmin(User) ? await db.PaymentReviewNotes
            .AsNoTracking()
            .Where(x => paymentIds.Contains(x.PaymentId))
            .OrderByDescending(x => x.Id)
            .ToListAsync() : [];
        return Ok(new
        {
            page,
            reviewNotes,
            revenue = total,
            legacyUnattributedRevenue = unattributed,
            records,
            allocations,
            note = "Doanh thu ghi nhận theo booking; tiền về tài khoản payOS chung của demo, không phải số dư owner có thể rút."
        });
    }
    public sealed record ReviewRequest(string Note);
    [HttpPost("{id:int}/review")]
    public async Task<IActionResult> Review(int id, ReviewRequest request)
    {
        if (!VenueAccess.IsAdmin(User))
        {
            return Forbid();
        }
        var note = request.Note?.Trim();
        if (string.IsNullOrEmpty(note) || note.Length > 1000)
        {
            return BadRequest(new { message = "Ghi chú từ 1 đến 1000 ký tự." });
        }
        if (!await db.Payments.AnyAsync(x => x.Id == id && x.OrderCode != null))
        {
            return NotFound();
        }
        db.PaymentReviewNotes.Add(new()
        {
            PaymentId = id,
            AdminId = VenueAccess.UserId(User)!.Value,
            Note = note,
            CreatedAtUtc = clock.GetUtcNow().UtcDateTime
        });
        await db.SaveChangesAsync();
        return Ok(new
        {
            message = "Đã lưu ghi chú. Không thay đổi thanh toán hoặc xác nhận hoàn tiền."
        });
    }
}
