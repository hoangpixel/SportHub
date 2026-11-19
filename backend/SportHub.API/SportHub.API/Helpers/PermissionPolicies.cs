using Microsoft.AspNetCore.Authorization;

namespace SportHub.API.Helpers;

public static class PermissionPolicies
{
    private static readonly HashSet<string> VenueAdminPermissions =
    [
        Permissions.ViewVenues, Permissions.CreateVenue, Permissions.UpdateOwnVenue,
        Permissions.ViewCourts, Permissions.ManageOwnCourts, Permissions.OperateCourts
    ];

    public static void Configure(AuthorizationOptions options)
    {
        foreach (var permission in Permissions.All)
        {
            options.AddPolicy(permission, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireAssertion(context => context.User.HasClaim("permission", permission)
                    || (VenueAdminPermissions.Contains(permission) && VenueAccess.IsAdmin(context.User)));
            });
        }
    }
}
