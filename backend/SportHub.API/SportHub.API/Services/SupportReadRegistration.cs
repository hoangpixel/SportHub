using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public static class SupportReadRegistration
{
    public static IServiceCollection AddSupportReads(this IServiceCollection services)
    {
        services.AddScoped<ISupportReadService, SupportReadService>();
        services.AddScoped<ISupportEventHistoryService, SupportEventHistoryService>();
        return services;
    }
}
