using Microsoft.Extensions.DependencyInjection.Extensions;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public static class RankingServiceCollectionExtensions
{
    public static IServiceCollection AddRankSeasonFinalization(this IServiceCollection services)
    {
        services.TryAddSingleton<TimeProvider>(TimeProvider.System);
        services.AddSingleton(p => new RankSeasonRuntimePolicy(p.GetService<IConfiguration>(), p.GetService<IHostEnvironment>()));
        services.AddScoped<ControlledSeasonCompletionGate>();
        services.AddScoped<ISeasonMatchCompletionGate>(p => p.GetRequiredService<RankSeasonRuntimePolicy>().ControlledEnabled
            ? p.GetRequiredService<ControlledSeasonCompletionGate>() : new UnavailableSeasonMatchCompletionGate());
        services.AddScoped<RankSeasonFinalizeService>();
        services.AddScoped<IRankSeasonFinalizeService>(p => p.GetRequiredService<RankSeasonFinalizeService>());
        services.AddScoped<MatchEvidenceCompletionGate>();
        services.AddScoped<SeasonFinalizationInspector>();
        services.AddScoped<IRankedMatchRatingPolicy, TeamEloPolicyV1>();
        services.AddScoped<Repositories.MatchIntegrationRepository>();
        services.AddScoped<RankedMatchService>();
        services.AddScoped<SeasonEnrollmentService>();
        services.AddScoped<RankInitializationService>();
        services.AddScoped<RankSeasonVoidService>();
        services.AddScoped<SeasonRankingReader>();
        services.AddScoped<Repositories.IPersonalMatchHistoryRepository, Repositories.PersonalMatchHistoryRepository>();
        services.AddScoped<PersonalMatchHistoryReader>();
        services.AddScoped<SeasonLifecycleService>();
        services.AddScoped<RankSeasonAdminReader>();
        services.AddOptions<SeasonLifecycleSchedulerOptions>()
            .Configure<IConfiguration, RankSeasonRuntimePolicy>((options, configuration, runtime) =>
            {
                var section = configuration.GetSection(SeasonLifecycleSchedulerOptions.Section);
                options.Enabled = section.GetValue<bool>(nameof(options.Enabled));
                options.PollIntervalSeconds = section.GetValue(nameof(options.PollIntervalSeconds), options.PollIntervalSeconds);
                options.BatchSize = section.GetValue(nameof(options.BatchSize), options.BatchSize);
                if (runtime.Mode == RankSeasonRuntimePolicy.ControlledE2EMode)
                {
                    options.SeasonIds = section.GetSection(nameof(options.SeasonIds)).Get<int[]>();
                }
            })
            .PostConfigure<RankSeasonRuntimePolicy>((options, runtime) =>
            {
                options.Enabled &= runtime.SchedulerAllowed;
                if (runtime.GlobalAutomation)
                {
                    options.SeasonIds = null;
                }
            })
            .Validate(o => o.IsValid(), "Poll interval must be 10..3600 seconds and batch size 1..100.").ValidateOnStart();
        services.AddSingleton<SeasonLifecycleMonitor>();
        services.AddSingleton<SeasonLifecycleTickService>();
        services.AddHostedService<SeasonLifecycleWorker>();
        services.AddSingleton<ISeasonLifecycleTickRunner>(p => p.GetRequiredService<SeasonLifecycleTickService>());
        services.AddAuthorization(o => o.AddPolicy(Helpers.Permissions.ManageRankSeasons,
            p => p.RequireAuthenticatedUser().RequireClaim("permission", Helpers.Permissions.ManageRankSeasons)));
        services.AddAuthorization(o => o.AddPolicy(Helpers.Permissions.FinalizeRankSeasons,
            p => p.RequireAuthenticatedUser().RequireClaim("permission", Helpers.Permissions.FinalizeRankSeasons)));
        return services;
    }
}
