using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

public static class SupportReplyRegistration
{
    public static IServiceCollection AddSupportReplies(this IServiceCollection services)
    {
        services.AddScoped<ISupportReplyService, SupportReplyService>();
        return services;
    }
}
