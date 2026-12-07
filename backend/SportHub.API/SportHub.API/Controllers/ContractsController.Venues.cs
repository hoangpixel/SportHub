using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Enums;
using SportHub.API.Helpers;
using SportHub.API.Services;

namespace SportHub.API.Controllers;

public sealed partial class ContractsController
{
    [HttpGet("owner/contracts/{contractId:long}/venues")]
    public Task<IActionResult> ContractVenues(long contractId) => Run("OWNER", async () =>
    {
        await RequireRow("SELECT id FROM owner_staff_contracts WHERE id=@p0 AND owner_user_id=@p1", contractId, Actor);
        return Ok(await Rows("""
            SELECT v.id,v.name FROM venues v JOIN venue_staff_assignments a ON a.VenueId=v.id
            WHERE v.owner_id=@p0 AND a.staff_contract_id=@p1 AND a.IsActive=true AND a.RevokedAt IS NULL
            ORDER BY v.name
            """, Actor, contractId));
    });

    [HttpGet("owner/contracts/venues/{venueId:int}/customers")]
    public Task<IActionResult> ContractCustomers(
        int venueId,
        [FromQuery] string? keyword = null) =>
        Run("OWNER", async () =>
    {
        Check(
            await db.Venues.AnyAsync(venue => venue.Id == venueId
            && venue.OwnerId == Actor),
            "Không tìm thấy cơ sở.",
            404);
        var customerIds = (from detail in db.BookingDetails
                           join court in db.Courts on detail.CourtId equals court.Id
                           where court.VenueId == venueId
                           select detail.Booking.UserId).Distinct();
        var customers = db.Users.Where(user => user.Status == UserStatus.Active && customerIds.Contains(user.Id));
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            customers = customers.Where(user => user.Username.Contains(keyword) ||
                (user.Profile != null && user.Profile.FullName != null && user.Profile.FullName.Contains(keyword)));
        }
        return Ok(await customers.OrderBy(user => user.Username).Take(50).Select(user => new
        {
            id = user.Id,
            username = user.Username,
            full_name = user.Profile == null ? null : user.Profile.FullName
        }).ToListAsync());
    });

    [HttpGet("operations/venues/{id:int}/booking-details")]
    public Task<IActionResult> ScopedBookingDetails(
        int id,
        [FromQuery] int page = 1) =>
        Run("ADMIN,OWNER,STAFF", async () =>
    {
        var canRead = (await HttpContext.RequestServices.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(User, Permissions.ViewOwnerBookings)).Succeeded
            || (await HttpContext.RequestServices.GetRequiredService<IAuthorizationService>()
                .AuthorizeAsync(User, Permissions.ManageBookings)).Succeeded;
        if (!canRead)
        {
            return Forbid();
        }
        Check(page > 0, "Trang không hợp lệ.", 400);
        var venue = await db.Venues.FindAsync(id);
        if (venue is null)
        {
            return NotFound();
        }
        if (!VenueAccess.CanManage(User, venue.OwnerId)
            && (!VenueAccess.HasRole(User, "STAFF")
                || !await ContractVenueScope.StaffVenues(
                db,
                Actor,
                Now).ContainsAsync(id)))
        {
            return Forbid();
        }
        var details = from detail in db.BookingDetails.AsNoTracking()
                      join court in db.Courts on detail.CourtId equals court.Id
                      join slot in db.TimeSlots on detail.TimeSlotId equals slot.Id
                      where court.VenueId == id
                      let customer = detail.Booking.User
                      let profile = customer.Profile
                      orderby detail.Date descending, detail.Id descending
                      select new
                      {
                          id = detail.Id,
                          booking_date = DateTime.SpecifyKind(detail.Date, DateTimeKind.Utc),
                          court_name = court.Name,
                          start_time = slot.StartTime,
                          end_time = slot.EndTime,
                          status = (int)detail.Booking.Status,
                          customer_id = detail.Booking.UserId,
                          customer_name = profile != null && profile.FullName != null && profile.FullName != ""
                              ? profile.FullName : customer.Username
                      };
        var offset = (int)Math.Min(50L * (page - 1), int.MaxValue);
        return Ok(await details.Skip(offset).Take(50).ToListAsync());
    });
}
