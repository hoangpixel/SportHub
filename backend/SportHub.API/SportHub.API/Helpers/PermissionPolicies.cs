using Microsoft.AspNetCore.Authorization;

namespace SportHub.API.Helpers;

public static class PermissionPolicies
{
    public static void Configure(AuthorizationOptions options)
    {
        foreach (var permission in Permissions.All)
            options.AddPolicy(permission, policy =>
                policy.RequireAuthenticatedUser().RequireClaim("permission", permission));
    }
}
