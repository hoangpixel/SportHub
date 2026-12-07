namespace SportHub.API.Services;

public static class SupportNotificationRegistration
{
    public static IServiceCollection AddSupportNotifications(this IServiceCollection services)
    {
        services.AddSignalR(o =>
        {
            o.EnableDetailedErrors = false;
            o.MaximumReceiveMessageSize = 2048;
        });
        services.AddSingleton<SupportConnections>();
        services.AddScoped<SupportNotificationRecipients>();
        services.AddScoped<ISupportMailTransport, SupportSmtpTransport>();
        services.AddScoped<SupportNotificationDispatcher>();
        services.AddScoped<SupportConversationHints>();
        services.AddHostedService<SupportNotificationWorker>();
        return services;
    }
}
