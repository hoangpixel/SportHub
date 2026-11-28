using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public static class SupportAdministrationRegistration
{
    public static IServiceCollection AddSupportAdministration(this IServiceCollection services)
    {
        services.AddScoped<ISupportConversationAdminService, SupportConversationAdminService>();
        services.AddScoped<ISupportContactGrantAdminService, SupportContactGrantAdminService>();
        return services;
    }
}
