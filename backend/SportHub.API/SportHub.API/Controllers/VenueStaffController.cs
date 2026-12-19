using SportHub.API.Services;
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
public class VenueStaffController(AppDbContext context, IContractVenueScope contractScope) : ControllerBase
{
    [Authorize(Policy = Permissions.UpdateOwnVenue)]
    [HttpGet("/api/venue-people")]
    public async Task<IActionResult> FindPeople(
        [FromQuery] string role = "STAFF",
        [FromQuery] string? keyword = null,
        [FromQuery] int? venueId = null)
    {
        var isAdmin = VenueAccess.IsAdmin(User);
        var isOwner = VenueAccess.HasRole(User, "OWNER");
        if (!isAdmin && !isOwner)
        {
            return Forbid();
        }
        var roleUpper = role.Trim().ToUpperInvariant();
        if (roleUpper is not ("STAFF" or "OWNER"))
        {
            return BadRequest(new { message = "Vai trò tìm kiếm không hợp lệ." });
        }
        if (roleUpper == "OWNER" && !isAdmin)
        {
            return Forbid();
        }
        var query = context.Users
            .AsNoTracking()
            .Where(user => user.Status == UserStatus.Active
                && user.UserRoles.Any(link => link.Role.Name.ToUpper() == roleUpper
                || link.Role.Name.ToUpper() == "ROLE_" + roleUpper));

        if (roleUpper == "STAFF")
        {
            var ownerId = VenueAccess.UserId(User);
            if (venueId.HasValue)
            {
                var venue = await context.Venues.FindAsync(venueId.Value);
                if (venue is null)
                {
                    return NotFound();
                }
                if (!VenueAccess.CanManage(User, venue.OwnerId))
                {
                    return Forbid();
                }
                ownerId = venue.OwnerId;
            }
            else if (isAdmin)
            {
                return BadRequest(new { message = "Vui lòng chọn cơ sở để tìm nhân viên của chủ sở hữu." });
            }
            if (ownerId is null)
            {
                return Forbid();
            }
            var employees = contractScope.ActiveEmployees(ownerId.Value, DateTime.UtcNow);
            query = query.Where(user => employees.Contains(user.Id));
        }

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var kw = keyword.Trim();
            query = query.Where(user => user.Username.Contains(kw)
                || (user.Profile != null
                && user.Profile.FullName != null
                && user.Profile.FullName.Contains(kw)));
        }

        return Ok(await query.OrderBy(user => user.Username).Take(50)
            .Select(user => new
            {
                user.Id,
                user.Username,
                FullName = user.Profile == null ? null : user.Profile.FullName
            }).ToListAsync());
    }

    [Authorize(Policy = Permissions.UpdateOwnVenue)]
    [HttpGet("/api/owner/venues/{venueId:int}/staff")]
    public async Task<IActionResult> ListAssignments(int venueId)
    {
        var venue = await context.Venues.FindAsync(venueId);
        if (venue == null)
        {
            return NotFound();
        }
        if (!VenueAccess.CanManage(User, venue.OwnerId))
        {
            return Forbid();
        }
        var now = DateTime.UtcNow;
        var staffScope = contractScope.StaffAssignments(now);
        var employees = contractScope.ActiveEmployees(venue.OwnerId, now);
        return Ok(await context.VenueStaffAssignments
            .Where(assignment => assignment.VenueId == venueId
                && employees.Contains(assignment.UserId) && assignment.User.Status == UserStatus.Active
                && assignment.User.UserRoles.Any(link => link.Role.Name == "STAFF" || link.Role.Name == "ROLE_STAFF"))
            .OrderBy(assignment => assignment.User.Username)
            .Select(assignment => new
            {
                assignment.UserId,
                assignment.User.Username,
                FullName = assignment.User.Profile == null ? null : assignment.User.Profile.FullName,
                assignment.IsActive,
                assignment.AssignedAt,
                assignment.RevokedAt,
                CanOperate = staffScope.Any(scope => scope.VenueId == venueId && scope.StaffId == assignment.UserId)
            })
            .ToListAsync());
    }

    [Authorize(Policy = Permissions.UpdateOwnVenue)]
    [HttpPut("/api/owner/venues/{venueId:int}/staff/{userId:int}")]
    public async Task<IActionResult> Assign(int venueId, int userId)
    {
        await using var transaction = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable) : null;
        var venue = await context.Venues.FindAsync(venueId);
        if (venue == null)
        {
            return NotFound();
        }
        if (!VenueAccess.CanManage(User, venue.OwnerId))
        {
            return Forbid();
        }
        if (venue.Status != "ACTIVE")
        {
            return Conflict(new { message = "Cơ sở đã ngừng hoạt động." });
        }
        if (!await context.Users.AnyAsync(user => user.Id == userId && user.Status == UserStatus.Active
            && user.UserRoles.Any(link => link.Role.Name == "STAFF" || link.Role.Name == "ROLE_STAFF")))
        {
            return BadRequest(new { message = "Tài khoản phải là STAFF đang hoạt động." });
        }
        var now = DateTime.UtcNow;
        var contract = await contractScope.FindAssignableContract(venue.OwnerId, userId, now);
        if (!contract.HasValue)
        {
            var isEmployee = await contractScope.ActiveEmployees(venue.OwnerId, now).ContainsAsync(userId);
            return StatusCode(403, new
            {
                message = isEmployee
                ? "Chủ cơ sở chưa có kỳ phí nền tảng còn hiệu lực."
                : "Nhân viên chưa có hợp đồng hiệu lực với chủ cơ sở này."
            });
        }
        var assignment = await context.VenueStaffAssignments.FindAsync(venueId, userId);
        if (assignment == null)
        {
            assignment = new VenueStaffAssignment
            {
                VenueId = venueId,
                UserId = userId
            };
            context.VenueStaffAssignments.Add(assignment);
        }
        if (!assignment.IsActive)
        {
            assignment.AssignedAt = DateTime.UtcNow;
        }
        assignment.IsActive = true;
        assignment.RevokedAt = null;
        await context.SaveChangesAsync();
        await contractScope.BindAssignment(venueId, userId, contract.Value);
        if (transaction != null)
        {
            await transaction.CommitAsync();
        }
        return NoContent();
    }

    [Authorize(Policy = Permissions.UpdateOwnVenue)]
    [HttpDelete("/api/owner/venues/{venueId:int}/staff/{userId:int}")]
    public async Task<IActionResult> Revoke(int venueId, int userId)
    {
        var venue = await context.Venues.FindAsync(venueId);
        if (venue == null)
        {
            return NotFound();
        }
        if (!VenueAccess.CanManage(User, venue.OwnerId))
        {
            return Forbid();
        }
        var assignment = await context.VenueStaffAssignments.FindAsync(venueId, userId);
        if (assignment == null)
        {
            return NotFound();
        }
        if (assignment.IsActive)
        {
            assignment.RevokedAt = DateTime.UtcNow;
        }
        assignment.IsActive = false;
        await context.SaveChangesAsync();
        return NoContent();
    }

    [Authorize(Policy = Permissions.ViewVenues)]
    [HttpGet("/api/staff/venues")]
    public async Task<IActionResult> AssignedVenues()
    {
        if (!VenueAccess.HasRole(User, "STAFF"))
        {
            return Forbid();
        }
        var userId = VenueAccess.UserId(User);
        var venues = contractScope.StaffAssignments(DateTime.UtcNow)
            .Where(scope => scope.StaffId == userId)
            .Select(scope => scope.VenueId);
        var result = await context.Venues
            .Where(venue => venues.Contains(venue.Id))
            .OrderBy(venue => venue.Name)
            .Select(VenuesController.Summary)
            .ToListAsync();
        await VenuesController.PopulatePublicReviewStatsAsync(context, result);
        return Ok(result);
    }
}
