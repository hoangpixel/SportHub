using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public static class SupportCreationRegistration
{
    public static IServiceCollection AddSupportCreation(this IServiceCollection services)
    {
        services.AddScoped<ISupportCreationService, SupportCreationService>();
        return services;
    }
}
