using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Helpers;

namespace SportHub.API.Controllers;

[ApiController]
[Authorize]
public class VenueStaffController(AppDbContext context) : ControllerBase
{
    [Authorize(Policy = Permissions.UpdateOwnVenue)]
    [HttpGet("/api/venue-people")]
    public async Task<IActionResult> FindPeople([FromQuery] string role = "STAFF", [FromQuery] string? keyword = null)
    {
        if (!VenueAccess.IsAdmin(User) && !User.IsInRole("OWNER")) return Forbid();
        if (role != "STAFF" && role != "OWNER") return BadRequest();
        if (role == "OWNER" && !VenueAccess.IsAdmin(User)) return Forbid();
        var query = context.Users.Where(user => user.Status == UserStatus.Active && user.UserRoles.Any(link => link.Role.Name == role));
        if (!string.IsNullOrWhiteSpace(keyword))
            query = query.Where(user => user.Username.Contains(keyword) || user.Profile != null && user.Profile.FullName != null && user.Profile.FullName.Contains(keyword));
        return Ok(await query.OrderBy(user => user.Username).Take(30)
            .Select(user => new { user.Id, user.Username, FullName = user.Profile == null ? null : user.Profile.FullName }).ToListAsync());
    }

    [Authorize(Policy = Permissions.UpdateOwnVenue)]
    [HttpGet("/api/owner/venues/{venueId:int}/staff")]
    public async Task<IActionResult> ListAssignments(int venueId)
    {
        var venue = await context.Venues.FindAsync(venueId);
        if (venue == null) return NotFound();
        if (!VenueAccess.CanManage(User, venue.OwnerId)) return Forbid();
        return Ok(await context.VenueStaffAssignments.Where(assignment => assignment.VenueId == venueId)
            .OrderBy(assignment => assignment.User.Username).Select(assignment => new
            {
                assignment.UserId, assignment.User.Username, FullName = assignment.User.Profile == null ? null : assignment.User.Profile.FullName,
                assignment.IsActive, assignment.AssignedAt, assignment.RevokedAt,
                CanOperate = assignment.IsActive && assignment.User.Status == UserStatus.Active && assignment.User.UserRoles.Any(link => link.Role.Name == "STAFF")
            }).ToListAsync());
    }

    [Authorize(Policy = Permissions.UpdateOwnVenue)]
    [HttpPut("/api/owner/venues/{venueId:int}/staff/{userId:int}")]
    public async Task<IActionResult> Assign(int venueId, int userId)
    {
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;
        var venue = await context.Venues.FindAsync(venueId);
        if (venue == null) return NotFound();
        if (!VenueAccess.CanManage(User, venue.OwnerId)) return Forbid();
        if (venue.Status != "ACTIVE") return Conflict(new { message = "Co so da ngung hoat dong." });
        if (!await context.Users.AnyAsync(user => user.Id == userId && user.Status == UserStatus.Active && user.UserRoles.Any(link => link.Role.Name == "STAFF")))
            return BadRequest(new { message = "Tai khoan phai la STAFF dang hoat dong." });
        var assignment = await context.VenueStaffAssignments.FindAsync(venueId, userId);
        if (assignment == null)
        {
            assignment = new VenueStaffAssignment { VenueId = venueId, UserId = userId };
            context.VenueStaffAssignments.Add(assignment);
        }
        if (!assignment.IsActive) assignment.AssignedAt = DateTime.UtcNow;
        assignment.IsActive = true;
        assignment.RevokedAt = null;
        await context.SaveChangesAsync();
        if (transaction != null) await transaction.CommitAsync();
        return NoContent();
    }

    [Authorize(Policy = Permissions.UpdateOwnVenue)]
    [HttpDelete("/api/owner/venues/{venueId:int}/staff/{userId:int}")]
    public async Task<IActionResult> Revoke(int venueId, int userId)
    {
        var venue = await context.Venues.FindAsync(venueId);
        if (venue == null) return NotFound();
        if (!VenueAccess.CanManage(User, venue.OwnerId)) return Forbid();
        var assignment = await context.VenueStaffAssignments.FindAsync(venueId, userId);
        if (assignment == null) return NotFound();
        assignment.IsActive = false;
        assignment.RevokedAt = DateTime.UtcNow;
        await context.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = Permissions.ViewVenues)]
    [HttpGet("/api/staff/venues")]
    public async Task<IActionResult> AssignedVenues()
    {
        if (!User.IsInRole("STAFF")) return Forbid();
        var userId = VenueAccess.UserId(User);
        return Ok(await context.VenueStaffAssignments.Where(assignment => assignment.UserId == userId && assignment.IsActive
                && assignment.User.Status == UserStatus.Active && assignment.User.UserRoles.Any(link => link.Role.Name == "STAFF"))
            .OrderBy(assignment => assignment.Venue.Name)
            .Select(assignment => new { assignment.Venue.Id, assignment.Venue.Name, assignment.Venue.Address, assignment.Venue.Status }).ToListAsync());
    }
}
