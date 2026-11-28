using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SportHub.API.Data;
using SportHub.API.Helpers;
using SportHub.API.Repositories;
using SportHub.API.Repositories.Interfaces;
using SportHub.API.Services.Interfaces;

namespace SportHub.API.Services;

// Testable registration without constructing/running Program, startup seeders or workers.
public static class SupportInfrastructureRegistration
{
    public static IServiceCollection AddSupportInfrastructure(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<ISupportActorContext, SupportActorContext>();
        services.AddScoped<ISupportResourceOwnershipReader, SupportOwnershipReaderAdapter>();
        services.AddScoped<ISupportAccessPolicy, SupportAccessPolicy>();
        services.AddScoped<ISupportWorkflowStore, SupportWorkflowStore>();
        services.AddScoped<SupportTransaction>();
        services.AddScoped<SupportEventWriter>();
        services.AddScoped<SupportExceptionFilter>();
        services.AddSingleton<SupportEventAppendOnlyInterceptor>();
        services.ConfigureDbContext<AppDbContext>((provider, options) =>
            options.AddInterceptors(provider.GetRequiredService<SupportEventAppendOnlyInterceptor>()));
        return services;
    }
}
