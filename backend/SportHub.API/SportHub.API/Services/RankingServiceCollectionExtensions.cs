using Microsoft.Extensions.DependencyInjection.Extensions;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public static class RankingServiceCollectionExtensions
{
    public static IServiceCollection AddRankSeasonFinalization(this IServiceCollection services)
    {
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddScoped<ISeasonMatchCompletionGate, UnavailableSeasonMatchCompletionGate>();
        services.AddScoped<IRankSeasonFinalizeService, RankSeasonFinalizeService>();
        services.AddScoped<IRankedMatchRatingPolicy, TeamEloPolicyV1>();
        services.AddScoped<Repositories.MatchIntegrationRepository>();
        services.AddScoped<RankedMatchService>();
        services.AddScoped<SeasonEnrollmentService>();
        services.AddScoped<RankSeasonVoidService>();
        services.AddAuthorization(o => o.AddPolicy(Helpers.Permissions.ManageRankSeasons,
            p => p.RequireAuthenticatedUser().RequireClaim("permission", Helpers.Permissions.ManageRankSeasons)));
        return services;
    }
}
