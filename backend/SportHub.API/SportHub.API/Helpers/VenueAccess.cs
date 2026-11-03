using System.Security.Claims;

namespace SportHub.API.Helpers;

public static class VenueAccess
{
    public static int? UserId(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null;

    public static bool IsAdmin(ClaimsPrincipal user) => user.IsInRole("ADMIN");

    public static bool CanManage(ClaimsPrincipal user, int ownerId) =>
        IsAdmin(user) || (user.IsInRole("OWNER") && UserId(user) == ownerId);
}
