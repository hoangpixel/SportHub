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
    public Task<IActionResult> ContractCustomers(int venueId, [FromQuery] string? keyword = null) => Run("OWNER", async () =>
    {
        Check(await db.Venues.AnyAsync(venue => venue.Id == venueId && venue.OwnerId == Actor), "Không tìm thấy cơ sở.", 404);
        var customerIds = db.Database.SqlQuery<int>($"""
            SELECT DISTINCT b.user_id AS Value FROM bookings b JOIN booking_details d ON d.booking_id=b.id
            JOIN courts c ON c.id=d.court_id WHERE c.venue_id={venueId}
            """);
        var customers = db.Users.Where(user => user.Status == UserStatus.Active && customerIds.Contains(user.Id));
        if (!string.IsNullOrWhiteSpace(keyword))
            customers = customers.Where(user => user.Username.Contains(keyword) ||
                (user.Profile != null && user.Profile.FullName != null && user.Profile.FullName.Contains(keyword)));
        return Ok(await customers.OrderBy(user => user.Username).Take(50).Select(user => new
        {
            id = user.Id,
            username = user.Username,
            full_name = user.Profile == null ? null : user.Profile.FullName
        }).ToListAsync());
    });

    [HttpGet("operations/venues/{id:int}/booking-details")]
    public Task<IActionResult> ScopedBookingDetails(int id, [FromQuery] int page = 1) => Run("ADMIN,OWNER,STAFF", async () =>
    {
        var canRead = (await HttpContext.RequestServices.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(User, Permissions.ViewOwnerBookings)).Succeeded
            || (await HttpContext.RequestServices.GetRequiredService<IAuthorizationService>()
                .AuthorizeAsync(User, Permissions.ManageBookings)).Succeeded;
        if (!canRead) return Forbid();
        Check(page > 0, "Trang không hợp lệ.", 400);
        var venue = await db.Venues.FindAsync(id);
        if (venue is null) return NotFound();
        if (!VenueAccess.CanManage(User, venue.OwnerId)
            && (!VenueAccess.HasRole(User, "STAFF") || !await ContractVenueScope.StaffVenues(db, Actor, Now).ContainsAsync(id)))
            return Forbid();

        return Ok(await Rows("""
            SELECT d.id,d.booking_date,c.name AS court_name,t.start_time,t.end_time,b.status,
                   b.user_id AS customer_id,COALESCE(NULLIF(p.FullName,''),u.Username) AS customer_name
            FROM booking_details d JOIN bookings b ON b.id=d.booking_id JOIN courts c ON c.id=d.court_id
            JOIN time_slots t ON t.id=d.time_slot_id JOIN Users u ON u.Id=b.user_id
            LEFT JOIN UserProfiles p ON p.UserId=u.Id
            WHERE c.venue_id=@p0 ORDER BY d.booking_date DESC,d.id DESC LIMIT 50 OFFSET @p1
            """, id, 50L * (page - 1)));
    });
}
