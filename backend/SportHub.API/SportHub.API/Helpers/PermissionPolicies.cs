using Microsoft.AspNetCore.Authorization;

namespace SportHub.API.Helpers;

public static class PermissionPolicies
{
    public static void Configure(AuthorizationOptions options)
    {
        foreach (var permission in Permissions.All)
        {
            options.AddPolicy(permission, policy =>
            {
                policy.RequireAuthenticatedUser();
                policy.RequireAssertion(context => VenueAccess.IsAdmin(context.User)
                    || context.User.HasClaim("permission", permission));
            });
        }
    }
}
