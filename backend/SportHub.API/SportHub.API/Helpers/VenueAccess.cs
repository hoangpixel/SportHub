using System.Security.Claims;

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
}
