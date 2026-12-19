using System.Security.Claims;

using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;
using SportHub.API.Services;
using Microsoft.EntityFrameworkCore;

namespace SportHub.API.Helpers;

public static class VenueAccess
{
    public static int? UserId(ClaimsPrincipal? user) =>
        user == null ? null : (int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("id"), out var userId) ? userId : null);

    public static bool HasRole(ClaimsPrincipal? user, string role) =>
        user != null
            && (
            user.IsInRole(role)
                ||
            user.Claims.Any(c => (c.Type == ClaimTypes.Role
                || c.Type == "role"
                || c.Type == "roles"
                || c.Type.EndsWith("/role"))
                && (string.Equals(
                    c.Value,
                    role,
                    StringComparison.OrdinalIgnoreCase)
                    || string.Equals(
                    c.Value,
                    "ROLE_" + role,
                    StringComparison.OrdinalIgnoreCase))));

    public static bool IsAdmin(ClaimsPrincipal? user) => HasRole(user, "ADMIN");

    public static bool CanManage(ClaimsPrincipal? user, int ownerId) =>
        IsAdmin(user) || (HasRole(user, "OWNER") && UserId(user) == ownerId);

    public static async Task<bool> MayOperateVenue(ClaimsPrincipal actor, IContractVenueScope contracts,
        int venueId, int ownerId, DateTime now, CancellationToken token = default)
    {
        if (UserId(actor) is not int id)
        {
            return false;
        }
        if (IsAdmin(actor))
        {
            return true;
        }
        if (HasRole(actor, "OWNER"))
        {
            return id == ownerId && await contracts.OwnerEntitled(id, now, token);
        }
        if (!HasRole(actor, "STAFF"))
        {
            return false;
        }
        var assignment = contracts.StaffAssignments(now).Where(scope => scope.VenueId == venueId
            && scope.StaffId == id);
        return await assignment.AnyAsync(token);
    }

    public static IQueryable<Venue> OperationalVenues(AppDbContext context, ClaimsPrincipal user)
    {
        var userId = UserId(user);
        if (IsAdmin(user))
        {
            return context.Venues;
        }
        if (HasRole(user, "OWNER"))
        {
            return context.Venues.Where(venue => venue.OwnerId == userId);
        }
        if (!HasRole(user, "STAFF"))
        {
            return context.Venues.Where(venue => false);
        }
        var venueIds = ContractVenueScope.StaffVenues(context, userId, DateTime.UtcNow);
        return context.Venues.Where(venue => venueIds.Contains(venue.Id));
    }
}
