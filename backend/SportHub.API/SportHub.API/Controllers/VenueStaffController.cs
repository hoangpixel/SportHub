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
    [HttpGet("/api/venue-people")]
    public async Task<IActionResult> FindPeople([FromQuery] string role = "STAFF", [FromQuery] string? keyword = null)
    {
        var isAdmin = VenueAccess.IsAdmin(User);
        var isOwner = VenueAccess.HasRole(User, "OWNER");
        if (!isAdmin && !isOwner) return Forbid();
        if (role != "STAFF" && role != "OWNER") return BadRequest(new { message = "Vai trò tìm kiếm không hợp lệ." });
        if (string.Equals(role, "OWNER", StringComparison.OrdinalIgnoreCase) && !isAdmin) return Forbid();

        var roleUpper = role.ToUpperInvariant();
        var query = context.Users.AsNoTracking().Where(user => user.Status == UserStatus.Active &&
            user.UserRoles.Any(link => link.Role.Name.ToUpper() == roleUpper || link.Role.Name.ToUpper() == "ROLE_" + roleUpper));

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            query = query.Where(user => user.Username.Contains(kw) || (user.Profile != null && user.Profile.FullName != null && user.Profile.FullName.Contains(kw)));
        }

        return Ok(await query.OrderBy(user => user.Username).Take(50)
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
        if (venue.Status != "ACTIVE") return Conflict(new { message = "Cơ sở đã ngừng hoạt động." });
        if (!await context.Users.AnyAsync(user => user.Id == userId && user.Status == UserStatus.Active && user.UserRoles.Any(link => link.Role.Name == "STAFF")))
            return BadRequest(new { message = "Tài khoản phải là STAFF đang hoạt động." });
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
        if (!VenueAccess.HasRole(User, "STAFF")) return Forbid();
        var userId = VenueAccess.UserId(User);
        return Ok(await context.VenueStaffAssignments.Where(assignment => assignment.UserId == userId && assignment.IsActive
                && assignment.User.Status == UserStatus.Active && assignment.User.UserRoles.Any(link => link.Role.Name == "STAFF"))
            .OrderBy(assignment => assignment.Venue.Name)
            .Select(assignment => new { assignment.Venue.Id, assignment.Venue.Name, assignment.Venue.Address, assignment.Venue.Status }).ToListAsync());
    }
}
