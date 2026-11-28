using System.Security.Claims;

using SportHub.API.Data;
using SportHub.API.Entities;
using SportHub.API.Enums;

namespace SportHub.API.Helpers;

public static class VenueAccess
{
    public static int? UserId(ClaimsPrincipal? user) =>
        user == null ? null : (int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("id"), out var userId) ? userId : null);

    public static bool HasRole(ClaimsPrincipal? user, string role) =>
        user != null && (
            user.IsInRole(role) ||
            user.Claims.Any(c => (c.Type == ClaimTypes.Role || c.Type == "role" || c.Type == "roles" || c.Type.EndsWith("/role"))
                && (string.Equals(c.Value, role, StringComparison.OrdinalIgnoreCase) || string.Equals(c.Value, "ROLE_" + role, StringComparison.OrdinalIgnoreCase))));

    public static bool IsAdmin(ClaimsPrincipal? user) => HasRole(user, "ADMIN");

    public static bool CanManage(ClaimsPrincipal? user, int ownerId) =>
        IsAdmin(user) || (HasRole(user, "OWNER") && UserId(user) == ownerId);

    public static IQueryable<Venue> OperationalVenues(AppDbContext context, ClaimsPrincipal user)
    {
        var userId = UserId(user);
        if (IsAdmin(user)) return context.Venues;
        if (HasRole(user, "OWNER")) return context.Venues.Where(venue => venue.OwnerId == userId);
        if (!HasRole(user, "STAFF")) return context.Venues.Where(venue => false);
        return context.Venues.Where(venue => context.VenueStaffAssignments.Any(assignment => assignment.VenueId == venue.Id
            && assignment.UserId == userId && assignment.IsActive && assignment.User.Status == UserStatus.Active
            && assignment.User.UserRoles.Any(link => link.Role.Name == "STAFF")));
    }
}
