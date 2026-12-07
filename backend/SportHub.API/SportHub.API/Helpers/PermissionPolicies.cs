using SportHub.API.Services;

namespace SportHub.API.Helpers;

public static class PermissionPolicies
{
    public static IServiceCollection AddPermissionPolicies(this IServiceCollection services)
    {
        services.AddScoped<AccessAdministrationGuard>();
        services.AddAuthorization(options =>
        {
            options.AddPolicy(TournamentRegistrationService.RegistrationPolicy, p => p.RequireAuthenticatedUser()
                .RequireAssertion(c => c.User.HasClaim("permission", Permissions.RegisterTournament)
                    || c.User.HasClaim("permission", Permissions.ManageTournaments)));
            // Rank Season policies and their runtime/database gates remain independently registered.
            foreach (var permission in Permissions.All.Where(p => p != Permissions.ManageRankSeasons
                && p != Permissions.FinalizeRankSeasons))
            {
                options.AddPolicy(permission, p => p.RequireAuthenticatedUser().RequireClaim("permission", permission));
            }
        });
        return services;
    }
}
